namespace GraphSmtpRelay.Services.Worker;

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using GraphSmtpRelay.Configuration;

/// <summary>
/// Represents a set of methods for loading the server certificate and its private key from a PKCS#12.
/// </summary>
/// <remarks>
/// The caller owns each returned certificate and must dispose it. On Linux the private key uses an ephemeral key set, so it is held in memory and never written to a key store.
/// </remarks>
internal static class CertificateLoader
{
    /// <summary>
    /// The key storage flags used when importing a private key on the current platform.
    /// </summary>
    /// <remarks>
    /// SChannel on Windows performs the server-side TLS handshake in LSASS, which cannot access an ephemeral private key held
    /// in this process, and macOS does not support ephemeral keys, so the key is imported with the default storage outside Linux.
    /// </remarks>
    private static readonly X509KeyStorageFlags KeyStorageFlags = OperatingSystem.IsLinux()
        ? X509KeyStorageFlags.EphemeralKeySet
        : X509KeyStorageFlags.DefaultKeySet;

    /// <summary>
    /// Loads the certificate from the certificate source configured for an endpoint.
    /// </summary>
    /// <remarks>
    /// The certificate is loaded but not checked; use <see cref="CertificateValidator"/> to verify that it is usable. The caller owns the returned certificate.
    /// </remarks>
    /// <param name="options">The endpoint options that configure the certificate source.</param>
    /// <returns>The loaded certificate.</returns>
    /// <exception cref="ArgumentException">The endpoint does not have a certificate source.</exception>
    internal static X509Certificate2 Load(EndpointDefinitionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!string.IsNullOrWhiteSpace(options.CertificatePath))
        {
            return LoadFromFile(options.CertificatePath, ResolvePassword(options));
        }

        if (!string.IsNullOrWhiteSpace(options.Certificate))
        {
            return LoadFromBase64(options.Certificate);
        }

        throw new ArgumentException("The endpoint does not have a certificate source.", nameof(options));
    }

    /// <summary>
    /// Loads a certificate and its private key from a base64-encoded PKCS#12 without a password.
    /// </summary>
    /// <param name="certificate">The base64-encoded PKCS#12 that contains the certificate and its private key.</param>
    /// <returns>The loaded certificate.</returns>
    internal static X509Certificate2 LoadFromBase64(string certificate)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(certificate);

        var data = Convert.FromBase64String(certificate);
        try
        {
            return X509CertificateLoader.LoadPkcs12(data, password: null, keyStorageFlags: KeyStorageFlags);
        }
        finally
        {
            // This is of limited value since the base64 string remains in the configuration.
            CryptographicOperations.ZeroMemory(data);
        }
    }

    /// <summary>
    /// Loads a certificate and its private key from a PKCS#12 file.
    /// </summary>
    /// <param name="path">The path to the PKCS#12 file that contains the certificate and its private key.</param>
    /// <param name="password">The password that protects the PKCS#12 file, or <see langword="null"/> when it is not protected.</param>
    /// <returns>The loaded certificate.</returns>
    internal static X509Certificate2 LoadFromFile(string path, string? password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        return X509CertificateLoader.LoadPkcs12FromFile(path, password, keyStorageFlags: KeyStorageFlags);
    }

    /// <summary>
    /// Resolves the certificate password from the contents of <see cref="EndpointDefinitionOptions.CertificatePasswordPath"/> or from <see cref="EndpointDefinitionOptions.CertificatePassword"/>.
    /// </summary>
    /// <param name="options">The endpoint options that configure the certificate password.</param>
    /// <returns>The resolved password, or <see langword="null"/> when no password is configured.</returns>
    internal static string? ResolvePassword(EndpointDefinitionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return string.IsNullOrWhiteSpace(options.CertificatePasswordPath)
            ? options.CertificatePassword
            : File.ReadAllText(options.CertificatePasswordPath).TrimEnd('\r', '\n');
    }
}