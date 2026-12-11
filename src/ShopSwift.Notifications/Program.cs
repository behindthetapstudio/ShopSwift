using Azure.Communication.Email;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

// Episode 11: Azure Functions (isolated worker) on the Consumption plan: 1 million executions a month free.
var builder = FunctionsApplication.CreateBuilder(args);

if (Environment.GetEnvironmentVariable("Email__Endpoint") is { Length: > 0 } emailEndpoint)
    builder.Services.AddSingleton(new EmailClient(new Uri(emailEndpoint), new Azure.Identity.DefaultAzureCredential()));

builder.Build().Run();
