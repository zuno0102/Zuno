using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Zuno.Marketplace.Infrastructure.Services;
using Zuno.Marketplace.Infrastructure.Storage;

namespace Zuno.Marketplace.UnitTests;

/// <summary>
/// A post's photos and an order's receipt in an S3-compatible bucket: the same names and addresses as
/// on the disk, a colour's photos kept apart from the cover, and a crafted address deleting nothing.
/// </summary>
public class MarketplaceMediaStorageTests
{
    private const string Bucket = "zuno-public";

    private readonly (Amazon.S3.IAmazonS3 Client, FakeS3 Store) _s3 = FakeS3.Create();

    private readonly MarketplaceFileStorageSettings _settings = new()
    {
        Provider = FileStorageProviders.S3,
        S3 = new S3StorageSettings
        {
            Bucket = Bucket,
            AccessKeyId = "id",
            SecretAccessKey = "secret",
            PublicBaseUrl = "https://files.example.com",
        },
    };

    private MarketplaceMediaStorage Storage() =>
        new(new S3UploadStore(_s3.Client, Options.Create(_settings)), Options.Create(_settings));

    private static MemoryStream Bytes(string text) => new(Encoding.UTF8.GetBytes(text));

    private static string KeyOf(string url) => url["/uploads/".Length..];

    [Fact]
    public async Task A_photo_is_kept_in_the_bucket_under_the_post_and_its_address_is_unchanged()
    {
        var post = Guid.NewGuid();

        var url = await Storage().SaveImageAsync(post, 0, Bytes("shoe"), ".webp", default);

        url.Should().MatchRegex($"^/uploads/marketplace/{post}/image-0-[a-f0-9]{{12}}\\.webp$");
        _s3.Store.Buckets[Bucket][KeyOf(url)].ContentType.Should().Be("image/webp");
    }

    [Fact]
    public async Task A_colour_photo_never_replaces_the_cover()
    {
        var post = Guid.NewGuid();
        var storage = Storage();
        var cover = await storage.SaveImageAsync(post, 0, Bytes("cover"), ".jpg", default);

        var red = await storage.SaveImageAsync(post, 0, Bytes("red"), ".jpg", default, variantId: Guid.NewGuid());

        _s3.Store.Keys(Bucket).Should().BeEquivalentTo(KeyOf(cover), KeyOf(red));
    }

    [Fact]
    public async Task A_new_receipt_replaces_the_earlier_one_and_deleting_removes_it()
    {
        var order = Guid.NewGuid();
        var storage = Storage();
        await storage.SaveOrderReceiptAsync(order, Bytes("first"), ".jpg", default);

        var url = await storage.SaveOrderReceiptAsync(order, Bytes("second"), ".jpg", default);
        _s3.Store.Keys(Bucket).Should().ContainSingle().Which.Should().Be(KeyOf(url));

        storage.Delete(url);
        _s3.Store.Keys(Bucket).Should().BeEmpty();
    }

    [Fact]
    public async Task A_crafted_address_deletes_nothing()
    {
        var storage = Storage();
        await storage.SaveImageAsync(Guid.NewGuid(), 0, Bytes("shoe"), ".jpg", default);

        storage.Delete("/uploads/marketplace/../../secrets.json");

        _s3.Store.Keys(Bucket).Should().ContainSingle();
    }

    [Fact]
    public void A_bucket_with_settings_missing_names_each_one() =>
        new S3StorageSettings { Bucket = Bucket }.Missing().Should().BeEquivalentTo(
            "FileStorage:S3:AccessKeyId", "FileStorage:S3:SecretAccessKey", "FileStorage:S3:PublicBaseUrl");
}
