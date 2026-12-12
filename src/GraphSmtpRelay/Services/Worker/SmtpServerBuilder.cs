namespace GraphSmtpRelay.Services.Worker;

using System.Net;
using System.Security.Cryptography.X509Certificates;

using GraphSmtpRelay.Configuration;
using GraphSmtpRelay.Services.Worker.Extensions;

using Microsoft.Extensions.Options;

using static GraphSmtpRelay.Services.Worker.Logging.SmtpServerBuilderLog;

/// <summary>
/// Represents a builder that assembles the SMTP server from the configured options, owns the server certificates it loads, and logs the session events until it is disposed.
/// </summary>
public sealed class SmtpServerBuilder : IDisposable
{
    // A certificate that expires within this period is still served, but a warning is logged.
    private static readonly TimeSpan ExpiryWarningThreshold = TimeSpan.FromDays(30);

    private readonly ILogger _logger;
    private readonly ILogger _sessionCancelledLogger;
    private readonly ILogger _sessionCompletedLogger;
    private readonly ILogger _sessionCreatedLogger;
    private readonly ILogger _sessionFaultedLogger;
    private readonly IServiceProvider _serviceProvider;
    private readonly IOptions<SmtpOptions> _smtpOptions;
    private readonly TimeProvider _timeProvider;
    private readonly List<X509Certificate2> _certificates = [];

    private bool _built;
    private bool _disposed;
    private SmtpServer.SmtpServer? _smtpServer;

    /// <summary>
    /// Initializes a new instance of the <see cref="SmtpServerBuilder"/> class.
    /// </summary>
    /// <param name="loggerFactory">The logger factory used to create the builder logger and the session event loggers.</param>
    /// <param name="serviceProvider">The service provider the SMTP server uses to resolve its services, such as the message store.</param>
    /// <param name="timeProvider">The time provider used to check the validity period of each certificate.</param>
    /// <param name="smtpOptions">The SMTP options to build the server from.</param>
    public SmtpServerBuilder(ILoggerFactory loggerFactory, IServiceProvider serviceProvider, TimeProvider timeProvider, IOptions<SmtpOptions> smtpOptions)
    {
        ArgumentNullException.ThrowIfNull(loggerFactory);
        ArgumentNullException.ThrowIfNull(serviceProvider);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(smtpOptions);

        _logger = loggerFactory.CreateLogger<SmtpServerBuilder>();
        _sessionCancelledLogger = loggerFactory.CreateLogger($"{nameof(SmtpServer.SmtpServer)}.{nameof(SmtpServer.SmtpServer.SessionCancelled)}");
        _sessionCompletedLogger = loggerFactory.CreateLogger($"{nameof(SmtpServer.SmtpServer)}.{nameof(SmtpServer.SmtpServer.SessionCompleted)}");
        _sessionCreatedLogger = loggerFactory.CreateLogger($"{nameof(SmtpServer.SmtpServer)}.{nameof(SmtpServer.SmtpServer.SessionCreated)}");
        _sessionFaultedLogger = loggerFactory.CreateLogger($"{nameof(SmtpServer.SmtpServer)}.{nameof(SmtpServer.SmtpServer.SessionFaulted)}");
        _serviceProvider = serviceProvider;
        _smtpOptions = smtpOptions;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Builds the SMTP server, loading the certificate of each endpoint and subscribing the session event handlers.
    /// </summary>
    /// <returns>The SMTP server.</returns>
    /// <exception cref="ObjectDisposedException">The builder has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Build has already been called, or a certificate does not contain a private key or is outside its validity period.</exception>
    public SmtpServer.SmtpServer Build()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_built)
        {
            throw new InvalidOperationException("The SMTP server has already been built.");
        }

        _built = true;

        try
        {
            return BuildCore();
        }
        catch
        {
            // A failed build cannot be retried, so release the certificates it loaded now instead of at disposal.
            DisposeCertificates();

            throw;
        }
    }

    /// <summary>
    /// Unsubscribes the session event handlers from the SMTP server and disposes every certificate the builder loaded.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        // Detach from the server first, so sessions that outlive the host's shutdown timeout do not log through the builder after it is disposed.
        UnsubscribeSessionEvents();

        // If the host's shutdown timeout expires while sessions are still running, the certificates can be disposed while those sessions may still depend on them.
        DisposeCertificates();

        _disposed = true;
    }

    /// <summary>
    /// Gets the remote endpoint of the client connected to a session.
    /// </summary>
    /// <param name="args">The session event data.</param>
    /// <returns>The remote endpoint, or <see langword="null"/> when it is not known.</returns>
    private static EndPoint? GetRemoteEndPoint(SmtpServer.SessionEventArgs args) =>
        args.Context.Properties.TryGetValue(SmtpServer.Net.EndpointListener.RemoteEndPointKey, out var remoteEndPoint)
            ? remoteEndPoint as EndPoint
            : null;

    /// <summary>
    /// Builds the SMTP server, loading the certificate of each endpoint and subscribing the session event handlers.
    /// </summary>
    /// <returns>The SMTP server.</returns>
    private SmtpServer.SmtpServer BuildCore()
    {
        var now = _timeProvider.GetUtcNow();
        var smtpOptions = _smtpOptions.Value;
        var endpoints = new List<SmtpServer.IEndpointDefinition>(smtpOptions.Endpoints.Count);
        foreach (var endpoint in smtpOptions.Endpoints)
        {
            // An endpoint without a certificate source serves plain text only and does not offer STARTTLS.
            var definition = endpoint.HasCertificate
                ? endpoint.ToEndpointDefinition(GetCertificate(endpoint, now))
                : endpoint.ToEndpointDefinition();

            endpoints.Add(definition);
        }

        var smtpServerOptions = smtpOptions.ToSmtpServerOptions(endpoints);
        var smtpServer = new SmtpServer.SmtpServer(smtpServerOptions, _serviceProvider);

        smtpServer.SessionCancelled += OnSessionCancelled;
        smtpServer.SessionCompleted += OnSessionCompleted;
        smtpServer.SessionCreated += OnSessionCreated;
        smtpServer.SessionFaulted += OnSessionFaulted;

        _smtpServer = smtpServer;

        return smtpServer;
    }

    /// <summary>
    /// Disposes every certificate the builder owns and removes each one from the collection.
    /// </summary>
    private void DisposeCertificates()
    {
        // Remove each certificate as soon as it is disposed, so no certificate is disposed twice.
        for (var i = _certificates.Count - 1; i >= 0; i--)
        {
            _certificates[i].Dispose();
            _certificates.RemoveAt(i);
        }
    }

    /// <summary>
    /// Gets the certificate of an endpoint.
    /// </summary>
    /// <param name="endpoint">The endpoint options that configure the certificate source.</param>
    /// <param name="now">The current time, used to check the validity period of the certificate.</param>
    /// <returns>The certificate.</returns>
    private X509Certificate2 GetCertificate(EndpointDefinitionOptions endpoint, DateTimeOffset now)
    {
        X509Certificate2 certificate;
        try
        {
            certificate = CertificateLoader.Load(endpoint);
        }
        catch (Exception e)
        {
            // The file, password, or encoding could not be read, which can surface as several exception types.
            LogCertificateLoadFailed(_logger, e, endpoint.Address, endpoint.Port);

            throw;
        }

        // Take ownership before validation, so the builder disposes the certificate if validation or a later endpoint fails.
        _certificates.Add(certificate);

        try
        {
            CertificateValidator.Validate(certificate, now);
        }
        catch (InvalidOperationException e)
        {
            // The certificate loaded but is not usable, so identify it in the log.
            LogCertificateValidationFailed(_logger, e, endpoint.Address, endpoint.Port, certificate.Subject, certificate.Thumbprint);

            throw;
        }

        // A certificate that expires soon is still served, but a warning is logged.
        if (CertificateValidator.ExpiresWithin(certificate, now, ExpiryWarningThreshold))
        {
            LogCertificateExpiringSoon(_logger, endpoint.Address, endpoint.Port, CertificateValidator.GetNotAfter(certificate));
        }

        return certificate;
    }

    /// <summary>
    /// Handles the <see cref="SmtpServer.SmtpServer.SessionCancelled"/> event.
    /// </summary>
    /// <param name="sender">The SMTP server that raised the event.</param>
    /// <param name="args">The session event data.</param>
    private void OnSessionCancelled(object? sender, SmtpServer.SessionEventArgs args)
    {
        if (_sessionCancelledLogger.IsEnabled(LogLevels.SessionCancelled))
        {
            var remoteEndPoint = GetRemoteEndPoint(args);

            LogSessionCancelled(_sessionCancelledLogger, args.Context.SessionId, args.Context.EndpointDefinition.Endpoint, remoteEndPoint);
        }
    }

    /// <summary>
    /// Handles the <see cref="SmtpServer.SmtpServer.SessionCompleted"/> event.
    /// </summary>
    /// <param name="sender">The SMTP server that raised the event.</param>
    /// <param name="args">The session event data.</param>
    private void OnSessionCompleted(object? sender, SmtpServer.SessionEventArgs args)
    {
        if (_sessionCompletedLogger.IsEnabled(LogLevels.SessionCompleted))
        {
            var remoteEndPoint = GetRemoteEndPoint(args);

            LogSessionCompleted(_sessionCompletedLogger, args.Context.SessionId, args.Context.EndpointDefinition.Endpoint, remoteEndPoint);
        }
    }

    /// <summary>
    /// Handles the <see cref="SmtpServer.SmtpServer.SessionCreated"/> event.
    /// </summary>
    /// <param name="sender">The SMTP server that raised the event.</param>
    /// <param name="args">The session event data.</param>
    private void OnSessionCreated(object? sender, SmtpServer.SessionEventArgs args)
    {
        if (_sessionCreatedLogger.IsEnabled(LogLevels.SessionCreated))
        {
            var remoteEndPoint = GetRemoteEndPoint(args);

            LogSessionCreated(_sessionCreatedLogger, args.Context.SessionId, args.Context.EndpointDefinition.Endpoint, remoteEndPoint);
        }
    }

    /// <summary>
    /// Handles the <see cref="SmtpServer.SmtpServer.SessionFaulted"/> event.
    /// </summary>
    /// <param name="sender">The SMTP server that raised the event.</param>
    /// <param name="args">The session fault event data.</param>
    private void OnSessionFaulted(object? sender, SmtpServer.SessionFaultedEventArgs args) =>
        LogSessionFaulted(_sessionFaultedLogger, args.Exception, args.Context.SessionId, args.Context.EndpointDefinition.Endpoint, GetRemoteEndPoint(args));

    /// <summary>
    /// Unsubscribes the session event handlers from the SMTP server and releases the reference to it.
    /// </summary>
    private void UnsubscribeSessionEvents()
    {
        if (_smtpServer is null)
        {
            return;
        }

        _smtpServer.SessionCancelled -= OnSessionCancelled;
        _smtpServer.SessionCompleted -= OnSessionCompleted;
        _smtpServer.SessionCreated -= OnSessionCreated;
        _smtpServer.SessionFaulted -= OnSessionFaulted;

        _smtpServer = null;
    }
}