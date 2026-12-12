using Azure.Messaging.EventGrid;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Blobs.Specialized;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace ShopSwift.Notifications;

// Episode 13: Event Grid tells us the moment a new product photo lands in Blob Storage
// (event type Microsoft.Storage.BlobCreated). We make a 400 px wide thumbnail next to it.
// No polling, no timers: Event Grid pushes the event, and the first 100,000 operations a month are free.
public class Thumbnails(BlobServiceClient blobs, ILogger<Thumbnails> logger)
{
    [Function(nameof(MakeThumbnail))]
    public async Task MakeThumbnail([EventGridTrigger] EventGridEvent e)
    {
        var data = e.Data.ToObjectFromJson<BlobCreatedData>(new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));   // the event says "url", our record says Url
        var uri = new BlobUriBuilder(new Uri(data.Url));
        if (uri.BlobContainerName != "products" || uri.BlobName.Contains("/thumb-")) return;   // ignore our own output

        var source = blobs.GetBlobContainerClient("products").GetBlobClient(uri.BlobName);
        await using var input = await source.OpenReadAsync();
        using var original = SKBitmap.Decode(input);
        if (original is null) { logger.LogWarning("{Blob} is not an image", uri.BlobName); return; }

        var width = Math.Min(400, original.Width);
        var height = (int)(original.Height * (width / (double)original.Width));
        using var resized = original.Resize(new SKImageInfo(width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var jpg = SKImage.FromBitmap(resized).Encode(SKEncodedImageFormat.Jpeg, 80);

        var folder = Path.GetDirectoryName(uri.BlobName)!.Replace('\\', '/');
        var target = source.GetParentBlobContainerClient().GetBlobClient($"{folder}/thumb-{Path.GetFileNameWithoutExtension(uri.BlobName)}.jpg");
        await target.UploadAsync(jpg.AsStream(), new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = "image/jpeg" } });
        logger.LogInformation("Thumbnail {Width}x{Height} written for {Blob}", width, height, uri.BlobName);
    }

    private record BlobCreatedData(string Url);
}
