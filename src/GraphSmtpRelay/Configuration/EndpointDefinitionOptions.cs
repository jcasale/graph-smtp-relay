namespace GraphSmtpRelay.Configuration;

using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Security.Authentication;

/// <summary>
/// Represents the settings for an SMTP server endpoint.
/// </summary>
public sealed class EndpointDefinitionOptions : IValidatableObject
{
    /// <summary>
    /// Gets a value containing the IPv4 or IPv6 address to listen on.
    /// </summary>
    /// <remarks>
    /// This value has no default and must be set for every endpoint.
    /// </remarks>
    [Required]
    public string Address { get; init; } = string.Empty;

    /// <summary>
    /// Gets a value containing the server certificate and its private key as a base64-encoded PKCS#12 without a password.
    /// </summary>
    /// <remarks>
    /// Intended for an Azure App Configuration Key Vault reference to a Key Vault certificate. Cannot be combined with <see cref="CertificatePath"/>,
    /// <see cref="CertificatePassword"/>, or <see cref="CertificatePasswordPath"/>.
    /// </remarks>
    public string? Certificate { get; init; }

    /// <summary>
    /// Gets a value containing the password that protects the certificate file.
    /// </summary>
    /// <remarks>
    /// This value applies only to <see cref="CertificatePath"/>, and cannot be combined with <see cref="CertificatePasswordPath"/> or <see cref="Certificate"/>.
    /// </remarks>
    public string? CertificatePassword { get; init; }

    /// <summary>
    /// Gets a value containing the path to a file that holds the password protecting the certificate file.
    /// </summary>
    /// <remarks>
    /// This value applies only to <see cref="CertificatePath"/>, and cannot be combined with <see cref="CertificatePassword"/> or <see cref="Certificate"/>.
    /// Trailing line breaks in the file are ignored.
    /// </remarks>
    public string? CertificatePasswordPath { get; init; }

    /// <summary>
    /// Gets a value containing the path to the PKCS#12 file that holds the server certificate and its private key.
    /// </summary>
    /// <remarks>
    /// When set, the endpoint offers STARTTLS, or uses implicit TLS when <see cref="IsSecure"/> is <see langword="true"/>.
    /// </remarks>
    public string? CertificatePath { get; init; }

    /// <summary>
    /// Gets a value indicating whether the endpoint uses implicit TLS instead of offering STARTTLS.
    /// </summary>
    public bool IsSecure { get; init; }

    /// <summary>
    /// Gets a value containing the TCP port to listen on.
    /// </summary>
    [Range(1, 65535)]
    public int Port { get; init; }

    /// <summary>
    /// Gets a value containing the maximum duration of a session, regardless of activity.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:01", "24.20:31:23.6470000", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan SessionTimeout { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Gets a value containing the TLS protocols the endpoint supports.
    /// </summary>
    /// <remarks>The default of <see cref="SslProtocols.None"/> lets the operating system choose the best protocol.</remarks>
    [EnumDataType(typeof(SslProtocols))]
    public SslProtocols SupportedSslProtocols { get; init; } = SslProtocols.None;

    /// <inheritdoc/>
    /// <remarks>
    /// Validates that <see cref="Address"/> is a valid IPv4 or IPv6 address, that any supplied <see cref="Certificate"/>, <see cref="CertificatePath"/>,
    /// or <see cref="CertificatePasswordPath"/> is not empty, that at most one of <see cref="CertificatePath"/> and <see cref="Certificate"/> is set,
    /// that at most one of <see cref="CertificatePassword"/> and <see cref="CertificatePasswordPath"/> is set, that neither password is combined with <see cref="Certificate"/>,
    /// that either password is set only with <see cref="CertificatePath"/>, and that a certificate is set when <see cref="IsSecure"/> is <see langword="true"/>.
    /// No certificate or file is loaded.
    /// </remarks>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // Required already reports a missing value.
        if (!string.IsNullOrWhiteSpace(Address) && !IPAddress.TryParse(Address, out _))
        {
            yield return new(
                $"The {nameof(Address)} field must be a valid IPv4 or IPv6 address.",
                [nameof(Address)]);
        }

        var hasCertificate = Certificate is not null;
        var hasCertificatePath = CertificatePath is not null;
        var hasCertificatePassword = CertificatePassword is not null;
        var hasCertificatePasswordPath = CertificatePasswordPath is not null;

        // Validate supplied values.
        if (hasCertificate && string.IsNullOrWhiteSpace(Certificate))
        {
            yield return new(
                $"The {nameof(Certificate)} field must not be empty.",
                [nameof(Certificate)]);
        }

        if (hasCertificatePath && string.IsNullOrWhiteSpace(CertificatePath))
        {
            yield return new(
                $"The {nameof(CertificatePath)} field must not be empty.",
                [nameof(CertificatePath)]);
        }

        if (hasCertificatePasswordPath && string.IsNullOrWhiteSpace(CertificatePasswordPath))
        {
            yield return new(
                $"The {nameof(CertificatePasswordPath)} field must not be empty.",
                [nameof(CertificatePasswordPath)]);
        }

        // Enforce mutual exclusion.
        if (hasCertificate && hasCertificatePath)
        {
            yield return new(
                $"Only one of the {nameof(Certificate)} and {nameof(CertificatePath)} fields may be set.",
                [nameof(Certificate), nameof(CertificatePath)]);
        }

        if (hasCertificatePassword && hasCertificatePasswordPath)
        {
            yield return new(
                $"Only one of the {nameof(CertificatePassword)} and {nameof(CertificatePasswordPath)} fields may be set.",
                [nameof(CertificatePassword), nameof(CertificatePasswordPath)]);
        }

        // Enforce password dependencies, reporting a conflict when the password accompanies the base64-encoded certificate, which must not have a password.
        if (hasCertificatePassword && !hasCertificatePath)
        {
            yield return hasCertificate
                ? new(
                    $"The {nameof(CertificatePassword)} field cannot be combined with the {nameof(Certificate)} field, which must not have a password.",
                    [nameof(CertificatePassword), nameof(Certificate)])
                : new(
                    $"The {nameof(CertificatePassword)} field requires the {nameof(CertificatePath)} field.",
                    [nameof(CertificatePassword), nameof(CertificatePath)]);
        }

        if (hasCertificatePasswordPath && !hasCertificatePath)
        {
            yield return hasCertificate
                ? new(
                    $"The {nameof(CertificatePasswordPath)} field cannot be combined with the {nameof(Certificate)} field, which must not have a password.",
                    [nameof(CertificatePasswordPath), nameof(Certificate)])
                : new(
                    $"The {nameof(CertificatePasswordPath)} field requires the {nameof(CertificatePath)} field.",
                    [nameof(CertificatePasswordPath), nameof(CertificatePath)]);
        }

        // Enforce implicit TLS requirements.
        if (IsSecure && !hasCertificate && !hasCertificatePath)
        {
            yield return new(
                $"The {nameof(Certificate)} or {nameof(CertificatePath)} field is required when {nameof(IsSecure)} is true.",
                [nameof(Certificate), nameof(CertificatePath), nameof(IsSecure)]);
        }
    }
}