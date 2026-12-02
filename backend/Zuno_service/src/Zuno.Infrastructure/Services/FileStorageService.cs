using Microsoft.Extensions.Options;
using Zuno.Application.Common.Interfaces;
using Zuno.Application.Common.Settings;
using Zuno.Infrastructure.Storage;

namespace Zuno.Infrastructure.Services;

/// <summary>
/// Names and places uploaded files, and gives back the root-relative URL the app resolves against
/// the API. Where the bytes go (the local disk or an S3-compatible bucket) is the
/// <see cref="IUploadStore"/>'s business; the names and URLs are the same either way.
/// </summary>
public class FileStorageService(
    IUploadStore store,
    IOptions<FileStorageSettings> settings,
    IDateTimeProvider dateTimeProvider)
    : IFileStorageService
{
    public Task<string> SaveServiceImageAsync(
        Guid serviceId, int slotIndex, Stream content, string fileExtension, CancellationToken cancellationToken) =>
        ReplaceAsync($"services/{serviceId}", $"image-{slotIndex}.", $"image-{slotIndex}{fileExtension}", content, cancellationToken);

    public Task<string> SaveServiceVideoAsync(
        Guid serviceId, Stream content, string fileExtension, CancellationToken cancellationToken) =>
        ReplaceAsync($"services/{serviceId}", "video.", $"video{fileExtension}", content, cancellationToken);

    public Task<string> SaveServiceVariantImageAsync(
        Guid serviceId, Guid variantId, int slotIndex, Stream content, string fileExtension, CancellationToken cancellationToken) =>
        ReplaceAsync(
            $"services/{serviceId}/variants/{variantId}", $"image-{slotIndex}.", $"image-{slotIndex}{fileExtension}", content, cancellationToken);

    public Task<string> SaveServiceVariantVideoAsync(
        Guid serviceId, Guid variantId, Stream content, string fileExtension, CancellationToken cancellationToken) =>
        ReplaceAsync($"services/{serviceId}/variants/{variantId}", "video.", $"video{fileExtension}", content, cancellationToken);

    public Task<string> SaveHiringPostImageAsync(
        Guid hiringPostId, Stream content, string fileExtension, CancellationToken cancellationToken) =>
        ReplaceAsync($"hiring-posts/{hiringPostId}", "image.", $"image{fileExtension}", content, cancellationToken);

    // Every extension cleared, not just the incoming one: swapping a PNG for a JPEG would otherwise
    // leave the old file behind, and a later profile read has no way to tell which is current.
    public Task<string> SaveBusinessLogoAsync(
        Guid businessOwnerProfileId, Stream content, string fileExtension, CancellationToken cancellationToken) =>
        ReplaceAsync($"businesses/{businessOwnerProfileId}", "logo.", $"logo{fileExtension}", content, cancellationToken);

    public Task<string> SaveWorkerPhotoAsync(
        Guid workerProfileId, Stream content, string fileExtension, CancellationToken cancellationToken) =>
        ReplaceAsync($"workers/{workerProfileId}", "photo.", $"photo{fileExtension}", content, cancellationToken);

    public Task<string> SaveAccountPhotoAsync(
        Guid userId, Stream content, string fileExtension, CancellationToken cancellationToken)
    {
        // Versioned by the moment it was saved, so a new picture is a new address: with one fixed
        // "photo.jpg" the phone's image cache, the avatar widget and any proxy kept showing the old
        // picture after "Photo updated.". Every earlier photo is cleared, the older unversioned
        // "photo.jpg" from before versioning included, hence the bare "photo" prefix.
        var version = dateTimeProvider.UtcNow.ToUnixTimeMilliseconds();
        return ReplaceAsync($"users/{userId}", "photo", $"photo-{version}{fileExtension}", content, cancellationToken);
    }

    public Task<string> SaveCategoryIconAsync(
        Guid categoryId, Stream content, string fileExtension, CancellationToken cancellationToken) =>
        ReplaceAsync($"categories/{categoryId}", "icon.", $"icon{fileExtension}", content, cancellationToken);

    public void DeleteFile(string publicUrl)
    {
        var publicPath = settings.Value.PublicPath;
        if (string.IsNullOrEmpty(publicUrl) || !publicUrl.StartsWith(publicPath + "/", StringComparison.Ordinal))
        {
            return;
        }

        var key = publicUrl[(publicPath.Length + 1)..];

        // Only our own layout of names: a stored URL edited by hand must not reach outside the uploads.
        if (key.Contains("..", StringComparison.Ordinal) || key.Contains('\\'))
        {
            return;
        }

        // Synchronous by the interface's contract (its callers are synchronous). ASP.NET Core has no
        // synchronisation context, so waiting here cannot deadlock.
        store.DeleteAsync(key, CancellationToken.None).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Clears every earlier file in <paramref name="folder"/> whose name starts with
    /// <paramref name="earlierPrefix"/>, writes the new one, and returns its public URL.
    /// </summary>
    private async Task<string> ReplaceAsync(
        string folder, string earlierPrefix, string fileName, Stream content, CancellationToken cancellationToken)
    {
        await store.DeleteMatchingAsync(folder, earlierPrefix, cancellationToken);
        await store.WriteAsync($"{folder}/{fileName}", content, cancellationToken);
        return $"{settings.Value.PublicPath}/{folder}/{fileName}";
    }
}
