namespace GraphSmtpRelay.Configuration;

using System.Collections.ObjectModel;

/// <summary>
/// Represents the settings for the Microsoft Graph client.
/// </summary>
public sealed class GraphOptions
{
    /// <summary>
    /// The scope used when no scopes are configured.
    /// </summary>
    public const string DefaultScope = "https://graph.microsoft.com/.default";

    /// <summary>
    /// The name of the configuration section that holds these settings.
    /// </summary>
    public const string SectionName = "Graph";

    /// <summary>
    /// Gets a value containing the scopes requested when acquiring tokens for Microsoft Graph.
    /// </summary>
    public ICollection<string> Scopes { get; } = new Collection<string>();
}