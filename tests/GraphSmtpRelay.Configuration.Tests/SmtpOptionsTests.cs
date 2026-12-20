namespace GraphSmtpRelay.Configuration.Tests;

using System.Globalization;
using System.Security.Authentication;

using GraphSmtpRelay.Extensions;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

/// <summary>
/// Represents tests for validating <see cref="SmtpOptions"/> directly, and for binding and validating it through the options pipeline used at startup.
/// </summary>
[TestClass]
public sealed class SmtpOptionsTests
{
    private const string AddressKey = "Smtp:Endpoints:0:Address";
    private const string AddressValue = "127.0.0.1";
    private const string CommandWaitTimeoutAboveRange = "24.20:31:23.6480000";
    private const string EmptyValue = "";
    private const string InvalidAddressValue = "localhost";
    private const int Port = 2525;
    private const string PortKey = "Smtp:Endpoints:0:Port";
    private const string PortValue = "2525";
    private const string ServerNameKey = "Smtp:ServerName";
    private const string ServerNameValue = "relay.example.com";
    private const string SessionTimeoutKey = "Smtp:Endpoints:0:SessionTimeout";
    private const string SessionTimeoutValue = "00:01:30";
    private const string SupportedSslProtocolsKey = "Smtp:Endpoints:0:SupportedSslProtocols";
    private const string SupportedSslProtocolsValue = "Tls12, Tls13";
    private const string WhitespaceValue = " ";
    private const int ZeroCount = 0;
    private const string ZeroTimeSpanValue = "00:00:00";
    private const string ZeroValue = "0";

    /// <summary>
    /// Verifies that an empty endpoint collection fails validation.
    /// </summary>
    /// <remarks>
    /// The binder leaves the default empty collection when no endpoints are configured, so this also covers a missing endpoints section.
    /// </remarks>
    [TestMethod]
    public void GivenEmptyEndpoints_WhenValidated_ThenEndpointsErrorIsReturned()
    {
        // Arrange
        const string expectedMemberName = nameof(SmtpOptions.Endpoints);
        var options = new SmtpOptions
        {
            Endpoints = [],
            ServerName = ServerNameValue
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        var memberName = Assert.ContainsSingle(result.MemberNames);
        Assert.AreEqual(expectedMemberName, memberName, StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that an empty server name fails validation.
    /// </summary>
    /// <param name="serverName">The empty server name.</param>
    [TestMethod]
    [DataRow(EmptyValue)]
    [DataRow(WhitespaceValue)]
    public void GivenEmptyServerName_WhenValidated_ThenServerNameErrorIsReturned(string serverName)
    {
        // Arrange
        const string expectedMemberName = nameof(SmtpOptions.ServerName);
        var options = new SmtpOptions
        {
            Endpoints = [new() { Address = AddressValue, Port = Port }],
            ServerName = serverName
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        var memberName = Assert.ContainsSingle(result.MemberNames);
        Assert.AreEqual(expectedMemberName, memberName, StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that an invalid setting on a nested endpoint fails validation and names the member.
    /// </summary>
    /// <remarks>
    /// The endpoint rules themselves are covered by <see cref="EndpointDefinitionOptionsTests"/>, so these cases only prove that the pipeline validates each endpoint,
    /// using one data annotation failure and one <see cref="System.ComponentModel.DataAnnotations.IValidatableObject"/> failure.
    /// </remarks>
    /// <param name="key">The configuration key to override.</param>
    /// <param name="value">The invalid value to set.</param>
    /// <param name="expectedMemberName">The member name expected in the validation failure.</param>
    [TestMethod]
    [DataRow(PortKey, ZeroValue, nameof(EndpointDefinitionOptions.Port))]
    [DataRow(AddressKey, InvalidAddressValue, nameof(EndpointDefinitionOptions.Address))]
    public void GivenInvalidSetting_WhenOptionsResolved_ThenValidationFails(string key, string value, string expectedMemberName)
    {
        // Arrange
        var settings = CreateMinimalSettings();
        settings[key] = value;
        using var provider = CreateServiceProvider(settings);
        var options = provider.GetRequiredService<IOptions<SmtpOptions>>();

        // Act
        var exception = Assert.ThrowsExactly<OptionsValidationException>(() => options.Value);

        // Assert
        var failure = Assert.ContainsSingle(exception.Failures);
        Assert.Contains(expectedMemberName, failure, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that unspecified settings keep their documented defaults.
    /// </summary>
    /// <remarks>
    /// Endpoints are only bound through <see cref="SmtpOptions"/>, so the endpoint defaults are asserted here.
    /// </remarks>
    [TestMethod]
    public void GivenMinimalConfiguration_WhenOptionsResolved_ThenDefaultsAreApplied()
    {
        // Arrange
        const int expectedMaxRetryCount = 5;
        const int expectedNetworkBufferSize = 128;
        var expectedCommandWaitTimeout = TimeSpan.FromMinutes(5);
        const SslProtocols expectedSupportedSslProtocols = SslProtocols.None;
        var expectedSessionTimeout = TimeSpan.FromMinutes(30);
        using var provider = CreateServiceProvider(CreateMinimalSettings());
        var options = provider.GetRequiredService<IOptions<SmtpOptions>>();

        // Act
        var value = options.Value;

        // Assert
        Assert.AreEqual(expectedCommandWaitTimeout, value.CommandWaitTimeout);
        Assert.AreEqual(expectedMaxRetryCount, value.MaxRetryCount);
        Assert.AreEqual(expectedNetworkBufferSize, value.NetworkBufferSize);
        var endpoint = Assert.ContainsSingle(value.Endpoints);
        Assert.AreEqual(expectedSessionTimeout, endpoint.SessionTimeout);
        Assert.AreEqual(expectedSupportedSslProtocols, endpoint.SupportedSslProtocols);
    }

    /// <summary>
    /// Verifies that a null endpoint collection fails validation.
    /// </summary>
    /// <remarks>
    /// The minimum length check treats a null collection as valid, so only the required check catches it.
    /// </remarks>
    [TestMethod]
    public void GivenNullEndpoints_WhenValidated_ThenEndpointsErrorIsReturned()
    {
        // Arrange
        const string expectedMemberName = nameof(SmtpOptions.Endpoints);
        var options = new SmtpOptions
        {
            Endpoints = null!,
            ServerName = ServerNameValue
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        var memberName = Assert.ContainsSingle(result.MemberNames);
        Assert.AreEqual(expectedMemberName, memberName, StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that a command wait timeout outside the supported range fails validation.
    /// </summary>
    /// <param name="commandWaitTimeout">The out of range command wait timeout in invariant culture format.</param>
    [TestMethod]
    [DataRow(ZeroTimeSpanValue)]
    [DataRow(CommandWaitTimeoutAboveRange)]
    public void GivenOutOfRangeCommandWaitTimeout_WhenValidated_ThenCommandWaitTimeoutErrorIsReturned(string commandWaitTimeout)
    {
        // Arrange
        const string expectedMemberName = nameof(SmtpOptions.CommandWaitTimeout);
        var options = new SmtpOptions
        {
            CommandWaitTimeout = TimeSpan.Parse(commandWaitTimeout, CultureInfo.InvariantCulture),
            Endpoints = [new() { Address = AddressValue, Port = Port }],
            ServerName = ServerNameValue
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        var memberName = Assert.ContainsSingle(result.MemberNames);
        Assert.AreEqual(expectedMemberName, memberName, StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that valid settings bind to the options, including enum flags and time spans from strings.
    /// </summary>
    [TestMethod]
    public void GivenValidConfiguration_WhenOptionsResolved_ThenValuesAreBound()
    {
        // Arrange
        const SslProtocols expectedSupportedSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;
        var expectedSessionTimeout = TimeSpan.FromSeconds(90);
        var settings = CreateMinimalSettings();
        settings[SessionTimeoutKey] = SessionTimeoutValue;
        settings[SupportedSslProtocolsKey] = SupportedSslProtocolsValue;
        using var provider = CreateServiceProvider(settings);
        var options = provider.GetRequiredService<IOptions<SmtpOptions>>();

        // Act
        var value = options.Value;

        // Assert
        Assert.AreEqual(ServerNameValue, value.ServerName, StringComparer.Ordinal);
        var endpoint = Assert.ContainsSingle(value.Endpoints);
        Assert.AreEqual(AddressValue, endpoint.Address, StringComparer.Ordinal);
        Assert.AreEqual(Port, endpoint.Port);
        Assert.AreEqual(expectedSessionTimeout, endpoint.SessionTimeout);
        Assert.AreEqual(expectedSupportedSslProtocols, endpoint.SupportedSslProtocols);
    }

    /// <summary>
    /// Verifies that a maximum retry count of zero fails validation.
    /// </summary>
    /// <remarks>
    /// The upper bound is <see cref="int.MaxValue"/> and cannot be exceeded, so only the lower bound is tested.
    /// </remarks>
    [TestMethod]
    public void GivenZeroMaxRetryCount_WhenValidated_ThenMaxRetryCountErrorIsReturned()
    {
        // Arrange
        const string expectedMemberName = nameof(SmtpOptions.MaxRetryCount);
        var options = new SmtpOptions
        {
            Endpoints = [new() { Address = AddressValue, Port = Port }],
            MaxRetryCount = ZeroCount,
            ServerName = ServerNameValue
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        var memberName = Assert.ContainsSingle(result.MemberNames);
        Assert.AreEqual(expectedMemberName, memberName, StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that a network buffer size of zero fails validation.
    /// </summary>
    /// <remarks>
    /// The upper bound is <see cref="int.MaxValue"/> and cannot be exceeded, so only the lower bound is tested.
    /// </remarks>
    [TestMethod]
    public void GivenZeroNetworkBufferSize_WhenValidated_ThenNetworkBufferSizeErrorIsReturned()
    {
        // Arrange
        const string expectedMemberName = nameof(SmtpOptions.NetworkBufferSize);
        var options = new SmtpOptions
        {
            Endpoints = [new() { Address = AddressValue, Port = Port }],
            NetworkBufferSize = ZeroCount,
            ServerName = ServerNameValue
        };

        // Act
        var results = TestValidator.Validate(options);

        // Assert
        var result = Assert.ContainsSingle(results);
        var memberName = Assert.ContainsSingle(result.MemberNames);
        Assert.AreEqual(expectedMemberName, memberName, StringComparer.Ordinal);
    }

    /// <summary>
    /// Creates the smallest set of settings that passes validation.
    /// </summary>
    /// <returns>The settings keyed by configuration path.</returns>
    private static Dictionary<string, string?> CreateMinimalSettings() => new(StringComparer.OrdinalIgnoreCase)
    {
        [AddressKey] = AddressValue,
        [PortKey] = PortValue,
        [ServerNameKey] = ServerNameValue
    };

    /// <summary>
    /// Creates a service provider that registers <see cref="SmtpOptions"/> with the same registration the application uses at startup.
    /// </summary>
    /// <param name="settings">The settings keyed by configuration path.</param>
    /// <returns>The service provider.</returns>
    private static ServiceProvider CreateServiceProvider(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSmtpOptions();

        return services.BuildServiceProvider();
    }
}