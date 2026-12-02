using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Common.Settings;

namespace Zuno.Infrastructure.Storage;

/// <summary>
/// Keeps personal documents (resumes, ID proofs) in a private bucket, apart from the public one: no
/// address reaches them, and they are only ever read back through an endpoint that has checked who is
/// asking, exactly as on the local disk.
/// </summary>
public class S3PrivateDocumentStore(IAmazonS3 s3, IOptions<FileStorageSettings> settings) : IPrivateDocumentStore
{
    private S3StorageSettings Bucket => settings.Value.S3;

    public async Task<string> SaveAsync(
        string folder, Stream content, string fileExtension, CancellationToken cancellationToken)
    {
        // Random, server-chosen names: nothing the applicant typed ever reaches the store.
        var key = $"{folder.Trim('/')}/{Guid.NewGuid():N}.{fileExtension.TrimStart('.')}";
        await s3.PutObjectAsync(S3Requests.Put(Bucket.PrivateBucket!, ObjectKey(key), content), cancellationToken);
        return key;
    }

    /// <remarks>
    /// Synchronous by the interface's contract. Documents are a few megabytes at most, so the copy is
    /// read whole into memory and the bucket's connection is let go at once.
    /// </remarks>
    public Stream? OpenRead(string key)
    {
        Guard(key);
        try
        {
            using var response = s3.GetObjectAsync(Bucket.PrivateBucket, ObjectKey(key)).GetAwaiter().GetResult();
            var copy = new MemoryStream();
            response.ResponseStream.CopyTo(copy);
            copy.Position = 0;
            return copy;
        }
        catch (AmazonS3Exception exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public void DeleteFolder(string folder)
    {
        Guard(folder);
        var prefix = ObjectKey(folder.TrimEnd('/') + "/");
        var listed = s3.ListObjectsV2Async(new ListObjectsV2Request { BucketName = Bucket.PrivateBucket, Prefix = prefix })
            .GetAwaiter().GetResult();

        foreach (var item in listed.S3Objects ?? [])
        {
            s3.DeleteObjectAsync(Bucket.PrivateBucket, item.Key).GetAwaiter().GetResult();
        }
    }

    private string ObjectKey(string key) => ObjectKeys.Of(Bucket.KeyPrefix, key);

    /// <summary>
    /// Keys are built by the server, but a row edited by hand or a future bug must still not reach
    /// another folder's documents.
    /// </summary>
    private static void Guard(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Contains("..", StringComparison.Ordinal) || key.Contains('\\'))
        {
            throw new InvalidOperationException("A document key resolved outside private storage.");
        }
    }
}
