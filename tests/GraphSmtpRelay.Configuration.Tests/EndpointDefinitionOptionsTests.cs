namespace GraphSmtpRelay.Configuration.Tests;

using System.Globalization;
using System.Security.Authentication;

/// <summary>
/// Represents tests for validating <see cref="EndpointDefinitionOptions"/>.
/// </summary>
/// <remarks>
/// Validation checks only the values and their consistency, so the certificate and password paths used here do not need to exist.
/// </remarks>
[TestClass]
public sealed class EndpointDefinitionOptionsTests
{
    private const string Base64Certificate = "TUlJQw==";
    private const string CertificatePasswordPath = "/run/secrets/nonexistent/password.txt";
    private const string CertificatePath = "/run/secrets/nonexistent/server.pfx";
    private const string EmptyValue = "";
    private const string HostNameAddress = "localhost";
    private const string IPv4Address = "127.0.0.1";
    private const string IPv4AnyAddress = "0.0.0.0";
    private const string IPv6AnyAddress = "::";
    private const string OutOfRangeAddress = "256.0.0.1";
    private const string Password = "P@ss word";
    private const int Port = 2525;
    private const int PortAboveRange = 65536;
    private const int PortBelowRange = 0;
    private const string SessionTimeoutAboveRange = "24.20:31:23.6480000";
    private const string SessionTimeoutBelowRange = "00:00:00";
    private const SslProtocols UndefinedSslProtocols = (SslProtocols)1;
    private const string WhitespaceValue = " ";

    /// <summary>
    /// Verifies that a base64-encoded certificate combined with a password fails validation, since the value must be a PKCS#12 without a password.
    /// </summary>
    [TestMethod]
    public void GivenBase64CertificateWithPassword_WhenValidated_ThenConflictErrorIsReturned()
    {
        // Arrange
        string[] expectedMemberNames = [nameof(EndpointDefinitionOptions.CertificatePassword), nameof(EndpointDefinitionOptions.Certificate)];
        var options = new EndpointDefinitionOptions
        {
            Address = IPv4Address,
            Certificate = Base64Certificate,
            CertificatePassword = Password,
            Port = Port
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        CollectionAssert.AreEquivalent(expectedMemberNames, [.. result.MemberNames], StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that a base64-encoded certificate combined with a password file fails validation, since the value must be a PKCS#12 without a password.
    /// </summary>
    [TestMethod]
    public void GivenBase64CertificateWithPasswordPath_WhenValidated_ThenConflictErrorIsReturned()
    {
        // Arrange
        string[] expectedMemberNames = [nameof(EndpointDefinitionOptions.CertificatePasswordPath), nameof(EndpointDefinitionOptions.Certificate)];
        var options = new EndpointDefinitionOptions
        {
            Address = IPv4Address,
            Certificate = Base64Certificate,
            CertificatePasswordPath = CertificatePasswordPath,
            Port = Port
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        CollectionAssert.AreEquivalent(expectedMemberNames, [.. result.MemberNames], StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that setting both a certificate file and a base64-encoded certificate fails validation.
    /// </summary>
    [TestMethod]
    public void GivenCertificatePathAndCertificate_WhenValidated_ThenConflictErrorIsReturned()
    {
        // Arrange
        string[] expectedMemberNames = [nameof(EndpointDefinitionOptions.CertificatePath), nameof(EndpointDefinitionOptions.Certificate)];
        var options = new EndpointDefinitionOptions
        {
            Address = IPv4Address,
            Certificate = Base64Certificate,
            CertificatePath = CertificatePath,
            Port = Port
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        CollectionAssert.AreEquivalent(expectedMemberNames, [.. result.MemberNames], StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that a certificate file without a password passes validation, since a PKCS#12 without a password is valid.
    /// </summary>
    [TestMethod]
    public void GivenCertificatePathWithoutPassword_WhenValidated_ThenNoErrorsAreReturned()
    {
        // Arrange
        var options = new EndpointDefinitionOptions
        {
            Address = IPv4Address,
            CertificatePath = CertificatePath,
            Port = Port
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        Assert.IsEmpty(results);
    }

    /// <summary>
    /// Verifies that a certificate file with a password passes validation.
    /// </summary>
    [TestMethod]
    public void GivenCertificatePathWithPassword_WhenValidated_ThenNoErrorsAreReturned()
    {
        // Arrange
        var options = new EndpointDefinitionOptions
        {
            Address = IPv4Address,
            CertificatePassword = Password,
            CertificatePath = CertificatePath,
            Port = Port
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        Assert.IsEmpty(results);
    }

    /// <summary>
    /// Verifies that a certificate file with a password file passes validation.
    /// </summary>
    [TestMethod]
    public void GivenCertificatePathWithPasswordPath_WhenValidated_ThenNoErrorsAreReturned()
    {
        // Arrange
        var options = new EndpointDefinitionOptions
        {
            Address = IPv4Address,
            CertificatePasswordPath = CertificatePasswordPath,
            CertificatePath = CertificatePath,
            Port = Port
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        Assert.IsEmpty(results);
    }

    /// <summary>
    /// Verifies that an empty base64-encoded certificate fails validation.
    /// </summary>
    /// <param name="certificate">The empty certificate.</param>
    [TestMethod]
    [DataRow(EmptyValue)]
    [DataRow(WhitespaceValue)]
    public void GivenEmptyCertificate_WhenValidated_ThenFieldErrorIsReturned(string certificate)
    {
        // Arrange
        const string expectedMemberName = nameof(EndpointDefinitionOptions.Certificate);
        var options = new EndpointDefinitionOptions
        {
            Address = IPv4Address,
            Certificate = certificate,
            Port = Port
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        var memberName = Assert.ContainsSingle(result.MemberNames);
        Assert.AreEqual(expectedMemberName, memberName, StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that an empty password file path fails validation.
    /// </summary>
    /// <param name="certificatePasswordPath">The empty password file path.</param>
    [TestMethod]
    [DataRow(EmptyValue)]
    [DataRow(WhitespaceValue)]
    public void GivenEmptyCertificatePasswordPath_WhenValidated_ThenFieldErrorIsReturned(string certificatePasswordPath)
    {
        // Arrange
        const string expectedMemberName = nameof(EndpointDefinitionOptions.CertificatePasswordPath);
        var options = new EndpointDefinitionOptions
        {
            Address = IPv4Address,
            CertificatePasswordPath = certificatePasswordPath,
            CertificatePath = CertificatePath,
            Port = Port
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        var memberName = Assert.ContainsSingle(result.MemberNames);
        Assert.AreEqual(expectedMemberName, memberName, StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that an empty certificate file path fails validation.
    /// </summary>
    /// <param name="certificatePath">The empty certificate file path.</param>
    [TestMethod]
    [DataRow(EmptyValue)]
    [DataRow(WhitespaceValue)]
    public void GivenEmptyCertificatePath_WhenValidated_ThenFieldErrorIsReturned(string certificatePath)
    {
        // Arrange
        const string expectedMemberName = nameof(EndpointDefinitionOptions.CertificatePath);
        var options = new EndpointDefinitionOptions
        {
            Address = IPv4Address,
            CertificatePath = certificatePath,
            Port = Port
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        var memberName = Assert.ContainsSingle(result.MemberNames);
        Assert.AreEqual(expectedMemberName, memberName, StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that a missing address, or one that is not an IP address, fails validation with a single error.
    /// </summary>
    /// <param name="address">The invalid address.</param>
    [TestMethod]
    [DataRow(EmptyValue)]
    [DataRow(WhitespaceValue)]
    [DataRow(HostNameAddress)]
    [DataRow(OutOfRangeAddress)]
    public void GivenInvalidAddress_WhenValidated_ThenAddressErrorIsReturned(string address)
    {
        // Arrange
        const string expectedMemberName = nameof(EndpointDefinitionOptions.Address);
        var options = new EndpointDefinitionOptions
        {
            Address = address,
            Port = Port
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        var memberName = Assert.ContainsSingle(result.MemberNames);
        Assert.AreEqual(expectedMemberName, memberName, StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that a port outside the valid TCP port range fails validation.
    /// </summary>
    /// <param name="port">The out of range port.</param>
    [TestMethod]
    [DataRow(PortBelowRange)]
    [DataRow(PortAboveRange)]
    public void GivenOutOfRangePort_WhenValidated_ThenPortErrorIsReturned(int port)
    {
        // Arrange
        const string expectedMemberName = nameof(EndpointDefinitionOptions.Port);
        var options = new EndpointDefinitionOptions
        {
            Address = IPv4Address,
            Port = port
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        var memberName = Assert.ContainsSingle(result.MemberNames);
        Assert.AreEqual(expectedMemberName, memberName, StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that a session timeout outside the supported range fails validation.
    /// </summary>
    /// <param name="sessionTimeout">The out of range session timeout in invariant culture format.</param>
    [TestMethod]
    [DataRow(SessionTimeoutBelowRange)]
    [DataRow(SessionTimeoutAboveRange)]
    public void GivenOutOfRangeSessionTimeout_WhenValidated_ThenSessionTimeoutErrorIsReturned(string sessionTimeout)
    {
        // Arrange
        const string expectedMemberName = nameof(EndpointDefinitionOptions.SessionTimeout);
        var options = new EndpointDefinitionOptions
        {
            Address = IPv4Address,
            Port = Port,
            SessionTimeout = TimeSpan.Parse(sessionTimeout, CultureInfo.InvariantCulture)
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        var memberName = Assert.ContainsSingle(result.MemberNames);
        Assert.AreEqual(expectedMemberName, memberName, StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that setting both a password and a password file fails validation.
    /// </summary>
    [TestMethod]
    public void GivenPasswordAndPasswordPath_WhenValidated_ThenConflictErrorIsReturned()
    {
        // Arrange
        string[] expectedMemberNames = [nameof(EndpointDefinitionOptions.CertificatePassword), nameof(EndpointDefinitionOptions.CertificatePasswordPath)];
        var options = new EndpointDefinitionOptions
        {
            Address = IPv4Address,
            CertificatePassword = Password,
            CertificatePasswordPath = CertificatePasswordPath,
            CertificatePath = CertificatePath,
            Port = Port
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        CollectionAssert.AreEquivalent(expectedMemberNames, [.. result.MemberNames], StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that a password file without any certificate fails validation, since it applies only to a certificate file.
    /// </summary>
    [TestMethod]
    public void GivenPasswordPathWithoutCertificate_WhenValidated_ThenDependencyErrorIsReturned()
    {
        // Arrange
        string[] expectedMemberNames = [nameof(EndpointDefinitionOptions.CertificatePasswordPath), nameof(EndpointDefinitionOptions.CertificatePath)];
        var options = new EndpointDefinitionOptions
        {
            Address = IPv4Address,
            CertificatePasswordPath = CertificatePasswordPath,
            Port = Port
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        CollectionAssert.AreEquivalent(expectedMemberNames, [.. result.MemberNames], StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that a password without any certificate fails validation, since it applies only to a certificate file.
    /// </summary>
    [TestMethod]
    public void GivenPasswordWithoutCertificate_WhenValidated_ThenDependencyErrorIsReturned()
    {
        // Arrange
        string[] expectedMemberNames = [nameof(EndpointDefinitionOptions.CertificatePassword), nameof(EndpointDefinitionOptions.CertificatePath)];
        var options = new EndpointDefinitionOptions
        {
            Address = IPv4Address,
            CertificatePassword = Password,
            Port = Port
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        CollectionAssert.AreEquivalent(expectedMemberNames, [.. result.MemberNames], StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that a secure endpoint with either certificate source passes validation.
    /// </summary>
    /// <param name="certificate">The base64-encoded certificate, or <see langword="null"/> when not set.</param>
    /// <param name="certificatePath">The certificate file path, or <see langword="null"/> when not set.</param>
    [TestMethod]
    [DataRow(Base64Certificate, null)]
    [DataRow(null, CertificatePath)]
    public void GivenSecureEndpointWithCertificate_WhenValidated_ThenNoErrorsAreReturned(string? certificate, string? certificatePath)
    {
        // Arrange
        var options = new EndpointDefinitionOptions
        {
            Address = IPv4Address,
            Certificate = certificate,
            CertificatePath = certificatePath,
            IsSecure = true,
            Port = Port
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        Assert.IsEmpty(results);
    }

    /// <summary>
    /// Verifies that a secure endpoint without any certificate fails validation.
    /// </summary>
    [TestMethod]
    public void GivenSecureEndpointWithoutCertificate_WhenValidated_ThenCertificateErrorIsReturned()
    {
        // Arrange
        string[] expectedMemberNames =
        [
            nameof(EndpointDefinitionOptions.CertificatePath),
            nameof(EndpointDefinitionOptions.Certificate),
            nameof(EndpointDefinitionOptions.IsSecure)
        ];
        var options = new EndpointDefinitionOptions
        {
            Address = IPv4Address,
            IsSecure = true,
            Port = Port
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        CollectionAssert.AreEquivalent(expectedMemberNames, [.. result.MemberNames], StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that a TLS protocols value that is not a combination of defined flags fails validation.
    /// </summary>
    [TestMethod]
    public void GivenUndefinedSslProtocols_WhenValidated_ThenSupportedSslProtocolsErrorIsReturned()
    {
        // Arrange
        const string expectedMemberName = nameof(EndpointDefinitionOptions.SupportedSslProtocols);
        var options = new EndpointDefinitionOptions
        {
            Address = IPv4Address,
            Port = Port,
            SupportedSslProtocols = UndefinedSslProtocols
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        var memberName = Assert.ContainsSingle(result.MemberNames);
        Assert.AreEqual(expectedMemberName, memberName, StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that a base64-encoded certificate without a password passes validation.
    /// </summary>
    [TestMethod]
    public void GivenUnprotectedBase64Certificate_WhenValidated_ThenNoErrorsAreReturned()
    {
        // Arrange
        var options = new EndpointDefinitionOptions
        {
            Address = IPv4Address,
            Certificate = Base64Certificate,
            Port = Port
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        Assert.IsEmpty(results);
    }

    /// <summary>
    /// Verifies that IPv4 and IPv6 addresses pass validation.
    /// </summary>
    /// <param name="address">The valid address.</param>
    [TestMethod]
    [DataRow(IPv4AnyAddress)]
    [DataRow(IPv4Address)]
    [DataRow(IPv6AnyAddress)]
    public void GivenValidAddress_WhenValidated_ThenNoErrorsAreReturned(string address)
    {
        // Arrange
        var options = new EndpointDefinitionOptions
        {
            Address = address,
            Port = Port
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        Assert.IsEmpty(results);
    }
}