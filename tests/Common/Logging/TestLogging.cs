namespace Common.Logging;

using Microsoft.Extensions.Logging;

/// <summary>
/// Represents a class for configuring logging in unit tests.
/// </summary>
public static class TestLogging
{
    /// <summary>
    /// Creates a new logger factory that writes to the supplied test context.
    /// </summary>
    /// <param name="testContext">The test context instance.</param>
    /// <returns>An instance of a <see cref="ILoggerFactory"/> with a <see cref="TestContextLogger"/>.</returns>
    public static ILoggerFactory CreateLoggerFactory(TestContext testContext)
    {
        ArgumentNullException.ThrowIfNull(testContext);

        return LoggerFactory.Create(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Trace);
            builder.AddFilter("Microsoft", LogLevel.Warning);
            builder.AddProvider(new TestContextLoggerProvider(testContext));
        });
    }
}