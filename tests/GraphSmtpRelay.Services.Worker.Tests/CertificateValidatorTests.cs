namespace GraphSmtpRelay.Services.Worker.Tests;

using Common.TestData;

/// <summary>
/// Represents tests for checking a loaded server certificate with <see cref="CertificateValidator"/>.
/// </summary>
/// <remarks>
/// Every certificate is loaded through <see cref="CertificateLoader"/>, so it is imported exactly as the service imports it, and every time is derived from the validity period of the test certificate.
/// </remarks>
[TestClass]
public sealed class CertificateValidatorTests
{
    private const int DaysBeforeExpiry = 1;
    private const int PeriodBeforeExpiryHours = 12;
    private const int PeriodBeyondExpiryHours = 48;
    private const int SecondsOutsideValidity = 1;

    /// <summary>
    /// Verifies that the expiry check reports whether the certificate expires within the period, one day before it expires.
    /// </summary>
    /// <param name="periodHours">The period to check, in hours.</param>
    /// <param name="expected">Whether the certificate is expected to expire within the period.</param>
    [TestMethod]
    [DataRow(PeriodBeyondExpiryHours, true)]
    [DataRow(PeriodBeforeExpiryHours, false)]
    public void GivenCertificateAndPeriod_WhenExpiryChecked_ThenExpiryIsReported(int periodHours, bool expected)
    {
        // Arrange
        var testCertificate = TestCertificate.Default;
        var now = testCertificate.NotAfter.AddDays(-DaysBeforeExpiry);
        var period = TimeSpan.FromHours(periodHours);
        using var certificate = CertificateLoader.LoadFromBase64(Convert.ToBase64String(testCertificate.GetUnprotected()));

        // Act
        var expiresWithin = CertificateValidator.ExpiresWithin(certificate, now, period);

        // Assert
        Assert.AreEqual(expected, expiresWithin);
    }

    /// <summary>
    /// Verifies that a certificate without a private key fails validation.
    /// </summary>
    [TestMethod]
    public void GivenCertificateWithoutPrivateKey_WhenValidated_ThenValidationFails()
    {
        // Arrange
        var testCertificate = TestCertificate.Default;
        var now = testCertificate.WithinValidity;
        using var certificate = CertificateLoader.LoadFromBase64(Convert.ToBase64String(testCertificate.GetUnprotectedWithoutPrivateKey()));

        // Act and Assert
        Assert.ThrowsExactly<InvalidOperationException>(() => CertificateValidator.Validate(certificate, now));
    }

    /// <summary>
    /// Verifies that a certificate whose validity period has not started fails validation.
    /// </summary>
    [TestMethod]
    public void GivenNotYetValidCertificate_WhenValidated_ThenValidationFails()
    {
        // Arrange
        var testCertificate = TestCertificate.Default;
        var now = testCertificate.NotBefore.AddSeconds(-SecondsOutsideValidity);
        using var certificate = CertificateLoader.LoadFromBase64(Convert.ToBase64String(testCertificate.GetUnprotected()));

        // Act and Assert
        Assert.ThrowsExactly<InvalidOperationException>(() => CertificateValidator.Validate(certificate, now));
    }

    /// <summary>
    /// Verifies that a certificate fails validation at the exact time it expires.
    /// </summary>
    [TestMethod]
    public void GivenTimeAtNotAfter_WhenValidated_ThenValidationFails()
    {
        // Arrange
        var testCertificate = TestCertificate.Default;
        var now = testCertificate.NotAfter;
        using var certificate = CertificateLoader.LoadFromBase64(Convert.ToBase64String(testCertificate.GetUnprotected()));

        // Act and Assert
        Assert.ThrowsExactly<InvalidOperationException>(() => CertificateValidator.Validate(certificate, now));
    }

    /// <summary>
    /// Verifies that a certificate passes validation at the exact time it becomes valid.
    /// </summary>
    [TestMethod]
    public void GivenTimeAtNotBefore_WhenValidated_ThenCertificateRemainsUsable()
    {
        // Arrange
        var testCertificate = TestCertificate.Default;
        var now = testCertificate.NotBefore;
        using var certificate = CertificateLoader.LoadFromBase64(Convert.ToBase64String(testCertificate.GetUnprotected()));

        // Act
        CertificateValidator.Validate(certificate, now);

        // Assert
        Assert.AreNotEqual(nint.Zero, certificate.Handle);
        Assert.IsTrue(certificate.HasPrivateKey);
    }

    /// <summary>
    /// Verifies that a certificate with a private key and within its validity period passes validation without being disposed.
    /// </summary>
    [TestMethod]
    public void GivenUsableCertificate_WhenValidated_ThenCertificateRemainsUsable()
    {
        // Arrange
        var testCertificate = TestCertificate.Default;
        var now = testCertificate.WithinValidity;
        using var certificate = CertificateLoader.LoadFromBase64(Convert.ToBase64String(testCertificate.GetUnprotected()));

        // Act
        CertificateValidator.Validate(certificate, now);

        // Assert
        Assert.AreNotEqual(nint.Zero, certificate.Handle);
        Assert.IsTrue(certificate.HasPrivateKey);
    }
}