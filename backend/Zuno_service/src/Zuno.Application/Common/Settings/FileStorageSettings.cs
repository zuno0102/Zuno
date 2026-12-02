namespace Zuno.Application.Common.Settings;

public class FileStorageSettings
{
    public const string SectionName = "FileStorage";

    /// <summary>Physical directory, relative to the content root, where uploaded files are written.</summary>
    public string RootPath { get; set; } = "wwwroot/uploads";

    /// <summary>URL path prefix the static file middleware serves <see cref="RootPath"/> under.</summary>
    public string PublicPath { get; set; } = "/uploads";

    public long MaxFileSizeBytes { get; set; } = 5 * 1024 * 1024;

    public long MaxVideoFileSizeBytes { get; set; } = 25 * 1024 * 1024;

    /// <summary>
    /// Directory, relative to the content root, for personal documents. Must sit outside
    /// <see cref="RootPath"/> — everything under that is served publicly.
    /// </summary>
    public string PrivateRootPath { get; set; } = "private-uploads";

    /// <summary>
    /// Where files are kept: <c>Local</c> (the disk under the content root; the default) or <c>S3</c>
    /// (an S3-compatible bucket such as Cloudflare R2, kept across deploys and restarts).
    /// </summary>
    public string Provider { get; set; } = FileStorageProviders.Local;

    /// <summary>The bucket, when <see cref="Provider"/> is <c>S3</c>.</summary>
    public S3StorageSettings S3 { get; set; } = new();

    public bool UsesS3 => string.Equals(Provider, FileStorageProviders.S3, StringComparison.OrdinalIgnoreCase);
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

    /// <summary>The bucket for public files (photos, videos). Anyone with a link can read it.</summary>
    public string? Bucket { get; set; }

    /// <summary>
    /// The bucket for personal documents (resumes, ID proofs). Must be a different, private bucket: on R2
    /// public access is per bucket, so a folder in the public one would be readable by anyone.
    /// </summary>
    public string? PrivateBucket { get; set; }

    public string? AccessKeyId { get; set; }

    public string? SecretAccessKey { get; set; }

    /// <summary>The public address of <see cref="Bucket"/>, e.g. <c>https://pub-….r2.dev</c> or a custom domain.</summary>
    public string? PublicBaseUrl { get; set; }

    /// <summary>Put before every key, so several services can share one bucket. Optional.</summary>
    public string KeyPrefix { get; set; } = string.Empty;

    /// <summary>What is missing for the bucket to work; empty when nothing is.</summary>
    public IReadOnlyList<string> Missing(bool needsPrivateBucket)
    {
        var required = new (string Key, string? Value)[]
        {
            ("FileStorage:S3:Bucket", Bucket),
            ("FileStorage:S3:AccessKeyId", AccessKeyId),
            ("FileStorage:S3:SecretAccessKey", SecretAccessKey),
            ("FileStorage:S3:PublicBaseUrl", PublicBaseUrl),
        };
        var missing = required.Where(r => string.IsNullOrWhiteSpace(r.Value)).Select(r => r.Key).ToList();

        if (needsPrivateBucket)
        {
            if (string.IsNullOrWhiteSpace(PrivateBucket))
            {
                missing.Add("FileStorage:S3:PrivateBucket");
            }
            else if (string.Equals(PrivateBucket, Bucket, StringComparison.Ordinal))
            {
                missing.Add("FileStorage:S3:PrivateBucket (must differ from Bucket)");
            }
        }

        return missing;
    }
}
