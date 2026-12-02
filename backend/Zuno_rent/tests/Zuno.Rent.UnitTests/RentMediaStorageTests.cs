using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Zuno.Rent.Infrastructure.Services;
using Zuno.Rent.Infrastructure.Storage;

namespace Zuno.Rent.UnitTests;

/// <summary>
/// A rent item's photos and video in an S3-compatible bucket: the same names and addresses as on the
/// disk, the earlier file in a slot cleared, and a crafted address unable to delete anything else.
/// </summary>
public class RentMediaStorageTests
{
    private const string Bucket = "zuno-public";

    private readonly (Amazon.S3.IAmazonS3 Client, FakeS3 Store) _s3 = FakeS3.Create();

    private readonly RentFileStorageSettings _settings = new()
    {
        Provider = FileStorageProviders.S3,
        S3 = new S3StorageSettings
        {
            Bucket = Bucket,
            AccessKeyId = "id",
            SecretAccessKey = "secret",
            PublicBaseUrl = "https://files.example.com",
            KeyPrefix = "rent",
        },
    };

    private RentMediaStorage Storage() =>
        new(new S3UploadStore(_s3.Client, Options.Create(_settings)), Options.Create(_settings));

    private static MemoryStream Bytes(string text) => new(Encoding.UTF8.GetBytes(text));

    [Fact]
    public async Task A_photo_is_kept_in_the_bucket_under_the_item_and_its_address_is_unchanged()
    {
        var item = Guid.NewGuid();

        var url = await Storage().SaveImageAsync(item, 0, Bytes("chair"), ".jpg", default);

        url.Should().MatchRegex($"^/uploads/rentals/{item}/image-0-[a-f0-9]{{12}}\\.jpg$");
        var key = "rent" + url["/uploads".Length..];
        _s3.Store.Buckets[Bucket][key].ContentType.Should().Be("image/jpeg");
    }

    [Fact]
    public async Task A_new_photo_in_a_slot_clears_the_earlier_one_and_leaves_the_other_slots()
    {
        var item = Guid.NewGuid();
        var storage = Storage();
        await storage.SaveImageAsync(item, 0, Bytes("old"), ".jpg", default);
        var other = await storage.SaveImageAsync(item, 1, Bytes("other"), ".jpg", default);

        var replaced = await storage.SaveImageAsync(item, 0, Bytes("new"), ".png", default);

        _s3.Store.Keys(Bucket).Should().BeEquivalentTo(
            "rent" + replaced["/uploads".Length..], "rent" + other["/uploads".Length..]);
    }

    [Fact]
    public async Task Deleting_by_address_removes_the_object()
    {
        var storage = Storage();
        var url = await storage.SaveVideoAsync(Guid.NewGuid(), Bytes("clip"), ".mp4", default);

        storage.Delete(url);

        _s3.Store.Keys(Bucket).Should().BeEmpty();
    }

    [Theory]
    [InlineData("/uploads/rentals/../../secrets.json")]
    [InlineData("/uploads/marketplace/00000000-0000-0000-0000-000000000000/image-0-aaaaaaaaaaaa.jpg")]
    public async Task A_crafted_address_deletes_nothing(string url)
    {
        var storage = Storage();
        await storage.SaveImageAsync(Guid.NewGuid(), 0, Bytes("chair"), ".jpg", default);

        storage.Delete(url);

        _s3.Store.Keys(Bucket).Should().ContainSingle();
    }

    [Fact]
    public void A_bucket_with_settings_missing_names_each_one() =>
        new S3StorageSettings().Missing().Should().BeEquivalentTo(
            "FileStorage:S3:Bucket", "FileStorage:S3:AccessKeyId", "FileStorage:S3:SecretAccessKey", "FileStorage:S3:PublicBaseUrl");
}
