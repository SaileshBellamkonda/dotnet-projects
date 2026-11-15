// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// Tests of the default port of the Telnet protocol: <see cref="TelnetOptions.DEFAULT_PORT"/>, the override <see cref="TelnetOptions.DefaultPort"/> and its validation, and the descriptor the verb registers, which carries the port of the
/// options of the credential domain and is read once.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TelnetDefaultPortTests
{
	private const string LAB = "lab";

	private static readonly TelnetOptionsValidator _validator = new();

	private static readonly DeviceTarget _device = new("device.example.com", DeviceType: "cisco_ios");

	private static TransportDescriptor DescriptorOf(ServiceProvider provider, string? domain) =>
		domain is null ? provider.GetRequiredService<TransportDescriptor>() : provider.GetRequiredKeyedService<TransportDescriptor>(domain);

	/// <summary>
	/// Verifies the constant and the default of the override.
	/// </summary>
	[Fact]
	public void Defaults_AreTheTelnetPort_AndNoOverride()
	{
		// Act
		TelnetOptions options = new();

		// Assert
		Assert.Equal(23, TelnetOptions.DEFAULT_PORT);
		Assert.Null(options.DefaultPort);
		Assert.False(options.Allow);
		Assert.True(_validator.Validate(null, options).Succeeded);
	}

	/// <summary>
	/// Verifies that the default port is valid from 1 to 65535 and that any other value, or a missing value, is judged as such.
	/// </summary>
	/// <param name="port">The default port.</param>
	/// <param name="valid">Whether the port is valid.</param>
	[Theory]
	[InlineData(1, true)]
	[InlineData(23, true)]
	[InlineData(2323, true)]
	[InlineData(65535, true)]
	[InlineData(0, false)]
	[InlineData(-1, false)]
	[InlineData(65536, false)]
	public void Validator_AcceptsDefaultPortsFromOneTo65535(int port, bool valid)
	{
		// Arrange
		TelnetOptions options = new() { DefaultPort = port };

		// Act
		ValidateOptionsResult result = _validator.Validate(null, options);

		// Assert
		Assert.Equal(valid, result.Succeeded);
		if (!valid)
		{
			Assert.Contains("DefaultPort", string.Join(' ', result.Failures!), StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that a failure carries the name of the options, so that the problem of a keyed credential domain is told from the problem of the default one, and that the default name adds no prefix.
	/// </summary>
	[Fact]
	public void Validator_PrefixesTheNameOfANamedOptionsInstance()
	{
		// Arrange
		TelnetOptions options = new() { DefaultPort = 0 };

		// Act
		ValidateOptionsResult named = _validator.Validate(LAB, options);
		ValidateOptionsResult unnamed = _validator.Validate(Options.DefaultName, options);

		// Assert
		Assert.StartsWith("[lab] ", Assert.Single(named.Failures!), StringComparison.Ordinal);
		Assert.DoesNotContain("[", Assert.Single(unnamed.Failures!), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that missing options are refused.
	/// </summary>
	[Fact]
	public void Validator_RefusesNullOptions()
	{
		// Arrange
		TelnetOptions? options = null;

		// Act
		ValidateOptionsResult result = _validator.Validate(null, options!);

		// Assert
		Assert.True(result.Failed);
	}

	/// <summary>
	/// Verifies that selecting Telnet registers the validator of its options.
	/// </summary>
	[Fact]
	public void UseTelnetProtocol_RegistersTheOptionsValidator()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseTelnetProtocol().UseTelnetProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		_ = Assert.Single(provider.GetServices<IValidateOptions<TelnetOptions>>(), static validator => validator is TelnetOptionsValidator);
	}

	/// <summary>
	/// Verifies that without a configured default port the descriptor carries the Telnet constant, in the default domain and in a keyed one.
	/// </summary>
	/// <param name="keyed">Whether the builder has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseTelnetProtocol_WithoutADefaultPort_RegistersTheConstant(bool keyed)
	{
		// Arrange
		string? domain = keyed ? LAB : null;
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseTelnetProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(TransportDescriptor.ForTelnetLike(), DescriptorOf(provider, domain));
		Assert.Equal(TelnetOptions.DEFAULT_PORT, DescriptorOf(provider, domain).DefaultPort);
	}

	/// <summary>
	/// Verifies that the default port of the options replaces the constant in the descriptor, in the default domain and in a keyed one.
	/// </summary>
	/// <param name="keyed">Whether the builder has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseTelnetProtocol_WithADefaultPort_RegistersThatPort(bool keyed)
	{
		// Arrange
		string? domain = keyed ? LAB : null;
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseTelnetProtocol(static options => options.DefaultPort = 2323);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(TransportDescriptor.ForTelnetLike() with { DefaultPort = 2323 }, DescriptorOf(provider, domain));
	}

	/// <summary>
	/// Verifies that the default port binds from the configuration section of the domain.
	/// </summary>
	[Fact]
	public void UseTelnetProtocol_WithSections_BindsTheDefaultPortOfEachDomain()
	{
		// Arrange
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["NetTiller:Telnet:DefaultPort"] = "2323", ["NetTiller:Lab:Telnet:DefaultPort"] = "2424" }).Build();
		ServiceCollection services = new();
		_ = services.AddSingleton(configuration);
		_ = services.AddNetTillerWithDefaultDrivers().UseTelnetProtocol("NetTiller:Telnet");
		_ = services.AddNetTiller(serviceKey: LAB).UseTelnetProtocol("NetTiller:Lab:Telnet");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		Assert.Equal(2323, DescriptorOf(provider, null).DefaultPort);
		Assert.Equal(2424, DescriptorOf(provider, LAB).DefaultPort);
	}

	/// <summary>
	/// Verifies that the default port is read once, when the descriptor is first resolved: a change of the configuration afterwards is not followed.
	/// </summary>
	[Fact]
	public void UseTelnetProtocol_ReadsTheDefaultPortOnce_WhenTheDescriptorIsFirstResolved()
	{
		// Arrange
		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["NetTiller:Telnet:DefaultPort"] = "2323" }).Build();
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(configuration);
		_ = services.AddNetTillerWithDefaultDrivers().UseTelnetProtocol("NetTiller:Telnet");
		using ServiceProvider provider = services.BuildServiceProvider();
		TransportDescriptor first = DescriptorOf(provider, null);

		// Act
		configuration["NetTiller:Telnet:DefaultPort"] = "2424";
		configuration.Reload();
		TransportDescriptor second = DescriptorOf(provider, null);

		// Assert
		Assert.Equal(2424, provider.GetRequiredService<IOptionsMonitor<TelnetOptions>>().CurrentValue.DefaultPort);
		Assert.Same(first, second);
		Assert.Equal(2323, second.DefaultPort);
	}

	/// <summary>
	/// Verifies that a default port outside 1 to 65535 fails when the descriptor is first resolved, with the failure of the options validation that names the member.
	/// </summary>
	/// <param name="port">The default port.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(65536)]
	public void UseTelnetProtocol_WithADefaultPortOutOfRange_FailsTheFirstResolutionWithTheValidationFailure(int port)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTelnetProtocol(options => options.DefaultPort = port);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<TransportDescriptor>());

		// Assert
		Assert.Contains("DefaultPort", string.Join(' ', failure.Failures), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the section overload checks the options at the start of the host when it is asked to, in the default domain and in a keyed one: a default port outside 1 to 65535 fails the start with the failure of the
	/// options validation, as it does for SSH.
	/// </summary>
	/// <param name="keyed">Whether the builder has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseTelnetProtocol_WithValidateOptionsOnStart_FailsTheStartForADefaultPortOutOfRange(bool keyed)
	{
		// Arrange
		string? domain = keyed ? LAB : null;
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["NetTiller:Telnet:DefaultPort"] = "0" }).Build();
		ServiceCollection services = new();
		_ = services.AddSingleton(configuration);
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseTelnetProtocol("NetTiller:Telnet", validateOptionsOnStart: true);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

		// Assert
		Assert.Contains("DefaultPort", string.Join(' ', failure.Failures), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that without the switch the same configuration does not fail the start: the problem surfaces when the descriptor is first resolved.
	/// </summary>
	[Fact]
	public void UseTelnetProtocol_WithoutValidateOptionsOnStart_DoesNotFailTheStart()
	{
		// Arrange
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["NetTiller:Telnet:DefaultPort"] = "0" }).Build();
		ServiceCollection services = new();
		_ = services.AddSingleton(configuration);
		_ = services.AddNetTillerWithDefaultDrivers().UseTelnetProtocol("NetTiller:Telnet");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		IStartupValidator? validator = provider.GetService<IStartupValidator>();
		validator?.Validate();

		// Assert
		_ = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<TransportDescriptor>());
	}

	/// <summary>
	/// Verifies, through the endpoint resolver of the domain, the precedence of the sources of the port: the port of the target, then <see cref="NetTillerOptions.Port"/>, then the default port of the Telnet options, then the Telnet constant.
	/// </summary>
	/// <param name="targetPort">The port of the target, or zero for none.</param>
	/// <param name="optionsPort">The port of <see cref="NetTillerOptions"/>, or zero for none.</param>
	/// <param name="defaultPort">The default port of the Telnet options, or zero for none.</param>
	/// <param name="expected">The port of the endpoint.</param>
	[Theory]
	[InlineData(830, 2200, 2323, 830)]
	[InlineData(0, 2200, 2323, 2200)]
	[InlineData(0, 0, 2323, 2323)]
	[InlineData(0, 0, 0, 23)]
	public void EndpointResolver_AppliesThePrecedenceOfThePortSources(int targetPort, int optionsPort, int defaultPort, int expected)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(options => options.Port = optionsPort == 0 ? null : optionsPort).UseTelnetProtocol(options => options.DefaultPort = defaultPort == 0 ? null : defaultPort);
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceTarget target = _device with { Port = targetPort == 0 ? null : targetPort };

		// Act
		bool resolved = provider.GetRequiredService<IDeviceEndpointResolver>().TryResolve(target, out DeviceEndpoint? endpoint);

		// Assert
		Assert.True(resolved);
		Assert.Equal(expected, endpoint?.Port);
	}
}
