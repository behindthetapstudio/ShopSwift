using Azure.Communication.Email;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

// Episode 11: Azure Functions (isolated worker) on the Consumption plan: 1 million executions a month free.
var builder = FunctionsApplication.CreateBuilder(args);

if (Environment.GetEnvironmentVariable("Email__Endpoint") is { Length: > 0 } emailEndpoint)
    builder.Services.AddSingleton(new EmailClient(new Uri(emailEndpoint), new Azure.Identity.DefaultAzureCredential()));

// Episode 12: the saga calls the Catalog and Orders services over HTTP.
builder.Services.AddHttpClient("catalog", c => c.BaseAddress = new Uri(Environment.GetEnvironmentVariable("Services__Catalog") ?? "http://localhost:5201"));
builder.Services.AddHttpClient("orders", c => c.BaseAddress = new Uri(Environment.GetEnvironmentVariable("Services__Orders") ?? "http://localhost:5202"));

builder.Build().Run();
