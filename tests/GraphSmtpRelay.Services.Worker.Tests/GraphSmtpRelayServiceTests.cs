namespace GraphSmtpRelay.Services.Worker.Tests;

using Common.Fixtures;

using GraphSmtpRelay.Configuration;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

/// <summary>
/// Represents tests for starting the relay with <see cref="GraphSmtpRelayService"/>.
/// </summary>
[TestClass]
public sealed class GraphSmtpRelayServiceTests : TestLoggerBase
{
    private const string Address = "127.0.0.1";
    private const string InvalidBase64 = "not base64!";
    private const int Port = 2525;
    private const string ServerName = "relay.example.com";

    private readonly ServiceProvider _serviceProvider = new ServiceCollection().BuildServiceProvider();

    /// <summary>
    /// Initializes a new instance of the <see cref="GraphSmtpRelayServiceTests"/> class.
    /// </summary>
    /// <param name="testContext">The MSTest context for the running test.</param>
    public GraphSmtpRelayServiceTests(TestContext testContext)
        : base(testContext)
    {
    }

    /// <summary>
    /// Verifies that a certificate that fails to load fails the service start, so the host fails to start.
    /// </summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    [TestMethod]
    public async Task GivenInvalidCertificate_WhenServiceStarted_ThenStartFails()
    {
        // Arrange
        var options = new SmtpOptions
        {
            Endpoints = [new() { Address = Address, Certificate = InvalidBase64, Port = Port }],
            ServerName = ServerName
        };
        using var builder = new SmtpServerBuilder(LoggerFactory, _serviceProvider, new FakeTimeProvider(), Options.Create(options));
        using var service = new GraphSmtpRelayService(LoggerFactory.CreateLogger<GraphSmtpRelayService>(), builder);

        // Act and Assert
        await Assert.ThrowsExactlyAsync<FormatException>(() => service.StartAsync(TestContext.CancellationToken));
    }

    /// <summary>
    /// Disposes the service provider and the logger factory.
    /// </summary>
    /// <param name="disposing"><see langword="true"/> when managed resources should be disposed; otherwise, <see langword="false"/>.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _serviceProvider.Dispose();
        }

        base.Dispose(disposing);
    }
}