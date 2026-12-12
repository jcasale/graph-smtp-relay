namespace GraphSmtpRelay.Services.Worker.Logging;

using System.Reflection;

/// <summary>
/// Represents the source-generated log messages of the <see cref="GraphSmtpRelayService"/> class.
/// </summary>
internal static partial class GraphSmtpRelayServiceLog
{
    private static readonly string InformationalVersion =
        typeof(GraphSmtpRelayServiceLog).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? throw new InvalidOperationException("Failed to identify the applications version.");

    /// <summary>
    /// Logs that the SMTP server has failed.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="exception">The exception that caused the failure.</param>
    [LoggerMessage(EventId = EventIds.Failed, Level = LogLevels.Failed, Message = "The SMTP server has failed.")]
    internal static partial void LogFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Logs that the Graph SMTP relay is starting, including the informational version of the application.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    internal static void LogStarting(ILogger logger) => LogStarting(logger, InformationalVersion);

    /// <summary>
    /// Logs that the Graph SMTP relay is starting.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="version">The informational version of the application.</param>
    [LoggerMessage(EventId = EventIds.Starting, Level = LogLevels.Starting, Message = "Starting Graph SMTP relay {Version}.")]
    private static partial void LogStarting(ILogger logger, string version);

    /// <summary>
    /// Represents the event identifiers of the <see cref="GraphSmtpRelayServiceLog"/> class, sorted by value.
    /// </summary>
    internal static class EventIds
    {
        /// <summary>
        /// The event identifier for <see cref="LogStarting(ILogger, string)"/>.
        /// </summary>
        internal const int Starting = 1000;

        /// <summary>
        /// The event identifier for <see cref="LogFailed"/>.
        /// </summary>
        internal const int Failed = 1001;
    }

    /// <summary>
    /// Represents the log levels of the <see cref="GraphSmtpRelayServiceLog"/> class, sorted by event identifier.
    /// </summary>
    internal static class LogLevels
    {
        /// <summary>
        /// The log level for <see cref="LogStarting(ILogger, string)"/>.
        /// </summary>
        internal const LogLevel Starting = LogLevel.Information;

        /// <summary>
        /// The log level for <see cref="LogFailed"/>.
        /// </summary>
        internal const LogLevel Failed = LogLevel.Error;
    }
}