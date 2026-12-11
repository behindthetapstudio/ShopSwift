using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace ShopSwift.Web.Services;

// Stores product photos in a Blob Storage container called "products".
// The container is public-read for blobs only, so the browser can load images directly from Azure
// while uploads still need the app's identity.
public class ImageService(BlobServiceClient blobs, ILogger<ImageService> logger)
{
    private static readonly string[] Allowed = ["image/jpeg", "image/png", "image/webp"];
    private const long MaxBytes = 2 * 1024 * 1024;

    public async Task<string> UploadAsync(int productId, Stream content, string contentType, long length)
    {
        if (!Allowed.Contains(contentType)) throw new InvalidOperationException("Use a JPG, PNG or WebP image.");
        if (length > MaxBytes) throw new InvalidOperationException("Images must be 2 MB or smaller.");

        var container = blobs.GetBlobContainerClient("products");
        await container.CreateIfNotExistsAsync(PublicAccessType.Blob);

        var ext = contentType.Split('/')[1].Replace("jpeg", "jpg");
        var blob = container.GetBlobClient($"{productId}/{Guid.NewGuid():N}.{ext}");
        await blob.UploadAsync(content, new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = contentType } });

        logger.LogInformation("Uploaded image for product {ProductId} to {Blob}", productId, blob.Name);
        return blob.Uri.ToString();
    }
}
