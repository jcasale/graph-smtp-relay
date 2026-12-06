namespace GraphSmtpRelay.Services.Worker;

using System.Security.Cryptography.X509Certificates;

/// <summary>
/// Represents a set of methods for checking that a loaded server certificate is usable.
/// </summary>
/// <remarks>
/// The methods never dispose or modify the certificate, so the caller keeps ownership of it.
/// </remarks>
internal static class CertificateValidator
{
    /// <summary>
    /// Determines whether a certificate expires within a period of time.
    /// </summary>
    /// <param name="certificate">The certificate to check.</param>
    /// <param name="now">The current time.</param>
    /// <param name="period">The period of time from <paramref name="now"/>.</param>
    /// <returns><see langword="true"/> when the certificate expires within the period; otherwise, <see langword="false"/>.</returns>
    internal static bool ExpiresWithin(X509Certificate2 certificate, DateTimeOffset now, TimeSpan period)
    {
        ArgumentNullException.ThrowIfNull(certificate);

        return GetNotAfter(certificate) - now < period;
    }

    /// <summary>
    /// Gets the time a certificate expires.
    /// </summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns>The time the certificate expires, in UTC.</returns>
    internal static DateTimeOffset GetNotAfter(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);

        return new(certificate.NotAfter.ToUniversalTime());
    }

    /// <summary>
    /// Validates that a certificate contains a private key and is within its validity period.
    /// </summary>
    /// <param name="certificate">The certificate to check.</param>
    /// <param name="now">The current time.</param>
    /// <exception cref="InvalidOperationException">The certificate does not contain a private key, is not yet valid, or has expired.</exception>
    internal static void Validate(X509Certificate2 certificate, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(certificate);

        if (!certificate.HasPrivateKey)
        {
            throw new InvalidOperationException("The certificate does not contain a private key.");
        }

        var notBefore = new DateTimeOffset(certificate.NotBefore.ToUniversalTime());
        if (now < notBefore)
        {
            throw new InvalidOperationException($"The certificate is not valid until {notBefore:O}.");
        }

        var notAfter = GetNotAfter(certificate);
        if (now >= notAfter)
        {
            throw new InvalidOperationException($"The certificate expired on {notAfter:O}.");
        }
    }
}