using System.Text.Json;
using Azure;
using Azure.Communication.Email;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using ShopSwift.Contracts;

namespace ShopSwift.Notifications;

// Runs once per OrderPlaced message. If it throws, Service Bus retries; after 5 failures the message
// moves to the dead-letter queue, so nothing is ever silently lost.
public class OrderEmails(ILogger<OrderEmails> logger, EmailClient? email = null)
{
    [Function(nameof(SendOrderConfirmation))]
    public async Task SendOrderConfirmation(
        [ServiceBusTrigger("order-placed", Connection = "ServiceBus")] string body)
    {
        var e = JsonSerializer.Deserialize<OrderPlaced>(body, JsonSerializerOptions.Web)!;
        var lines = string.Join("", e.Lines.Select(l => $"<li>{l.Quantity} × {l.ProductName} — ₹{l.UnitPrice * l.Quantity:N0}</li>"));
        var html = $"<h2>Thanks, {e.CustomerName}!</h2><p>Order #{e.OrderId} is confirmed.</p><ul>{lines}</ul><p><b>Total: ₹{e.Total:N0}</b></p>";

        if (email is null)
        {
            logger.LogInformation("(no email service configured) confirmation for order {OrderId} to {Email}", e.OrderId, e.CustomerEmail);
            return;
        }

        var sender = Environment.GetEnvironmentVariable("Email__Sender")!;   // e.g. DoNotReply@<your Azure-managed domain>
        await email.SendAsync(WaitUntil.Started, sender, e.CustomerEmail, $"ShopSwift order #{e.OrderId} confirmed", html);
        logger.LogInformation("Confirmation email for order {OrderId} queued", e.OrderId);
    }
}
