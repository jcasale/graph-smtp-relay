namespace GraphSmtpRelay.Services.Worker.Tests;

using System.Security.Cryptography;

using Common.Fixtures;
using Common.TestData;

using GraphSmtpRelay.Configuration;
using GraphSmtpRelay.Services.Worker.Logging;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

using Moq;

/// <summary>
/// Represents tests for building the SMTP server with <see cref="SmtpServerBuilder"/>.
/// </summary>
[TestClass]
public sealed class SmtpServerBuilderTests : TestLoggerBase
{
    private const string Address = "127.0.0.1";
    private const string MissingCertificateFileName = "missing.pfx";
    private const int Port = 2525;
    private const int SecondPort = 2526;
    private const int SecondsOutsideValidity = 1;
    private const string ServerName = "relay.example.com";

    private readonly ServiceProvider _serviceProvider = new ServiceCollection().BuildServiceProvider();

    /// <summary>
    /// Initializes a new instance of the <see cref="SmtpServerBuilderTests"/> class.
    /// </summary>
    /// <param name="testContext">The MSTest context for the running test.</param>
    public SmtpServerBuilderTests(TestContext testContext)
        : base(testContext)
    {
    }

    /// <summary>
    /// Verifies that the server can be built only once.
    /// </summary>
    [TestMethod]
    public void GivenBuiltServer_WhenBuildCalledAgain_ThenRequestIsRejected()
    {
        // Arrange
        using var builder = CreateBuilder();
        _ = builder.Build();

        // Act and Assert
        Assert.ThrowsExactly<InvalidOperationException>(builder.Build);
    }

    /// <summary>
    /// Verifies that a certificate without a private key is rejected and logged.
    /// </summary>
    [TestMethod]
    public void GivenCertificateWithoutPrivateKey_WhenBuildCalled_ThenValidationFailureIsLogged()
    {
        // Arrange
        var logger = new Mock<ILogger>();
        logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        var loggerFactory = new Mock<ILoggerFactory>();
        loggerFactory.Setup(f => f.CreateLogger(It.IsAny<string>())).Returns(logger.Object);
        var options = new SmtpOptions
        {
            Endpoints = [new() { Address = Address, Certificate = Convert.ToBase64String(TestCertificate.Default.GetUnprotectedWithoutPrivateKey()), Port = Port }],
            ServerName = ServerName
        };
        using var builder = new SmtpServerBuilder(loggerFactory.Object, _serviceProvider, new FakeTimeProvider(TestCertificate.Default.WithinValidity), Options.Create(options));

        // Act
        var exception = Assert.ThrowsExactly<InvalidOperationException>(builder.Build);

        // Assert
        logger.Verify(
            l => l.Log(
                LogLevel.Error,
                It.Is<EventId>(e => e.Id == SmtpServerBuilderLog.EventIds.CertificateValidationFailed),
                It.IsAny<It.IsAnyType>(),
                exception,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once());
        logger.Verify(
            l => l.Log(
                It.IsAny<LogLevel>(),
                It.Is<EventId>(e => e.Id == SmtpServerBuilderLog.EventIds.CertificateLoadFailed),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Never());
    }

    /// <summary>
    /// Verifies that a disposed builder cannot build the server.
    /// </summary>
    [TestMethod]
    public void GivenDisposedBuilder_WhenBuildCalled_ThenRequestIsRejected()
    {
        // Arrange
        var builder = CreateBuilder();
        builder.Dispose();

        // Act and Assert
        Assert.ThrowsExactly<ObjectDisposedException>(builder.Build);
    }

    /// <summary>
    /// Verifies that a certificate that fails to load is logged with its raw exception.
    /// </summary>
    [TestMethod]
    public void GivenEndpointWithMissingCertificateFile_WhenBuildCalled_ThenLoadFailureIsLogged()
    {
        // Arrange
        var logger = new Mock<ILogger>();
        logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        var loggerFactory = new Mock<ILoggerFactory>();
        loggerFactory.Setup(f => f.CreateLogger(It.IsAny<string>())).Returns(logger.Object);
        var options = new SmtpOptions
        {
            Endpoints =
            [
                new() { Address = Address, Certificate = Convert.ToBase64String(TestCertificate.Default.GetUnprotected()), Port = Port },
                new() { Address = Address, CertificatePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), MissingCertificateFileName), Port = SecondPort }
            ],
            ServerName = ServerName
        };
        using var builder = new SmtpServerBuilder(loggerFactory.Object, _serviceProvider, new FakeTimeProvider(TestCertificate.Default.WithinValidity), Options.Create(options));

        // Act
        var exception = Assert.ThrowsExactly<CryptographicException>(builder.Build);

        // Assert
        logger.Verify(
            l => l.Log(
                LogLevel.Error,
                It.Is<EventId>(e => e.Id == SmtpServerBuilderLog.EventIds.CertificateLoadFailed),
                It.IsAny<It.IsAnyType>(),
                exception,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once());
        logger.Verify(
            l => l.Log(
                It.IsAny<LogLevel>(),
                It.Is<EventId>(e => e.Id == SmtpServerBuilderLog.EventIds.CertificateValidationFailed),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Never());
    }

    /// <summary>
    /// Verifies that the server cannot be built again after a failed build, and that the failed build does not dispose the builder.
    /// </summary>
    [TestMethod]
    public void GivenFailedBuild_WhenBuildCalledAgain_ThenRequestIsRejected()
    {
        // Arrange
        var testCertificate = TestCertificate.Default;
        var timeProvider = new FakeTimeProvider(testCertificate.NotAfter.AddSeconds(SecondsOutsideValidity));
        var options = new SmtpOptions
        {
            Endpoints = [new() { Address = Address, Certificate = Convert.ToBase64String(testCertificate.GetUnprotected()), Port = Port }],
            ServerName = ServerName
        };
        using var builder = new SmtpServerBuilder(LoggerFactory, _serviceProvider, timeProvider, Options.Create(options));
        _ = Assert.ThrowsExactly<InvalidOperationException>(builder.Build);

        // Act and Assert
        Assert.ThrowsExactly<InvalidOperationException>(builder.Build);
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

    /// <summary>
    /// Creates a builder for options with one endpoint that has a base64-encoded certificate.
    /// </summary>
    /// <returns>The builder.</returns>
    private SmtpServerBuilder CreateBuilder()
    {
        var options = new SmtpOptions
        {
            Endpoints = [new() { Address = Address, Certificate = Convert.ToBase64String(TestCertificate.Default.GetUnprotected()), Port = Port }],
            ServerName = ServerName
        };

        return new(LoggerFactory, _serviceProvider, new FakeTimeProvider(TestCertificate.Default.WithinValidity), Options.Create(options));
    }
}