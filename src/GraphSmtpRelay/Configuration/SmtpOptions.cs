namespace GraphSmtpRelay.Configuration;

using System.ComponentModel.DataAnnotations;

using Microsoft.Extensions.Options;

/// <summary>
/// Represents options for configuring the SMTP server.
/// </summary>
public sealed class SmtpOptions
{
    /// <summary>
    /// The name of the configuration section that holds these settings.
    /// </summary>
    public const string SectionName = "Smtp";

    /// <summary>
    /// Gets a value containing the time to wait for a client to send a command before the session is closed.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:01", "24.20:31:23.6470000", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan CommandWaitTimeout { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets a value containing the endpoints the server listens on.
    /// </summary>
    [Required]
    [MinLength(1)]
    [ValidateEnumeratedItems]
    public IReadOnlyList<EndpointDefinitionOptions> Endpoints { get; init; } = [];

    /// <summary>
    /// Gets a value containing the maximum number of times a client may retry a failed command.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int MaxRetryCount { get; init; } = 5;

    /// <summary>
    /// Gets a value containing the size of the network buffer in bytes.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int NetworkBufferSize { get; init; } = 128;

    /// <summary>
    /// Gets a value containing the name the server announces to clients.
    /// </summary>
    [Required]
    public string ServerName { get; init; } = string.Empty;
}