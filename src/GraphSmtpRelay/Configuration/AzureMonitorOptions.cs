namespace GraphSmtpRelay.Configuration;

/// <summary>
/// Represents the settings for the optional Azure Monitor integration.
/// </summary>
public sealed class AzureMonitorOptions
{
    /// <summary>
    /// The name of the configuration section that holds these settings.
    /// </summary>
    public const string SectionName = "AzureMonitor";

    /// <summary>
    /// Gets a value containing the Application Insights connection string.
    /// </summary>
    public string? ConnectionString { get; init; }

    /// <summary>
    /// Gets a value indicating whether the Azure Monitor integration is added.
    /// </summary>
    public bool Enabled { get; init; }
}