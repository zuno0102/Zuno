using System.Net;
using System.Reflection;
using Amazon.S3;
using Amazon.S3.Model;

namespace Zuno.Infrastructure.UnitTests.Storage;

/// <summary>
/// An in-memory S3: buckets of keys and bytes, answering the few calls the storage makes. Built on
/// <see cref="DispatchProxy"/>, so any other call fails loudly instead of quietly doing nothing.
/// </summary>
public class FakeS3 : DispatchProxy
{
    public Dictionary<string, Dictionary<string, (byte[] Bytes, string? ContentType)>> Buckets { get; } = [];

    public static (IAmazonS3 Client, FakeS3 Store) Create()
    {
        var client = Create<IAmazonS3, FakeS3>();
        return (client, (FakeS3)(object)client);
    }

    public IReadOnlyCollection<string> Keys(string bucket) =>
        Buckets.TryGetValue(bucket, out var objects) ? objects.Keys : [];

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        switch (targetMethod!.Name)
        {
            case nameof(IAmazonS3.PutObjectAsync):
            {
                var request = (PutObjectRequest)args![0]!;
                using var copy = new MemoryStream();
                request.InputStream.CopyTo(copy);
                Bucket(request.BucketName)[request.Key] = (copy.ToArray(), request.ContentType);
                return Task.FromResult(new PutObjectResponse { HttpStatusCode = HttpStatusCode.OK });
            }

            case nameof(IAmazonS3.DeleteObjectAsync) when args![0] is string bucket:
                Bucket(bucket).Remove((string)args[1]!);
                return Task.FromResult(new DeleteObjectResponse());

            case nameof(IAmazonS3.ListObjectsV2Async):
            {
                var request = (ListObjectsV2Request)args![0]!;
                var objects = Bucket(request.BucketName).Keys
                    .Where(k => k.StartsWith(request.Prefix ?? string.Empty, StringComparison.Ordinal))
                    .Select(k => new S3Object { BucketName = request.BucketName, Key = k })
                    .ToList();
                return Task.FromResult(new ListObjectsV2Response { S3Objects = objects });
            }

            case nameof(IAmazonS3.GetObjectAsync) when args![0] is string bucket:
                if (!Bucket(bucket).TryGetValue((string)args[1]!, out var found))
                {
                    throw new AmazonS3Exception("Not found") { StatusCode = HttpStatusCode.NotFound };
                }

                return Task.FromResult(new GetObjectResponse { ResponseStream = new MemoryStream(found.Bytes) });

            case nameof(IDisposable.Dispose):
                return null;

            default:
                throw new NotSupportedException($"FakeS3 does not answer {targetMethod.Name}.");
        }
    }

    private Dictionary<string, (byte[] Bytes, string? ContentType)> Bucket(string name)
    {
        if (!Buckets.TryGetValue(name, out var objects))
        {
            objects = [];
            Buckets[name] = objects;
        }

        return objects;
    }
}
