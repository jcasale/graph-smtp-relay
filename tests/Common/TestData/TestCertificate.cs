namespace Common.TestData;

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

/// <summary>
/// Represents a self-signed RSA test certificate and its PKCS#12 and PEM exports, generated for a chosen validity period.
/// </summary>
/// <remarks>
/// The certificate and its key are created in memory and only exported, so no key store is touched and no key storage flags are needed on any platform.
/// Only immutable data is kept, and every export is returned as a copy, so tests running in parallel cannot affect each other.
/// </remarks>
public sealed class TestCertificate
{
    private const int KeySize = 2048;
    private const string SubjectName = "CN=localhost";

    private static readonly Lazy<TestCertificate> DefaultInstance = new(() => Create(DefaultNotBefore, DefaultNotAfter));
    private static readonly DateTimeOffset DefaultNotAfter = new(2030, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset DefaultNotBefore = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly byte[] _passwordProtected;
    private readonly byte[] _passwordProtectedWithoutPrivateKey;
    private readonly string _pem;
    private readonly byte[] _unprotected;
    private readonly byte[] _unprotectedWithoutPrivateKey;

    /// <summary>
    /// Prevents a default instance of the <see cref="TestCertificate"/> class from being created.
    /// </summary>
    /// <param name="certificate">The generated certificate with its private key.</param>
    /// <param name="publicCertificate">The generated certificate without its private key.</param>
    private TestCertificate(X509Certificate2 certificate, X509Certificate2 publicCertificate)
    {
        Hash = certificate.GetCertHashString(HashAlgorithmName.SHA256);
        NotAfter = new(certificate.NotAfter.ToUniversalTime());
        NotBefore = new(certificate.NotBefore.ToUniversalTime());
        _pem = certificate.ExportCertificatePem();
        _passwordProtected = certificate.Export(X509ContentType.Pkcs12, Password);
        _passwordProtectedWithoutPrivateKey = publicCertificate.Export(X509ContentType.Pkcs12, Password);
        _unprotected = certificate.Export(X509ContentType.Pkcs12, (string?)null);
        _unprotectedWithoutPrivateKey = publicCertificate.Export(X509ContentType.Pkcs12, (string?)null);
    }

    /// <summary>
    /// Gets a value containing the shared test certificate, generated once per test run and valid for all of 2030.
    /// </summary>
    public static TestCertificate Default => DefaultInstance.Value;

    /// <summary>
    /// Gets a value containing the password that protects the password-protected PKCS#12 exports.
    /// </summary>
    public static string Password => "P@ss word";

    /// <summary>
    /// Gets a value containing the SHA-256 hash of the certificate as a hexadecimal string.
    /// </summary>
    public string Hash { get; }

    /// <summary>
    /// Gets a value containing the time the certificate expires, in UTC, as stored in the certificate.
    /// </summary>
    public DateTimeOffset NotAfter { get; }

    /// <summary>
    /// Gets a value containing the time the certificate becomes valid, in UTC, as stored in the certificate.
    /// </summary>
    public DateTimeOffset NotBefore { get; }

    /// <summary>
    /// Gets a value containing a time in the middle of the validity period of the certificate.
    /// </summary>
    public DateTimeOffset WithinValidity => NotBefore + ((NotAfter - NotBefore) / 2);

    /// <summary>
    /// Generates a self-signed certificate with an RSA private key for a validity period, exports it, and disposes it.
    /// </summary>
    /// <param name="notBefore">The time the certificate becomes valid.</param>
    /// <param name="notAfter">The time the certificate expires.</param>
    /// <returns>The test certificate.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="notBefore"/> is not earlier than <paramref name="notAfter"/>.</exception>
    public static TestCertificate Create(DateTimeOffset notBefore, DateTimeOffset notAfter)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(notBefore, notAfter);

        using var key = RSA.Create(KeySize);
        var request = new CertificateRequest(SubjectName, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        using var certificate = request.CreateSelfSigned(notBefore, notAfter);
        using var publicCertificate = X509CertificateLoader.LoadCertificate(certificate.RawData);

        return new(certificate, publicCertificate);
    }

    /// <summary>
    /// Gets the certificate and its private key as a PKCS#12 protected by <see cref="Password"/>.
    /// </summary>
    /// <returns>A copy of the PKCS#12 content.</returns>
    public byte[] GetPasswordProtected() => [.. _passwordProtected];

    /// <summary>
    /// Gets the certificate without its private key as a PKCS#12 protected by <see cref="Password"/>.
    /// </summary>
    /// <returns>A copy of the PKCS#12 content.</returns>
    public byte[] GetPasswordProtectedWithoutPrivateKey() => [.. _passwordProtectedWithoutPrivateKey];

    /// <summary>
    /// Gets the certificate without its private key as PEM text.
    /// </summary>
    /// <returns>The PEM content.</returns>
    public string GetPem() => _pem;

    /// <summary>
    /// Gets the certificate and its private key as a PKCS#12 without a password.
    /// </summary>
    /// <returns>A copy of the PKCS#12 content.</returns>
    public byte[] GetUnprotected() => [.. _unprotected];

    /// <summary>
    /// Gets the certificate without its private key as a PKCS#12 without a password.
    /// </summary>
    /// <returns>A copy of the PKCS#12 content.</returns>
    public byte[] GetUnprotectedWithoutPrivateKey() => [.. _unprotectedWithoutPrivateKey];
}