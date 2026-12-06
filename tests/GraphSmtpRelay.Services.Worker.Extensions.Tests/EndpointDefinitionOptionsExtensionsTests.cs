namespace GraphSmtpRelay.Services.Worker.Extensions.Tests;

using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

using Common.TestData;

using GraphSmtpRelay.Configuration;

/// <summary>
/// Represents tests for mapping an <see cref="EndpointDefinitionOptions"/> to the SMTP server types.
/// </summary>
[TestClass]
public sealed class EndpointDefinitionOptionsExtensionsTests
{
    private const string Address = "127.0.0.1";
    private const string Base64Certificate = "TUlJQw==";
    private const string CertificatePath = "/run/secrets/server.pfx";
    private const int Port = 2525;
    private const string Whitespace = " ";

    /// <summary>
    /// Verifies that an endpoint has a certificate only when a certificate path or a base64-encoded certificate is set.
    /// </summary>
    /// <param name="certificatePath">The certificate path, or <see langword="null"/> when it is not set.</param>
    /// <param name="certificate">The base64-encoded certificate, or <see langword="null"/> when it is not set.</param>
    /// <param name="expected">Whether the endpoint is expected to have a certificate.</param>
    [TestMethod]
    [DataRow(CertificatePath, null, true)]
    [DataRow(null, Base64Certificate, true)]
    [DataRow(null, null, false)]
    [DataRow(Whitespace, Whitespace, false)]
    public void GivenCertificateSource_WhenHasCertificateChecked_ThenSourceIsReported(string? certificatePath, string? certificate, bool expected)
    {
        // Arrange
        var options = new EndpointDefinitionOptions
        {
            Address = Address,
            Certificate = certificate,
            CertificatePath = certificatePath,
            Port = Port
        };

        // Act
        var hasCertificate = options.HasCertificate;

        // Assert
        Assert.AreEqual(expected, hasCertificate);
    }

    /// <summary>
    /// Verifies that every endpoint setting and the certificate map to the endpoint definition for an endpoint that serves TLS sessions.
    /// </summary>
    [TestMethod]
    public void GivenEndpointOptionsWithCertificate_WhenMappedToEndpointDefinition_ThenValuesAreMapped()
    {
        // Arrange
        const SslProtocols expectedSupportedSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;
        var expectedEndpoint = new IPEndPoint(IPAddress.Parse(Address), Port);
        var expectedSessionTimeout = TimeSpan.FromSeconds(90);
        var options = new EndpointDefinitionOptions
        {
            Address = Address,
            IsSecure = true,
            Port = Port,
            SessionTimeout = expectedSessionTimeout,
            SupportedSslProtocols = expectedSupportedSslProtocols
        };
        using var certificate = X509Certificate2.CreateFromPem(TestCertificate.Default.GetPem());

        // Act
        var definition = options.ToEndpointDefinition(certificate);
        var serverCertificate = definition.CertificateFactory?.GetServerCertificate(null);

        // Assert
        Assert.AreEqual(expectedEndpoint, definition.Endpoint);
        Assert.IsTrue(definition.IsSecure);
        Assert.AreEqual(expectedSessionTimeout, definition.SessionTimeout);
        Assert.AreEqual(expectedSupportedSslProtocols, definition.SupportedSslProtocols);
        Assert.AreSame(certificate, serverCertificate);
    }

    /// <summary>
    /// Verifies that the endpoint settings map to the endpoint definition for an endpoint without a certificate, so it serves plain text only.
    /// </summary>
    [TestMethod]
    public void GivenEndpointOptionsWithoutCertificate_WhenMappedToEndpointDefinition_ThenValuesAreMapped()
    {
        // Arrange
        var expectedEndpoint = new IPEndPoint(IPAddress.Parse(Address), Port);
        var expectedSessionTimeout = TimeSpan.FromSeconds(90);
        var options = new EndpointDefinitionOptions
        {
            Address = Address,
            Port = Port,
            SessionTimeout = expectedSessionTimeout
        };

        // Act
        var definition = options.ToEndpointDefinition();

        // Assert
        Assert.AreEqual(expectedEndpoint, definition.Endpoint);
        Assert.AreEqual(expectedSessionTimeout, definition.SessionTimeout);
        Assert.IsNull(definition.CertificateFactory);
    }

    /// <summary>
    /// Verifies that mapping with a <see langword="null"/> certificate is rejected.
    /// </summary>
    [TestMethod]
    public void GivenNullCertificate_WhenMappedToEndpointDefinition_ThenThrows()
    {
        // Arrange
        X509Certificate2 certificate = null!;
        var options = new EndpointDefinitionOptions
        {
            Address = Address,
            Port = Port
        };

        // Act & Assert
        Assert.ThrowsExactly<ArgumentNullException>(() => options.ToEndpointDefinition(certificate));
    }
}