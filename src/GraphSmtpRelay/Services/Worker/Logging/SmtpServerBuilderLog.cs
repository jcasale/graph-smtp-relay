namespace GraphSmtpRelay.Services.Worker.Logging;

using System.Net;

/// <summary>
/// Represents the source-generated log messages of the <see cref="SmtpServerBuilder"/> class.
/// </summary>
internal static partial class SmtpServerBuilderLog
{
    /// <summary>
    /// Logs that the certificate of an endpoint expires soon.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="address">The address of the endpoint.</param>
    /// <param name="port">The port of the endpoint.</param>
    /// <param name="notAfter">The time the certificate expires.</param>
    [LoggerMessage(EventId = EventIds.CertificateExpiringSoon, Level = LogLevels.CertificateExpiringSoon, Message = "The certificate for the endpoint {Address}:{Port} expires on {NotAfter}.")]
    internal static partial void LogCertificateExpiringSoon(ILogger logger, string address, int port, DateTimeOffset notAfter);

    /// <summary>
    /// Logs that the certificate of an endpoint could not be loaded.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="exception">The exception that caused the failure.</param>
    /// <param name="address">The address of the endpoint.</param>
    /// <param name="port">The port of the endpoint.</param>
    [LoggerMessage(EventId = EventIds.CertificateLoadFailed, Level = LogLevels.CertificateLoadFailed, Message = "The certificate for the endpoint {Address}:{Port} could not be loaded.")]
    internal static partial void LogCertificateLoadFailed(ILogger logger, Exception exception, string address, int port);

    /// <summary>
    /// Logs that the certificate of an endpoint loaded but is not usable.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="exception">The exception that describes why the certificate is not usable.</param>
    /// <param name="address">The address of the endpoint.</param>
    /// <param name="port">The port of the endpoint.</param>
    /// <param name="subject">The subject of the certificate.</param>
    /// <param name="thumbprint">The thumbprint of the certificate.</param>
    [LoggerMessage(EventId = EventIds.CertificateValidationFailed, Level = LogLevels.CertificateValidationFailed, Message = "The certificate {Subject} ({Thumbprint}) for the endpoint {Address}:{Port} is not usable.")]
    internal static partial void LogCertificateValidationFailed(ILogger logger, Exception exception, string address, int port, string subject, string thumbprint);

    /// <summary>
    /// Logs that a session was cancelled.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="localEndPoint">The local endpoint that accepted the session.</param>
    /// <param name="remoteEndPoint">The remote endpoint of the client.</param>
    [LoggerMessage(EventId = EventIds.SessionCancelled, Level = LogLevels.SessionCancelled, Message = "Session {SessionId} on {LocalEndPoint} from {RemoteEndPoint} was cancelled.")]
    internal static partial void LogSessionCancelled(ILogger logger, Guid sessionId, EndPoint localEndPoint, EndPoint? remoteEndPoint);

    /// <summary>
    /// Logs that a session completed.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="localEndPoint">The local endpoint that accepted the session.</param>
    /// <param name="remoteEndPoint">The remote endpoint of the client.</param>
    [LoggerMessage(EventId = EventIds.SessionCompleted, Level = LogLevels.SessionCompleted, Message = "Session {SessionId} on {LocalEndPoint} from {RemoteEndPoint} completed.")]
    internal static partial void LogSessionCompleted(ILogger logger, Guid sessionId, EndPoint localEndPoint, EndPoint? remoteEndPoint);

    /// <summary>
    /// Logs that a session was created.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="localEndPoint">The local endpoint that accepted the session.</param>
    /// <param name="remoteEndPoint">The remote endpoint of the client.</param>
    [LoggerMessage(EventId = EventIds.SessionCreated, Level = LogLevels.SessionCreated, Message = "Session {SessionId} on {LocalEndPoint} from {RemoteEndPoint} was created.")]
    internal static partial void LogSessionCreated(ILogger logger, Guid sessionId, EndPoint localEndPoint, EndPoint? remoteEndPoint);

    /// <summary>
    /// Logs that a session faulted.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="exception">The exception that faulted the session.</param>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="localEndPoint">The local endpoint that accepted the session.</param>
    /// <param name="remoteEndPoint">The remote endpoint of the client.</param>
    [LoggerMessage(EventId = EventIds.SessionFaulted, Level = LogLevels.SessionFaulted, Message = "Session {SessionId} on {LocalEndPoint} from {RemoteEndPoint} faulted.")]
    internal static partial void LogSessionFaulted(ILogger logger, Exception exception, Guid sessionId, EndPoint localEndPoint, EndPoint? remoteEndPoint);

    /// <summary>
    /// Represents the event identifiers of the <see cref="SmtpServerBuilderLog"/> class, sorted by value.
    /// </summary>
    internal static class EventIds
    {
        /// <summary>
        /// The event identifier for <see cref="LogCertificateLoadFailed"/>.
        /// </summary>
        internal const int CertificateLoadFailed = 1200;

        /// <summary>
        /// The event identifier for <see cref="LogCertificateValidationFailed"/>.
        /// </summary>
        internal const int CertificateValidationFailed = 1201;

        /// <summary>
        /// The event identifier for <see cref="LogCertificateExpiringSoon"/>.
        /// </summary>
        internal const int CertificateExpiringSoon = 1202;

        /// <summary>
        /// The event identifier for <see cref="LogSessionCreated"/>.
        /// </summary>
        internal const int SessionCreated = 1203;

        /// <summary>
        /// The event identifier for <see cref="LogSessionCompleted"/>.
        /// </summary>
        internal const int SessionCompleted = 1204;

        /// <summary>
        /// The event identifier for <see cref="LogSessionCancelled"/>.
        /// </summary>
        internal const int SessionCancelled = 1205;

        /// <summary>
        /// The event identifier for <see cref="LogSessionFaulted"/>.
        /// </summary>
        internal const int SessionFaulted = 1206;
    }

    /// <summary>
    /// Represents the log levels of the <see cref="SmtpServerBuilderLog"/> class, sorted by event identifier.
    /// </summary>
    internal static class LogLevels
    {
        /// <summary>
        /// The log level for <see cref="LogCertificateLoadFailed"/>.
        /// </summary>
        internal const LogLevel CertificateLoadFailed = LogLevel.Error;

        /// <summary>
        /// The log level for <see cref="LogCertificateValidationFailed"/>.
        /// </summary>
        internal const LogLevel CertificateValidationFailed = LogLevel.Error;

        /// <summary>
        /// The log level for <see cref="LogCertificateExpiringSoon"/>.
        /// </summary>
        internal const LogLevel CertificateExpiringSoon = LogLevel.Warning;

        /// <summary>
        /// The log level for <see cref="LogSessionCreated"/>.
        /// </summary>
        internal const LogLevel SessionCreated = LogLevel.Debug;

        /// <summary>
        /// The log level for <see cref="LogSessionCompleted"/>.
        /// </summary>
        internal const LogLevel SessionCompleted = LogLevel.Debug;

        /// <summary>
        /// The log level for <see cref="LogSessionCancelled"/>.
        /// </summary>
        internal const LogLevel SessionCancelled = LogLevel.Debug;

        /// <summary>
        /// The log level for <see cref="LogSessionFaulted"/>.
        /// </summary>
        internal const LogLevel SessionFaulted = LogLevel.Warning;
    }
}