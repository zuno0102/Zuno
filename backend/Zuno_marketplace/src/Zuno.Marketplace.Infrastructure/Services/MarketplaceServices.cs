using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Zuno.Marketplace.Application.Common;

namespace Zuno.Marketplace.Infrastructure.Services;

/// <summary>The caller, from the shared login's token — the same claim the Service module reads.</summary>
public class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public Guid? UserId =>
        Guid.TryParse(httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : null;
}

/// <summary>Where uploads go and how big they may be (section <c>FileStorage</c>).</summary>
public class MarketplaceFileStorageSettings
{
    public const string SectionName = "FileStorage";

    public string RootPath { get; set; } = "wwwroot/uploads";

    public string PublicPath { get; set; } = "/uploads";

    public long MaxFileSizeBytes { get; set; } = 5 * 1024 * 1024;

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
/// Keeps post photos under <c>marketplace/{postId}/</c>, on the disk or in the bucket.
/// </summary>
/// <remarks>
/// Every save gets a fresh random name, so a replaced photo is a new URL and the app's image cache can
/// never keep showing the old one. The earlier file in that slot is cleared first.
/// </remarks>
public partial class MarketplaceMediaStorage(Storage.IUploadStore store, IOptions<MarketplaceFileStorageSettings> settings)
    : IMarketplaceMediaStorage
{
    private const string Folder = "marketplace";

    public Task<string> SaveImageAsync(
        Guid postId, int slot, Stream content, string fileExtension, CancellationToken cancellationToken, Guid? variantId = null)
    {
        // A colour / size's photos are named apart, so its slot 0 never replaces the cover.
        var slotName = variantId is { } variant ? $"variant-{variant:N}-{slot}" : $"image-{slot}";
        return SaveAsync(postId, slotName, content, fileExtension, cancellationToken);
    }

    // In a folder of the order's own id, beside the posts' folders: ids never collide.
    public Task<string> SaveOrderReceiptAsync(Guid orderId, Stream content, string fileExtension, CancellationToken cancellationToken) =>
        SaveAsync(orderId, "receipt-0", content, fileExtension, cancellationToken);

    private async Task<string> SaveAsync(Guid ownerId, string slotName, Stream content, string fileExtension, CancellationToken cancellationToken)
    {
        var extension = fileExtension.ToLowerInvariant();
        if (!SafeExtension().IsMatch(extension))
        {
            throw new ArgumentException("Unsupported file extension.", nameof(fileExtension));
        }

        var folder = $"{Folder}/{ownerId}";
        await store.DeleteMatchingAsync(folder, $"{slotName}-", cancellationToken);

        var fileName = $"{slotName}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant()}{extension}";
        await store.WriteAsync($"{folder}/{fileName}", content, cancellationToken);

        return $"{settings.Value.PublicPath}/{Folder}/{ownerId}/{fileName}";
    }

    public void Delete(string publicUrl)
    {
        var prefix = $"{settings.Value.PublicPath}/{Folder}/";
        if (string.IsNullOrEmpty(publicUrl) || !publicUrl.StartsWith(prefix, StringComparison.Ordinal))
        {
            return;
        }

        // Only "{guid}/{our file name}" is accepted after the prefix, so a crafted URL cannot reach
        // outside the post's folder.
        var parts = publicUrl[prefix.Length..].Split('/');
        if (parts.Length != 2 || !Guid.TryParse(parts[0], out var postId) || !SafeFileName().IsMatch(parts[1]))
        {
            return;
        }

        // Synchronous by the interface's contract; ASP.NET Core has no synchronisation context, so
        // waiting here cannot deadlock.
        store.DeleteAsync($"{Folder}/{postId}/{parts[1]}", CancellationToken.None).GetAwaiter().GetResult();
    }

    [GeneratedRegex(@"^\.[a-z0-9]{1,5}$")]
    private static partial Regex SafeExtension();

    // The post's own photos ("image-0-…"), a colour / size's ("variant-{32 hex}-0-…") and an order's
    // courier receipt ("receipt-0-…"); nothing else.
    [GeneratedRegex(@"^(image|receipt|variant-[a-f0-9]{32})-\d+-[a-f0-9]{12}\.[a-z0-9]{1,5}$")]
    private static partial Regex SafeFileName();
}
