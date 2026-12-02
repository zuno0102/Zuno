using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Zuno.Marketplace.Infrastructure.Storage;

/// <summary>
/// Where uploaded files are written, by key: a path under the uploads root such as
/// <c>services/{id}/image-0.jpg</c>. The storage services decide the names and the public URLs; this
/// only reads and writes, so the disk and a bucket are interchangeable behind it.
/// </summary>
public interface IUploadStore
{
    Task WriteAsync(string key, Stream content, CancellationToken cancellationToken);

    /// <summary>Deletes the file at <paramref name="key"/>; nothing when it is already gone.</summary>
    Task DeleteAsync(string key, CancellationToken cancellationToken);

    /// <summary>Deletes every file in <paramref name="folderKey"/> whose name starts with <paramref name="namePrefix"/>.</summary>
    Task DeleteMatchingAsync(string folderKey, string namePrefix, CancellationToken cancellationToken);
}

/// <summary>Writes to the uploads directory under the content root, served by the static file middleware.</summary>
public class LocalUploadStore(IHostEnvironment hostEnvironment, IOptions<Services.MarketplaceFileStorageSettings> settings) : IUploadStore
{
    public async Task WriteAsync(string key, Stream content, CancellationToken cancellationToken)
    {
        var path = Resolve(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = File.Create(path);
        await content.CopyToAsync(file, cancellationToken);
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        var path = Resolve(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    public Task DeleteMatchingAsync(string folderKey, string namePrefix, CancellationToken cancellationToken)
    {
        var folder = Resolve(folderKey);
        if (Directory.Exists(folder))
        {
            foreach (var file in Directory.EnumerateFiles(folder, $"{namePrefix}*"))
            {
                File.Delete(file);
            }
        }

        return Task.CompletedTask;
    }

    private string Resolve(string key) =>
        Path.Combine(hostEnvironment.ContentRootPath, settings.Value.RootPath, key.Replace('/', Path.DirectorySeparatorChar));
}

/// <summary>
/// Writes to an S3-compatible bucket (Cloudflare R2, AWS S3, Backblaze B2, MinIO), so uploads survive
/// deploys and restarts. Read straight from the bucket's public address; see <see cref="UploadRedirect"/>.
/// </summary>
public class S3UploadStore(IAmazonS3 s3, IOptions<Services.MarketplaceFileStorageSettings> settings) : IUploadStore
{
    private S3StorageSettings Bucket => settings.Value.S3;

    public async Task WriteAsync(string key, Stream content, CancellationToken cancellationToken) =>
        await s3.PutObjectAsync(S3Requests.Put(Bucket.Bucket!, ObjectKeys.Of(Bucket.KeyPrefix, key), content), cancellationToken);

    public async Task DeleteAsync(string key, CancellationToken cancellationToken) =>
        await s3.DeleteObjectAsync(Bucket.Bucket, ObjectKeys.Of(Bucket.KeyPrefix, key), cancellationToken);

    public async Task DeleteMatchingAsync(string folderKey, string namePrefix, CancellationToken cancellationToken)
    {
        var prefix = ObjectKeys.Of(Bucket.KeyPrefix, $"{folderKey.TrimEnd('/')}/{namePrefix}");
        var listed = await s3.ListObjectsV2Async(
            new ListObjectsV2Request { BucketName = Bucket.Bucket, Prefix = prefix }, cancellationToken);

        foreach (var item in listed.S3Objects ?? [])
        {
            await s3.DeleteObjectAsync(Bucket.Bucket, item.Key, cancellationToken);
        }
    }
}

/// <summary>Object keys: the optional prefix, then the path under the uploads root.</summary>
public static class ObjectKeys
{
    public static string Of(string? keyPrefix, string key)
    {
        var prefix = (keyPrefix ?? string.Empty).Trim('/');
        var path = key.TrimStart('/');
        return prefix.Length == 0 ? path : $"{prefix}/{path}";
    }
}

/// <summary>Requests shaped to work on every S3-compatible store, R2 included.</summary>
public static class S3Requests
{
    public static PutObjectRequest Put(string bucket, string key, Stream content) => new()
    {
        BucketName = bucket,
        Key = key,
        InputStream = content,
        ContentType = ContentTypes.For(key),
        AutoCloseStream = false,

        // R2 and some other S3-compatible stores do not take the streaming payload signature the SDK
        // uses by default; HTTPS already protects the body in transit.
        DisablePayloadSigning = true,
    };

    /// <summary>A client for the configured endpoint. Path-style addressing, which every S3-compatible store accepts.</summary>
    public static IAmazonS3 Client(S3StorageSettings settings)
    {
        var config = new AmazonS3Config
        {
            ForcePathStyle = true,

            // Checksums only where the API requires them: R2 and other compatible stores reject some
            // of the newer default ones.
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
        };

        if (!string.IsNullOrWhiteSpace(settings.ServiceUrl))
        {
            config.ServiceURL = settings.ServiceUrl;
            config.AuthenticationRegion = settings.Region;
        }
        else
        {
            config.RegionEndpoint = RegionEndpoint.GetBySystemName(settings.Region);
        }

        return new AmazonS3Client(new BasicAWSCredentials(settings.AccessKeyId, settings.SecretAccessKey), config);
    }
}

/// <summary>The content type a browser and the app need for each kind of file we keep.</summary>
public static class ContentTypes
{
    public static string For(string key) => Path.GetExtension(key).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        ".heic" => "image/heic",
        ".mp4" => "video/mp4",
        ".mov" => "video/quicktime",
        ".webm" => "video/webm",
        ".pdf" => "application/pdf",
        _ => "application/octet-stream",
    };
}

/// <summary>
/// Keeps every <c>/uploads/…</c> address working once files live in a bucket: the address the app
/// already holds (and every one saved in the database) is answered with a redirect to the bucket's
/// public copy, so neither the app nor the stored rows change.
/// </summary>
public static class UploadRedirect
{
    public static IApplicationBuilder UseUploadRedirect(this IApplicationBuilder app, string publicPath, S3StorageSettings bucket)
    {
        var baseUrl = bucket.PublicBaseUrl!.TrimEnd('/');
        var prefix = new PathString(publicPath);

        return app.Use(async (context, next) =>
        {
            if (!context.Request.Path.StartsWithSegments(prefix, out var rest) || !rest.HasValue
                || !(HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)))
            {
                await next();
                return;
            }

            context.Response.Headers.CacheControl = "public, max-age=3600";
            context.Response.Redirect($"{baseUrl}/{ObjectKeys.Of(bucket.KeyPrefix, rest.Value!)}", permanent: false);
        });
    }
}

public static class FileStorageProviders
{
    public const string Local = "Local";

    public const string S3 = "S3";
}

/// <summary>
/// An S3-compatible bucket (section <c>FileStorage:S3</c>): Cloudflare R2, AWS S3, Backblaze B2 or MinIO.
/// The two keys are secrets, set only in the host's environment.
/// </summary>
public class S3StorageSettings
{
    /// <summary>The endpoint, e.g. <c>https://&lt;account&gt;.r2.cloudflarestorage.com</c>. Empty for AWS itself.</summary>
    public string? ServiceUrl { get; set; }

    /// <summary>The region; <c>auto</c> for R2.</summary>
    public string Region { get; set; } = "auto";

    /// <summary>The bucket for the photos and videos. Anyone with a link can read it.</summary>
    public string? Bucket { get; set; }

    public string? AccessKeyId { get; set; }

    public string? SecretAccessKey { get; set; }

    /// <summary>The public address of <see cref="Bucket"/>, e.g. <c>https://pub-….r2.dev</c> or a custom domain.</summary>
    public string? PublicBaseUrl { get; set; }

    /// <summary>Put before every key, so several services can share one bucket. Optional.</summary>
    public string KeyPrefix { get; set; } = string.Empty;

    /// <summary>What is missing for the bucket to work; empty when nothing is.</summary>
    public IReadOnlyList<string> Missing() =>
        new (string Key, string? Value)[]
        {
            ("FileStorage:S3:Bucket", Bucket),
            ("FileStorage:S3:AccessKeyId", AccessKeyId),
            ("FileStorage:S3:SecretAccessKey", SecretAccessKey),
            ("FileStorage:S3:PublicBaseUrl", PublicBaseUrl),
        }.Where(r => string.IsNullOrWhiteSpace(r.Value)).Select(r => r.Key).ToList();
}
