namespace GraphSmtpRelay.Extensions;

using GraphSmtpRelay.Configuration;
using GraphSmtpRelay.Services.Worker;

/// <summary>
/// Represents a set of extension members for configuring an <see cref="IServiceCollection"/>.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Provides extension members for an <see cref="IServiceCollection"/>.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds the <see cref="GraphSmtpRelayService"/> and its dependencies to the service collection.
        /// </summary>
        /// <returns>The same service collection, so calls can be chained.</returns>
        public IServiceCollection AddGraphSmtpRelayService()
        {
            ArgumentNullException.ThrowIfNull(services);

            services.AddTransient<SmtpServer.Storage.IMessageStore, IncomingMessageStore>();
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton<SmtpServerBuilder>();

            services.AddHostedService<GraphSmtpRelayService>();

            return services;
        }

        /// <summary>
        /// Adds <see cref="SmtpOptions"/> bound to its configuration section, validated by data annotations when the host starts.
        /// </summary>
        /// <returns>The same service collection, so calls can be chained.</returns>
        public IServiceCollection AddSmtpOptions()
        {
            ArgumentNullException.ThrowIfNull(services);

            services
                .AddOptionsWithValidateOnStart<SmtpOptions>()
                .BindConfiguration(SmtpOptions.SectionName)
                .ValidateDataAnnotations();

            return services;
        }
    }
}