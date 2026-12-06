namespace GraphSmtpRelay.Services.Worker.Extensions.Tests;

using GraphSmtpRelay.Configuration;

using SmtpServer;

/// <summary>
/// Represents tests for mapping an <see cref="SmtpOptions"/> to the SMTP server types.
/// </summary>
[TestClass]
public sealed class SmtpOptionsExtensionsTests
{
    private const string Address = "127.0.0.1";
    private const int FirstPort = 25;
    private const int MaxRetryCount = 9;
    private const int NetworkBufferSize = 256;
    private const int SecondPort = 587;
    private const string ServerName = "relay.example.com";

    /// <summary>
    /// Verifies that every server setting and each endpoint definition map to the SMTP server options, and that the maximum message size is always 4 MB and enforced strictly.
    /// </summary>
    [TestMethod]
    public void GivenSmtpOptions_WhenMappedToSmtpServerOptions_ThenValuesAreMapped()
    {
        // Arrange
        const int expectedEndpointCount = 2;
        const int expectedMaxMessageSize = 4194304;
        const MaxMessageSizeHandling expectedMaxMessageSizeHandling = MaxMessageSizeHandling.Strict;
        var expectedCommandWaitTimeout = TimeSpan.FromMinutes(1);
        var firstEndpoint = new EndpointDefinitionOptions { Address = Address, Port = FirstPort };
        var secondEndpoint = new EndpointDefinitionOptions { Address = Address, Port = SecondPort };
        var options = new SmtpOptions
        {
            CommandWaitTimeout = expectedCommandWaitTimeout,
            Endpoints =
            [
                firstEndpoint,
                secondEndpoint
            ],
            MaxRetryCount = MaxRetryCount,
            NetworkBufferSize = NetworkBufferSize,
            ServerName = ServerName
        };
        var endpoints = new List<IEndpointDefinition>
        {
            firstEndpoint.ToEndpointDefinition(),
            secondEndpoint.ToEndpointDefinition()
        };

        // Act
        var serverOptions = options.ToSmtpServerOptions(endpoints);

        // Assert
        Assert.AreEqual(ServerName, serverOptions.ServerName, StringComparer.Ordinal);
        Assert.AreEqual(expectedCommandWaitTimeout, serverOptions.CommandWaitTimeout);
        Assert.AreEqual(expectedMaxMessageSize, serverOptions.MaxMessageSizeOptions.Length);
        Assert.AreEqual(expectedMaxMessageSizeHandling, serverOptions.MaxMessageSizeOptions.Handling);
        Assert.AreEqual(MaxRetryCount, serverOptions.MaxRetryCount);
        Assert.AreEqual(NetworkBufferSize, serverOptions.NetworkBufferSize);
        Assert.HasCount(expectedEndpointCount, serverOptions.Endpoints);
        Assert.AreSame(endpoints[0], serverOptions.Endpoints[0]);
        Assert.AreSame(endpoints[1], serverOptions.Endpoints[1]);
    }
}