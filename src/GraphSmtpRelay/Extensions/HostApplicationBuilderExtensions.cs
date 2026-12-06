namespace GraphSmtpRelay.Extensions;

using System.Reflection;

using Azure.Core;
using Azure.Monitor.OpenTelemetry.Exporter;

using GraphSmtpRelay.Configuration;

using Microsoft.Extensions.Configuration.AzureAppConfiguration;
using Microsoft.Graph;

using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;

using AzureAppConfigurationOptions = GraphSmtpRelay.Configuration.AzureAppConfigurationOptions;

/// <summary>
/// Represents a set of extension members for configuring an <see cref="IHostApplicationBuilder"/>.
/// </summary>
public static class HostApplicationBuilderExtensions
{
    /// <summary>
    /// Provides extension members for an <see cref="IHostApplicationBuilder"/>.
    /// </summary>
    /// <param name="builder">The host application builder to configure.</param>
    extension(IHostApplicationBuilder builder)
    {
        /// <summary>
        /// Adds Azure App Configuration as a configuration source when it is enabled in the settings.
        /// </summary>
        /// <param name="credential">The credential used to authenticate to Azure App Configuration.</param>
        /// <returns>The same host application builder, so calls can be chained.</returns>
        public IHostApplicationBuilder AddAzureAppConfiguration(TokenCredential credential)
        {
            ArgumentNullException.ThrowIfNull(builder);
            ArgumentNullException.ThrowIfNull(credential);

            var options = builder.Configuration.GetSection(AzureAppConfigurationOptions.SectionName).Get<AzureAppConfigurationOptions>() ?? new();
            if (!options.Enabled)
            {
                return builder;
            }

            builder.Configuration
                .AddAzureAppConfiguration(o =>
                {
                    o.Connect(options.Endpoint, credential);

                    // Loads the unlabeled key-values first, then the key-values labeled with the environment name, which override them.
                    o.Select(KeyFilter.Any);
                    o.Select(KeyFilter.Any, builder.Environment.EnvironmentName);

                    o.ConfigureKeyVault(keyVaultOptions => keyVaultOptions.SetCredential(credential));
                });

            return builder;
        }

        /// <summary>
        /// Adds the Azure Monitor exporter for logs, traces, and metrics when it is enabled in the settings, and sets the service name and version on the telemetry resource.
        /// </summary>
        /// <param name="credential">The credential used to authenticate to Azure Monitor.</param>
        /// <returns>The same host application builder, so calls can be chained.</returns>
        public IHostApplicationBuilder AddAzureMonitor(TokenCredential credential)
        {
            ArgumentNullException.ThrowIfNull(builder);
            ArgumentNullException.ThrowIfNull(credential);

            var options = builder.Configuration.GetSection(AzureMonitorOptions.SectionName).Get<AzureMonitorOptions>() ?? new();
            if (!options.Enabled)
            {
                return builder;
            }

            var serviceVersion = typeof(HostApplicationBuilderExtensions).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                .InformationalVersion;

            builder.Services
                .AddOpenTelemetry()
                .UseAzureMonitorExporter(o =>
                {
                    o.ConnectionString = options.ConnectionString;
                    o.Credential = credential;
                })
                .ConfigureResource(resource => resource.AddService(serviceName: builder.Environment.ApplicationName, serviceVersion: serviceVersion));

            builder.Services.Configure<OpenTelemetryLoggerOptions>(o => o.IncludeScopes = true);

            return builder;
        }

        /// <summary>
        /// Adds a singleton Microsoft Graph client that authenticates with the given credential.
        /// </summary>
        /// <param name="credential">The credential used to authenticate to Microsoft Graph.</param>
        /// <returns>The same host application builder, so calls can be chained.</returns>
        public IHostApplicationBuilder AddGraphClient(TokenCredential credential)
        {
            ArgumentNullException.ThrowIfNull(builder);
            ArgumentNullException.ThrowIfNull(credential);

            var options = builder.Configuration.GetSection(GraphOptions.SectionName).Get<GraphOptions>() ?? new();
            string[] scopes = options.Scopes.Count > 0
                ? [.. options.Scopes]
                : [GraphOptions.DefaultScope];

            builder.Services.AddSingleton(_ => new GraphServiceClient(credential, scopes));

            return builder;
        }
    }
}