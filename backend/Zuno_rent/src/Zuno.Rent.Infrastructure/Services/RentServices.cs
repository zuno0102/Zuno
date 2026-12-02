using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Zuno.Rent.Application.Common;

namespace Zuno.Rent.Infrastructure.Services;

/// <summary>The caller, from the shared login's token — the same claim the Service module reads.</summary>
public class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public Guid? UserId =>
        Guid.TryParse(httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : null;
}

/// <summary>Where uploads go and how big they may be (section <c>FileStorage</c>).</summary>
public class RentFileStorageSettings
{
    public const string SectionName = "FileStorage";

    public string RootPath { get; set; } = "wwwroot/uploads";

    public string PublicPath { get; set; } = "/uploads";

    public long MaxFileSizeBytes { get; set; } = 5 * 1024 * 1024;

    public long MaxVideoFileSizeBytes { get; set; } = 25 * 1024 * 1024;

    /// <summary>
    /// Where files are kept: <c>Local</c> (the disk under the content root; the default) or <c>S3</c>
    /// (an S3-compatible bucket such as Cloudflare R2, kept across deploys and restarts).
    /// </summary>
    public string Provider { get; set; } = Storage.FileStorageProviders.Local;

    /// <summary>The bucket, when <see cref="Provider"/> is <c>S3</c>.</summary>
    public Storage.S3StorageSettings S3 { get; set; } = new();

    public bool UsesS3 => string.Equals(Provider, Storage.FileStorageProviders.S3, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Keeps rent item photos and videos under <c>rentals/{itemId}/</c>, on the disk or in the bucket.
/// </summary>
/// <remarks>
/// Every save gets a fresh random name, so a replaced photo is a new URL and the app's image cache can
/// never keep showing the old one. The earlier file in that slot is cleared first.
/// </remarks>
public partial class RentMediaStorage(Storage.IUploadStore store, IOptions<RentFileStorageSettings> settings)
    : IRentMediaStorage
{
    private const string Folder = "rentals";

    public Task<string> SaveImageAsync(
        Guid rentalItemId, int slot, Stream content, string fileExtension, CancellationToken cancellationToken) =>
        SaveAsync(rentalItemId, $"image-{slot}", content, fileExtension, cancellationToken);

    public Task<string> SaveVideoAsync(
        Guid rentalItemId, Stream content, string fileExtension, CancellationToken cancellationToken) =>
        SaveAsync(rentalItemId, "video", content, fileExtension, cancellationToken);

    public void Delete(string publicUrl)
    {
        var prefix = $"{settings.Value.PublicPath}/{Folder}/";
        if (string.IsNullOrEmpty(publicUrl) || !publicUrl.StartsWith(prefix, StringComparison.Ordinal))
        {
            return;
        }

        // Only "{guid}/{our file name}" is accepted after the prefix, so a crafted URL cannot reach
        // outside the item's folder.
        var parts = publicUrl[prefix.Length..].Split('/');
        if (parts.Length != 2 || !Guid.TryParse(parts[0], out var itemId) || !SafeFileName().IsMatch(parts[1]))
        {
            return;
        }

        // Synchronous by the interface's contract; ASP.NET Core has no synchronisation context, so
        // waiting here cannot deadlock.
        store.DeleteAsync($"{Folder}/{itemId}/{parts[1]}", CancellationToken.None).GetAwaiter().GetResult();
    }

    private async Task<string> SaveAsync(
        Guid rentalItemId, string slotName, Stream content, string fileExtension, CancellationToken cancellationToken)
    {
        var extension = fileExtension.ToLowerInvariant();
        if (!SafeExtension().IsMatch(extension))
        {
            throw new ArgumentException("Unsupported file extension.", nameof(fileExtension));
        }

        var folder = $"{Folder}/{rentalItemId}";
        await store.DeleteMatchingAsync(folder, $"{slotName}-", cancellationToken);

        var fileName = $"{slotName}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant()}{extension}";
        await store.WriteAsync($"{folder}/{fileName}", content, cancellationToken);

        return $"{settings.Value.PublicPath}/{Folder}/{rentalItemId}/{fileName}";
    }

    [GeneratedRegex(@"^\.[a-z0-9]{1,5}$")]
    private static partial Regex SafeExtension();

    [GeneratedRegex(@"^(image-\d+|video)-[a-f0-9]{12}\.[a-z0-9]{1,5}$")]
    private static partial Regex SafeFileName();
}
