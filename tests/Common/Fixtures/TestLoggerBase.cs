namespace Common.Fixtures;

using Common.Logging;

using Microsoft.Extensions.Logging;

/// <summary>
/// Represents a base test fixture that provides a logger factory.
/// </summary>
/// <remarks>
/// Loggers created by the factory write to the <see cref="Microsoft.VisualStudio.TestTools.UnitTesting.TestContext"/> output stream.
/// </remarks>
public abstract class TestLoggerBase : IDisposable
{
    private readonly ILoggerFactory _loggerFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="TestLoggerBase"/> class.
    /// </summary>
    /// <param name="testContext">The test context instance.</param>
    protected TestLoggerBase(TestContext testContext)
    {
        ArgumentNullException.ThrowIfNull(testContext);

        _loggerFactory = TestLogging.CreateLoggerFactory(testContext);

        TestContext = testContext;
    }

    /// <summary>
    /// Gets a value indicating whether the fixture has been disposed.
    /// </summary>
    protected bool IsDisposed { get; private set; }

    /// <summary>
    /// Gets the logger factory used by the handler under test.
    /// </summary>
    protected ILoggerFactory LoggerFactory =>
        IsDisposed
            ? throw new ObjectDisposedException(GetType().Name)
            : _loggerFactory;

    /// <summary>
    /// Gets the test context for the currently running test.
    /// </summary>
    protected TestContext TestContext { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Disposes the logger factory.
    /// </summary>
    /// <param name="disposing"><see langword="true"/> when managed resources should be disposed; otherwise, <see langword="false"/>.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (IsDisposed)
        {
            return;
        }

        if (disposing)
        {
            _loggerFactory.Dispose();
        }

        IsDisposed = true;
    }
}