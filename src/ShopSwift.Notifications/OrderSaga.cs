using System.Net.Http.Json;
using System.Text.Json;
using Azure;
using Azure.Communication.Email;
using Microsoft.Azure.Functions.Worker;
using Microsoft.DurableTask;
using Microsoft.DurableTask.Client;
using Microsoft.Extensions.Logging;
using ShopSwift.Contracts;

namespace ShopSwift.Notifications;

// Episode 12: the order saga with Durable Functions.
// An order touches three services with three databases, so there is no single transaction.
// A saga runs the steps one by one and, if a step fails, runs "compensating" steps that undo the earlier ones.
//
//   OrderPlaced ──► charge payment ──ok──► mark Paid ──► email confirmation
//                        │
//                      failed ──► release stock (undo) ──► mark Cancelled ──► email "sorry"
//
// Durable Functions saves the saga's progress after every step, so a crash or restart resumes where it stopped.
public class OrderSaga(ILogger<OrderSaga> logger, IHttpClientFactory http, EmailClient? email = null)
{
    // 1. Service Bus message → start one saga per order (instance id = order id, so duplicates don't start twice).
    [Function(nameof(StartOrderSaga))]
    public async Task StartOrderSaga(
        [ServiceBusTrigger("order-placed", Connection = "ServiceBus")] string body,
        [DurableClient] DurableTaskClient durable)
    {
        var e = JsonSerializer.Deserialize<OrderPlaced>(body, JsonSerializerOptions.Web)!;
        var instanceId = $"order-{e.OrderId}";
        if (await durable.GetInstanceAsync(instanceId) is not null) return;   // already running or done
        await durable.ScheduleNewOrchestrationInstanceAsync(nameof(RunOrderSaga), e, new StartOrchestrationOptions(instanceId));
        logger.LogInformation("Saga {Instance} started", instanceId);
    }

    // 2. The orchestrator: only decisions and calls to activities, no I/O of its own (it gets replayed).
    [Function(nameof(RunOrderSaga))]
    public async Task<string> RunOrderSaga([OrchestrationTrigger] TaskOrchestrationContext ctx)
    {
        var order = ctx.GetInput<OrderPlaced>()!;
        var retry = TaskOptions.FromRetryPolicy(new RetryPolicy(maxNumberOfAttempts: 3, firstRetryInterval: TimeSpan.FromSeconds(5)));

        var paid = await ctx.CallActivityAsync<bool>(nameof(ChargePayment), order, retry);
        if (paid)
        {
            await ctx.CallActivityAsync(nameof(SetStatus), new StatusChange(order.OrderId, "Paid"), retry);
            await ctx.CallActivityAsync(nameof(SendEmail), new EmailRequest(order, true), retry);
            return "Paid";
        }

        // Compensation: undo what already happened, in reverse order.
        await ctx.CallActivityAsync(nameof(ReleaseStock), order, retry);
        await ctx.CallActivityAsync(nameof(SetStatus), new StatusChange(order.OrderId, "Cancelled"), retry);
        await ctx.CallActivityAsync(nameof(SendEmail), new EmailRequest(order, false), retry);
        return "Cancelled";
    }

    // A pretend payment provider: declines orders above ₹50,000 so we can watch the compensation run.
    [Function(nameof(ChargePayment))]
    public bool ChargePayment([ActivityTrigger] OrderPlaced order)
    {
        var approved = order.Total <= 50_000m;
        logger.LogInformation("Payment for order {OrderId}: {Result}", order.OrderId, approved ? "approved" : "declined");
        return approved;
    }

    [Function(nameof(SetStatus))]
    public async Task SetStatus([ActivityTrigger] StatusChange input) =>
        (await http.CreateClient("orders").PatchAsJsonAsync($"/orders/{input.OrderId}/status", new { status = input.Status }))
            .EnsureSuccessStatusCode();

    [Function(nameof(ReleaseStock))]
    public async Task ReleaseStock([ActivityTrigger] OrderPlaced order) =>
        (await http.CreateClient("catalog").PostAsJsonAsync("/products/release",
            order.Lines.Select(l => new StockLine(l.ProductId, l.Quantity)).ToList())).EnsureSuccessStatusCode();

    [Function(nameof(SendEmail))]
    public async Task SendEmail([ActivityTrigger] EmailRequest input)
    {
        var (o, paid) = (input.Order, input.Paid);
        var subject = paid ? $"ShopSwift order #{o.OrderId} confirmed" : $"ShopSwift order #{o.OrderId} was cancelled";
        var lines = string.Join("", o.Lines.Select(l => $"<li>{l.Quantity} × {l.ProductName}</li>"));
        var html = paid
            ? $"<h2>Thanks, {o.CustomerName}!</h2><p>Order #{o.OrderId} is paid and confirmed.</p><ul>{lines}</ul><p><b>Total: ₹{o.Total:N0}</b></p>"
            : $"<h2>Sorry, {o.CustomerName}</h2><p>Your payment for order #{o.OrderId} was declined, so we cancelled it. Nothing was charged.</p>";

        if (email is null) { logger.LogInformation("(no email service) {Subject} → {To}", subject, o.CustomerEmail); return; }
        await email.SendAsync(WaitUntil.Started, Environment.GetEnvironmentVariable("Email__Sender")!, o.CustomerEmail, subject, html);
    }
}

// Activity inputs are serialized between steps, so they're records (named properties), not tuples.
public record StatusChange(int OrderId, string Status);
public record EmailRequest(OrderPlaced Order, bool Paid);
