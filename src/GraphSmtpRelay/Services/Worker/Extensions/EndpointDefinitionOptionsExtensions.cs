namespace GraphSmtpRelay.Services.Worker.Extensions;

using System.Net;
using System.Security.Cryptography.X509Certificates;

using GraphSmtpRelay.Configuration;

using SmtpServer;

/// <summary>
/// Represents a set of extension members for mapping an <see cref="EndpointDefinitionOptions"/> to the SMTP server types.
/// </summary>
internal static class EndpointDefinitionOptionsExtensions
{
    /// <summary>
    /// Provides extension members for an <see cref="EndpointDefinitionOptions"/>.
    /// </summary>
    /// <param name="options">The endpoint options to map.</param>
    extension(EndpointDefinitionOptions options)
    {
        /// <summary>
        /// Gets a value indicating whether the endpoint has a certificate source, so it serves TLS rather than plain text only.
        /// </summary>
        public bool HasCertificate =>
            !string.IsNullOrWhiteSpace(options.CertificatePath) || !string.IsNullOrWhiteSpace(options.Certificate);

        /// <summary>
        /// Maps the endpoint options to an SMTP server endpoint definition that serves plain text only.
        /// </summary>
        /// <returns>The endpoint definition.</returns>
        /// <exception cref="ArgumentNullException">The options is <see langword="null"/>.</exception>
        public IEndpointDefinition ToEndpointDefinition()
        {
            ArgumentNullException.ThrowIfNull(options);

            // TLS related settings only apply to an endpoint with a certificate, so they are not set.
            return new EndpointDefinitionBuilder()
                .Endpoint(new(IPAddress.Parse(options.Address), options.Port))
                .SessionTimeout(options.SessionTimeout)
                .Build();
        }

        /// <summary>
        /// Maps the endpoint options to an SMTP server endpoint definition that serves TLS sessions with a certificate.
        /// </summary>
        /// <param name="certificate">The server certificate to use for TLS sessions.</param>
        /// <returns>The endpoint definition.</returns>
        /// <exception cref="ArgumentNullException">The options or the certificate is <see langword="null"/>.</exception>
        public IEndpointDefinition ToEndpointDefinition(X509Certificate2 certificate)
        {
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(certificate);

            return new EndpointDefinitionBuilder()
                .Endpoint(new(IPAddress.Parse(options.Address), options.Port))
                .IsSecure(options.IsSecure)
                .SessionTimeout(options.SessionTimeout)
                .SupportedSslProtocols(options.SupportedSslProtocols)
                .Certificate(certificate)
                .Build();
        }
    }
}