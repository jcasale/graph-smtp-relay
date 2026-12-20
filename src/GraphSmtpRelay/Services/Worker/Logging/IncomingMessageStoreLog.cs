namespace GraphSmtpRelay.Services.Worker.Logging;

/// <summary>
/// Represents the source-generated log messages of the <see cref="IncomingMessageStore"/> class.
/// </summary>
internal static partial class IncomingMessageStoreLog
{
    /// <summary>
    /// Logs that Microsoft Graph failed a message with a response that has no readable error body.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="exception">The exception raised for the failure response.</param>
    /// <param name="messageId">The identifier of the message.</param>
    /// <param name="sender">The address of the sender.</param>
    /// <param name="statusCode">The HTTP status code of the failure response.</param>
    [LoggerMessage(EventId = EventIds.GraphFailedWithoutErrorBody, Level = LogLevels.GraphFailedWithoutErrorBody, Message = "Microsoft Graph failed message {MessageId} from {Sender} with status {StatusCode} and no error body.")]
    internal static partial void LogGraphFailedWithoutErrorBody(ILogger logger, Exception exception, string? messageId, string sender, int statusCode);

    /// <summary>
    /// Logs that Microsoft Graph rejected a message.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="exception">The error returned by Microsoft Graph.</param>
    /// <param name="messageId">The identifier of the message.</param>
    /// <param name="sender">The address of the sender.</param>
    /// <param name="statusCode">The HTTP status code returned by Microsoft Graph.</param>
    /// <param name="errorCode">The error code returned by Microsoft Graph.</param>
    [LoggerMessage(EventId = EventIds.GraphRejected, Level = LogLevels.GraphRejected, Message = "Microsoft Graph rejected message {MessageId} from {Sender} with status {StatusCode} and error {ErrorCode}.")]
    internal static partial void LogGraphRejected(ILogger logger, Exception exception, string? messageId, string sender, int statusCode, string? errorCode);

    /// <summary>
    /// Logs that a message was rejected because it is not a valid MIME message.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="exception">The exception raised while parsing the message.</param>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="sender">The address of the sender.</param>
    [LoggerMessage(EventId = EventIds.InvalidMimeMessage, Level = LogLevels.InvalidMimeMessage, Message = "Session {SessionId} sent a message from {Sender} that is not a valid MIME message.")]
    internal static partial void LogInvalidMimeMessage(ILogger logger, Exception exception, Guid sessionId, string sender);

    /// <summary>
    /// Logs that preparing a message for relay failed with an unexpected exception.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="exception">The unexpected exception raised while preparing the message.</param>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="sender">The address of the sender.</param>
    [LoggerMessage(EventId = EventIds.MessagePreparationFailedUnexpectedly, Level = LogLevels.MessagePreparationFailedUnexpectedly, Message = "Session {SessionId} sent a message from {Sender} that failed unexpectedly during preparation.")]
    internal static partial void LogMessagePreparationFailedUnexpectedly(ILogger logger, Exception exception, Guid sessionId, string sender);

    /// <summary>
    /// Logs that Microsoft Graph accepted a message.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="messageId">The identifier of the message.</param>
    /// <param name="sender">The address of the sender.</param>
    [LoggerMessage(EventId = EventIds.MessageRelayed, Level = LogLevels.MessageRelayed, Message = "Microsoft Graph accepted message {MessageId} from {Sender}.")]
    internal static partial void LogMessageRelayed(ILogger logger, string? messageId, string sender);

    /// <summary>
    /// Logs that a message was rejected because its envelope sender is the null reverse-path.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="sessionId">The session identifier.</param>
    [LoggerMessage(EventId = EventIds.NullReversePath, Level = LogLevels.NullReversePath, Message = "Session {SessionId} sent a message with a null reverse-path.")]
    internal static partial void LogNullReversePath(ILogger logger, Guid sessionId);

    /// <summary>
    /// Logs that relaying a message through Microsoft Graph failed.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="exception">The exception raised while relaying the message.</param>
    /// <param name="messageId">The identifier of the message.</param>
    /// <param name="sender">The address of the sender.</param>
    [LoggerMessage(EventId = EventIds.RelayFailed, Level = LogLevels.RelayFailed, Message = "Relaying message {MessageId} from {Sender} through Microsoft Graph failed.")]
    internal static partial void LogRelayFailed(ILogger logger, Exception exception, string? messageId, string sender);

    /// <summary>
    /// Logs that relaying a message through Microsoft Graph failed with an unexpected exception.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="exception">The unexpected exception raised while relaying the message.</param>
    /// <param name="messageId">The identifier of the message.</param>
    /// <param name="sender">The address of the sender.</param>
    [LoggerMessage(EventId = EventIds.RelayFailedUnexpectedly, Level = LogLevels.RelayFailedUnexpectedly, Message = "Relaying message {MessageId} from {Sender} through Microsoft Graph failed unexpectedly.")]
    internal static partial void LogRelayFailedUnexpectedly(ILogger logger, Exception exception, string? messageId, string sender);

    /// <summary>
    /// Represents the event identifiers of the <see cref="IncomingMessageStoreLog"/> class, sorted by value.
    /// </summary>
    internal static class EventIds
    {
        /// <summary>
        /// The event identifier for <see cref="LogNullReversePath"/>.
        /// </summary>
        internal const int NullReversePath = 1100;

        /// <summary>
        /// The event identifier for <see cref="LogInvalidMimeMessage"/>.
        /// </summary>
        internal const int InvalidMimeMessage = 1101;

        /// <summary>
        /// The event identifier for <see cref="LogMessageRelayed"/>.
        /// </summary>
        internal const int MessageRelayed = 1102;

        /// <summary>
        /// The event identifier for <see cref="LogGraphRejected"/>.
        /// </summary>
        internal const int GraphRejected = 1103;

        /// <summary>
        /// The event identifier for <see cref="LogGraphFailedWithoutErrorBody"/>.
        /// </summary>
        internal const int GraphFailedWithoutErrorBody = 1104;

        /// <summary>
        /// The event identifier for <see cref="LogRelayFailed"/>.
        /// </summary>
        internal const int RelayFailed = 1105;

        /// <summary>
        /// The event identifier for <see cref="LogRelayFailedUnexpectedly"/>.
        /// </summary>
        internal const int RelayFailedUnexpectedly = 1106;

        /// <summary>
        /// The event identifier for <see cref="LogMessagePreparationFailedUnexpectedly"/>.
        /// </summary>
        internal const int MessagePreparationFailedUnexpectedly = 1107;
    }

    /// <summary>
    /// Represents the log levels of the <see cref="IncomingMessageStoreLog"/> class, sorted by event identifier.
    /// </summary>
    internal static class LogLevels
    {
        /// <summary>
        /// The log level for <see cref="LogNullReversePath"/>.
        /// </summary>
        internal const LogLevel NullReversePath = LogLevel.Warning;

        /// <summary>
        /// The log level for <see cref="LogInvalidMimeMessage"/>.
        /// </summary>
        internal const LogLevel InvalidMimeMessage = LogLevel.Warning;

        /// <summary>
        /// The log level for <see cref="LogMessageRelayed"/>.
        /// </summary>
        internal const LogLevel MessageRelayed = LogLevel.Information;

        /// <summary>
        /// The log level for <see cref="LogGraphRejected"/>.
        /// </summary>
        internal const LogLevel GraphRejected = LogLevel.Warning;

        /// <summary>
        /// The log level for <see cref="LogGraphFailedWithoutErrorBody"/>.
        /// </summary>
        internal const LogLevel GraphFailedWithoutErrorBody = LogLevel.Warning;

        /// <summary>
        /// The log level for <see cref="LogRelayFailed"/>.
        /// </summary>
        internal const LogLevel RelayFailed = LogLevel.Warning;

        /// <summary>
        /// The log level for <see cref="LogRelayFailedUnexpectedly"/>.
        /// </summary>
        internal const LogLevel RelayFailedUnexpectedly = LogLevel.Error;

        /// <summary>
        /// The log level for <see cref="LogMessagePreparationFailedUnexpectedly"/>.
        /// </summary>
        internal const LogLevel MessagePreparationFailedUnexpectedly = LogLevel.Error;
    }
}