using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Moq;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Common.Settings;
using Zuno.Infrastructure.Services;
using Zuno.Infrastructure.Storage;

namespace Zuno.Infrastructure.UnitTests.Storage;

/// <summary>
/// Uploads in an S3-compatible bucket: the same names and addresses as on the disk, earlier files in
/// a slot cleared, personal documents kept in their own private bucket, and every old /uploads
/// address sent on to the bucket.
/// </summary>
public class S3StorageTests
{
    private const string PublicBucket = "zuno-public";
    private const string PrivateBucket = "zuno-private";

    private readonly (Amazon.S3.IAmazonS3 Client, FakeS3 Store) _s3 = FakeS3.Create();
    private readonly Mock<IDateTimeProvider> _clock = new();

    private readonly FileStorageSettings _settings = new()
    {
        Provider = FileStorageProviders.S3,
        S3 = new S3StorageSettings
        {
            Bucket = PublicBucket,
            PrivateBucket = PrivateBucket,
            AccessKeyId = "id",
            SecretAccessKey = "secret",
            PublicBaseUrl = "https://files.example.com/",
            KeyPrefix = "service",
        },
    };

    public S3StorageTests() => _clock.Setup(c => c.UtcNow).Returns(new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero));

    private FileStorageService Files() =>
        new(new S3UploadStore(_s3.Client, Options.Create(_settings)), Options.Create(_settings), _clock.Object);

    private S3PrivateDocumentStore Documents() => new(_s3.Client, Options.Create(_settings));

    private static MemoryStream Bytes(string text) => new(Encoding.UTF8.GetBytes(text));

    [Fact]
    public async Task APhoto_GoesToThePublicBucket_UnderTheSameNameAsOnDisk_WithItsContentType()
    {
        var id = Guid.NewGuid();

        var url = await Files().SaveServiceImageAsync(id, 0, Bytes("photo"), ".jpg", CancellationToken.None);

        url.Should().Be($"/uploads/services/{id}/image-0.jpg", "the app keeps resolving it against the API");
        var saved = _s3.Store.Buckets[PublicBucket][$"service/services/{id}/image-0.jpg"];
        Encoding.UTF8.GetString(saved.Bytes).Should().Be("photo");
        saved.ContentType.Should().Be("image/jpeg");
    }

    [Fact]
    public async Task ReplacingASlot_ClearsTheEarlierFile_WhateverItsExtension_AndLeavesOtherSlots()
    {
        var id = Guid.NewGuid();
        var files = Files();
        await files.SaveServiceImageAsync(id, 0, Bytes("old"), ".png", CancellationToken.None);
        await files.SaveServiceImageAsync(id, 1, Bytes("other"), ".jpg", CancellationToken.None);

        await files.SaveServiceImageAsync(id, 0, Bytes("new"), ".jpg", CancellationToken.None);

        _s3.Store.Keys(PublicBucket).Should().BeEquivalentTo(
            $"service/services/{id}/image-0.jpg", $"service/services/{id}/image-1.jpg");
    }

    [Fact]
    public async Task ANewAccountPhoto_ClearsEveryEarlierOne()
    {
        var user = Guid.NewGuid();
        _s3.Store.Buckets[PublicBucket] = new() { [$"service/users/{user}/photo.jpg"] = ([1], "image/jpeg") };

        var url = await Files().SaveAccountPhotoAsync(user, Bytes("me"), ".jpg", CancellationToken.None);

        url.Should().StartWith($"/uploads/users/{user}/photo-");
        _s3.Store.Keys(PublicBucket).Should().ContainSingle().Which.Should().StartWith($"service/users/{user}/photo-");
    }

    [Fact]
    public async Task DeleteFile_RemovesTheObjectBehindTheUrl()
    {
        var id = Guid.NewGuid();
        var files = Files();
        var url = await files.SaveBusinessLogoAsync(id, Bytes("logo"), ".png", CancellationToken.None);

        files.DeleteFile(url);

        _s3.Store.Keys(PublicBucket).Should().BeEmpty();
    }

    [Theory]
    [InlineData("/uploads/../secrets.json")]
    [InlineData("https://elsewhere.example.com/uploads/x.jpg")]
    [InlineData("")]
    public async Task DeleteFile_IgnoresAnAddressOutsideTheUploads(string url)
    {
        var id = Guid.NewGuid();
        var files = Files();
        await files.SaveBusinessLogoAsync(id, Bytes("logo"), ".png", CancellationToken.None);

        files.DeleteFile(url);

        _s3.Store.Keys(PublicBucket).Should().ContainSingle();
    }

    [Fact]
    public async Task APersonalDocument_GoesToThePrivateBucket_NeverThePublicOne_AndReadsBack()
    {
        var documents = Documents();

        var key = await documents.SaveAsync("vacancies/v1/applications/a1", Bytes("resume"), ".pdf", CancellationToken.None);

        _s3.Store.Keys(PublicBucket).Should().BeEmpty();
        _s3.Store.Keys(PrivateBucket).Should().ContainSingle().Which.Should().Be($"service/{key}");
        _s3.Store.Buckets[PrivateBucket][$"service/{key}"].ContentType.Should().Be("application/pdf");
        using var read = documents.OpenRead(key);
        new StreamReader(read!).ReadToEnd().Should().Be("resume");
    }

    [Fact]
    public void AMissingDocument_ReadsAsNull() =>
        Documents().OpenRead("vacancies/v1/applications/a1/none.pdf").Should().BeNull();

    [Fact]
    public async Task DeletingAFolder_RemovesOnlyThatFolder()
    {
        var documents = Documents();
        await documents.SaveAsync("vacancies/v1/applications/a1", Bytes("one"), ".pdf", CancellationToken.None);
        var kept = await documents.SaveAsync("vacancies/v1/applications/a10", Bytes("two"), ".pdf", CancellationToken.None);

        documents.DeleteFolder("vacancies/v1/applications/a1");

        _s3.Store.Keys(PrivateBucket).Should().ContainSingle().Which.Should().Be($"service/{kept}");
    }

    [Fact]
    public void ADocumentKeyReachingOutside_IsRefused() =>
        FluentActions.Invoking(() => Documents().OpenRead("../other/x.pdf")).Should().Throw<InvalidOperationException>();

    [Fact]
    public void Settings_NameEverythingMissing() =>
        new S3StorageSettings().Missing(needsPrivateBucket: true).Should().BeEquivalentTo(
            "FileStorage:S3:Bucket", "FileStorage:S3:AccessKeyId", "FileStorage:S3:SecretAccessKey",
            "FileStorage:S3:PublicBaseUrl", "FileStorage:S3:PrivateBucket");

    [Fact]
    public void Settings_RefuseOneBucketForPublicAndPrivate()
    {
        _settings.S3.PrivateBucket = PublicBucket;

        _settings.S3.Missing(needsPrivateBucket: true).Should().ContainSingle()
            .Which.Should().Contain("must differ from Bucket");
    }

    [Fact]
    public void Settings_CompleteHaveNothingMissing() =>
        _settings.S3.Missing(needsPrivateBucket: true).Should().BeEmpty();

    [Theory]
    [InlineData("", "services/a.jpg", "services/a.jpg")]
    [InlineData("service", "/services/a.jpg", "service/services/a.jpg")]
    [InlineData("/service/", "services/a.jpg", "service/services/a.jpg")]
    public void ObjectKeys_PutThePrefixFirst(string prefix, string key, string expected) =>
        ObjectKeys.Of(prefix, key).Should().Be(expected);

    [Fact]
    public async Task AnOldUploadsAddress_IsSentOnToTheBucket()
    {
        var context = await RunRedirect("GET", "/uploads/services/abc/image-0.jpg");

        context.Response.StatusCode.Should().Be(StatusCodes.Status302Found);
        context.Response.Headers.Location.ToString()
            .Should().Be("https://files.example.com/service/services/abc/image-0.jpg");
    }

    [Theory]
    [InlineData("GET", "/api/v1/auth/me")]
    [InlineData("POST", "/uploads/services/abc/image-0.jpg")]
    public async Task OtherRequests_PassThrough(string method, string path) =>
        (await RunRedirect(method, path)).Response.StatusCode.Should().Be(StatusCodes.Status418ImATeapot);

    private async Task<HttpContext> RunRedirect(string method, string path)
    {
        var app = new ApplicationBuilder(new ServiceCollection().BuildServiceProvider());
        app.UseUploadRedirect("/uploads", _settings.S3);
        app.Run(c =>
        {
            c.Response.StatusCode = StatusCodes.Status418ImATeapot;
            return Task.CompletedTask;
        });

        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = path;
        await app.Build()(context);
        return context;
    }

    [Fact]
    public async Task OnTheDisk_TheSameNamesAndAddresses_AsBefore()
    {
        var root = Path.Combine(Path.GetTempPath(), $"zuno-uploads-{Guid.NewGuid():N}");
        try
        {
            var host = new Mock<IHostEnvironment>();
            host.Setup(h => h.ContentRootPath).Returns(root);
            var local = new FileStorageSettings();
            var files = new FileStorageService(
                new LocalUploadStore(host.Object, Options.Create(local)), Options.Create(local), _clock.Object);
            var id = Guid.NewGuid();
            await files.SaveServiceImageAsync(id, 0, Bytes("old"), ".png", CancellationToken.None);

            var url = await files.SaveServiceImageAsync(id, 0, Bytes("new"), ".jpg", CancellationToken.None);

            url.Should().Be($"/uploads/services/{id}/image-0.jpg");
            var folder = Path.Combine(root, "wwwroot", "uploads", "services", id.ToString());
            Directory.GetFiles(folder).Select(Path.GetFileName).Should().Equal("image-0.jpg");

            files.DeleteFile(url);
            Directory.GetFiles(folder).Should().BeEmpty();
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
