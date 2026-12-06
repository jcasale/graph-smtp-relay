namespace GraphSmtpRelay.Services.Worker.Tests;

using System.Security.Cryptography;

using Common.TestData;

using GraphSmtpRelay.Configuration;

/// <summary>
/// Represents tests for loading the server certificate with <see cref="CertificateLoader"/>.
/// </summary>
[TestClass]
public sealed class CertificateLoaderTests : IDisposable
{
    private const string Address = "127.0.0.1";
    private const string CertificateFileName = "server.pfx";
    private const string PasswordFileName = "password.txt";
    private const int Port = 2525;

    private static readonly string PasswordFileContent = TestCertificate.Password + "\r\n";

    private readonly string _directory;

    /// <summary>
    /// Initializes a new instance of the <see cref="CertificateLoaderTests"/> class.
    /// </summary>
    public CertificateLoaderTests() => _directory = Directory.CreateTempSubdirectory().FullName;

    /// <summary>
    /// Deletes the temporary directory that holds the files written by the test.
    /// </summary>
    public void Dispose() => Directory.Delete(_directory, recursive: true);

    /// <summary>
    /// Verifies that endpoint options with a base64-encoded certificate load the certificate together with its private key.
    /// </summary>
    [TestMethod]
    public void GivenBase64CertificateOptions_WhenLoaded_ThenCertificateWithPrivateKeyIsReturned()
    {
        // Arrange
        var expectedHash = TestCertificate.Default.Hash;
        var options = new EndpointDefinitionOptions
        {
            Address = Address,
            Certificate = Convert.ToBase64String(TestCertificate.Default.GetUnprotected()),
            Port = Port
        };

        // Act
        using var certificate = CertificateLoader.Load(options);

        // Assert
        Assert.IsTrue(certificate.HasPrivateKey);
        Assert.AreEqual(expectedHash, certificate.GetCertHashString(HashAlgorithmName.SHA256), StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that a certificate file loads with the password read from a password file whose trailing line break is ignored.
    /// </summary>
    [TestMethod]
    public void GivenCertificateFileWithPasswordFile_WhenLoaded_ThenCertificateWithPrivateKeyIsReturned()
    {
        // Arrange
        var expectedHash = TestCertificate.Default.Hash;
        var options = new EndpointDefinitionOptions
        {
            Address = Address,
            CertificatePasswordPath = WriteFile(PasswordFileName, PasswordFileContent),
            CertificatePath = WriteFile(CertificateFileName, TestCertificate.Default.GetPasswordProtected()),
            Port = Port
        };

        // Act
        using var certificate = CertificateLoader.Load(options);

        // Assert
        Assert.IsTrue(certificate.HasPrivateKey);
        Assert.AreEqual(expectedHash, certificate.GetCertHashString(HashAlgorithmName.SHA256), StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that endpoint options with a certificate file and password load the certificate together with its private key.
    /// </summary>
    [TestMethod]
    public void GivenCertificatePathOptions_WhenLoaded_ThenCertificateWithPrivateKeyIsReturned()
    {
        // Arrange
        var expectedHash = TestCertificate.Default.Hash;
        var options = new EndpointDefinitionOptions
        {
            Address = Address,
            CertificatePassword = TestCertificate.Password,
            CertificatePath = WriteFile(CertificateFileName, TestCertificate.Default.GetPasswordProtected()),
            Port = Port
        };

        // Act
        using var certificate = CertificateLoader.Load(options);

        // Assert
        Assert.IsTrue(certificate.HasPrivateKey);
        Assert.AreEqual(expectedHash, certificate.GetCertHashString(HashAlgorithmName.SHA256), StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that endpoint options without a certificate source are rejected, since the caller must check for a certificate source first.
    /// </summary>
    [TestMethod]
    public void GivenNoCertificate_WhenLoaded_ThenLoadIsRejected()
    {
        // Arrange
        var options = new EndpointDefinitionOptions
        {
            Address = Address,
            Port = Port
        };

        // Act and Assert
        Assert.ThrowsExactly<ArgumentException>(() => CertificateLoader.Load(options));
    }

    /// <summary>
    /// Writes binary content to a file in the temporary directory.
    /// </summary>
    /// <param name="fileName">The name of the file.</param>
    /// <param name="content">The content to write.</param>
    /// <returns>The full path to the file.</returns>
    private string WriteFile(string fileName, byte[] content)
    {
        var path = Path.Combine(_directory, fileName);
        File.WriteAllBytes(path, content);

        return path;
    }

    /// <summary>
    /// Writes text content to a file in the temporary directory.
    /// </summary>
    /// <param name="fileName">The name of the file.</param>
    /// <param name="content">The content to write.</param>
    /// <returns>The full path to the file.</returns>
    private string WriteFile(string fileName, string content)
    {
        var path = Path.Combine(_directory, fileName);
        File.WriteAllText(path, content);

        return path;
    }
}