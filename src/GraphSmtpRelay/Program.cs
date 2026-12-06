using Azure.Identity;

using GraphSmtpRelay.Extensions;

var builder = Host.CreateApplicationBuilder(args);

var credential = new DefaultAzureCredential();

builder
    .AddAzureAppConfiguration(credential)
    .AddAzureMonitor(credential)
    .AddGraphClient(credential);

builder.Services
    .AddSmtpOptions()
    .AddGraphSmtpRelayService();

var host = builder.Build();
await host.RunAsync();