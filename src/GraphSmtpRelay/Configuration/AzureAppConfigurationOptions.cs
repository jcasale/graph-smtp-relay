namespace GraphSmtpRelay.Configuration;

/// <summary>
/// Represents the settings for the optional Azure App Configuration provider.
/// </summary>
public sealed class AzureAppConfigurationOptions
{
    /// <summary>
    /// The name of the configuration section that holds these settings.
    /// </summary>
    public const string SectionName = "AzureAppConfiguration";

    /// <summary>
    /// Gets a value indicating whether the Azure App Configuration provider is added.
    /// </summary>
    public bool Enabled { get; init; }

    /// <summary>
    /// Gets a value containing the endpoint of the Azure App Configuration store.
    /// </summary>
    public Uri? Endpoint { get; init; }
}