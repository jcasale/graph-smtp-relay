namespace GraphSmtpRelay.Services.Worker.Extensions;

using GraphSmtpRelay.Configuration;

using SmtpServer;

/// <summary>
/// Represents a set of extension members for mapping an <see cref="SmtpOptions"/> to the SMTP server types.
/// </summary>
internal static class SmtpOptionsExtensions
{
    // The maximum message size in bytes, which is 4 MB.
    private const int MaxMessageSize = 4 * 1024 * 1024;

    /// <summary>
    /// Provides extension members for an <see cref="SmtpOptions"/>.
    /// </summary>
    /// <param name="options">The SMTP options to map.</param>
    extension(SmtpOptions options)
    {
        /// <summary>
        /// Maps the SMTP options and the endpoint definitions to the options consumed by the SMTP server.
        /// </summary>
        /// <remarks>
        /// Microsoft documents the 4 MB request size limit in its general Microsoft Graph API documentation, <see href="https://learn.microsoft.com/en-us/graph/use-the-api#request-size-limits"/>.
        /// Larger messages sizes require creating a draft before sending the message.
        /// </remarks>
        /// <param name="endpoints">The endpoint definitions the server listens on.</param>
        /// <returns>The SMTP server options.</returns>
        public ISmtpServerOptions ToSmtpServerOptions(IEnumerable<IEndpointDefinition> endpoints)
        {
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(endpoints);

            var builder = new SmtpServerOptionsBuilder()
                .ServerName(options.ServerName)
                .CommandWaitTimeout(options.CommandWaitTimeout)
                .MaxMessageSize(MaxMessageSize, MaxMessageSizeHandling.Strict)
                .MaxRetryCount(options.MaxRetryCount)
                .NetworkBufferSize(options.NetworkBufferSize);

            foreach (var endpoint in endpoints)
            {
                builder.Endpoint(endpoint);
            }

            return builder.Build();
        }
    }
}