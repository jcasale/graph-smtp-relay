namespace GraphSmtpRelay.Services.Worker;

using static GraphSmtpRelay.Services.Worker.Logging.GraphSmtpRelayServiceLog;

/// <summary>
/// Represents the background service that relays SMTP mail through Microsoft Graph.
/// </summary>
public sealed class GraphSmtpRelayService : BackgroundService
{
    private readonly ILogger _logger;
    private readonly SmtpServerBuilder _smtpServerBuilder;
    private SmtpServer.SmtpServer? _smtpServer;

    /// <summary>
    /// Initializes a new instance of the <see cref="GraphSmtpRelayService"/> class.
    /// </summary>
    /// <param name="logger">The logger used to write diagnostic messages.</param>
    /// <param name="smtpServerBuilder">The builder that assembles the SMTP server.</param>
    public GraphSmtpRelayService(ILogger<GraphSmtpRelayService> logger, SmtpServerBuilder smtpServerBuilder)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(smtpServerBuilder);

        _logger = logger;
        _smtpServerBuilder = smtpServerBuilder;
    }

    /// <summary>
    /// Builds the SMTP server, loading its certificates, before the worker loop starts.
    /// </summary>
    /// <param name="cancellationToken">The token that indicates the start process has been aborted.</param>
    /// <returns>A task that represents the start operation.</returns>
    public override Task StartAsync(CancellationToken cancellationToken)
    {
        LogStarting(_logger);

        // Surface build errors during startup rather than execute.
        try
        {
            _smtpServer = _smtpServerBuilder.Build();
        }
        catch (Exception e)
        {
            LogFailed(_logger, e);

            throw;
        }

        return base.StartAsync(cancellationToken);
    }

    /// <summary>
    /// Runs the SMTP server until the host requests a stop.
    /// </summary>
    /// <param name="stoppingToken">The token that is triggered when the host is stopping.</param>
    /// <returns>A task that represents the lifetime of the worker loop.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the SMTP server has not been built.</exception>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_smtpServer is null)
        {
            throw new InvalidOperationException("The SMTP server has not been built.");
        }

        try
        {
            await _smtpServer.StartAsync(stoppingToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogFailed(_logger, e);

            throw;
        }
    }
}