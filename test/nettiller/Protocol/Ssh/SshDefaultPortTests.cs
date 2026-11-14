// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Telnet;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Tests of the default port of the SSH protocol: the descriptor the verb registers carries the port of <see cref="SshOptions.DefaultPort"/> of the credential domain, else <see cref="SshOptions.DEFAULT_PORT"/>, it is read once when
/// the descriptor is first resolved, and the endpoint resolver of the domain reports it unless the target or <see cref="NetTillerOptions.Port"/> names a port.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshDefaultPortTests
{
	private const string LAB = "lab";

	private static readonly DeviceTarget _device = new("device.example.com", DeviceType: "linux");

	private static TransportDescriptor DescriptorOf(ServiceProvider provider, string? domain) =>
		domain is null ? provider.GetRequiredService<TransportDescriptor>() : provider.GetRequiredKeyedService<TransportDescriptor>(domain);

	private static IDeviceEndpointResolver EndpointsOf(ServiceProvider provider, string? domain) =>
		domain is null ? provider.GetRequiredService<IDeviceEndpointResolver>() : provider.GetRequiredKeyedService<IDeviceEndpointResolver>(domain);

	private static ServiceCollection WithConfiguration(Dictionary<string, string?> values, out IConfigurationRoot configuration)
	{
		configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(configuration);
		return services;
	}

	/// <summary>
	/// Verifies that without a configured default port the descriptor carries the SSH constant, in the default domain and in a keyed one.
	/// </summary>
	/// <param name="keyed">Whether the builder has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseSshProtocol_WithoutADefaultPort_RegistersTheConstant(bool keyed)
	{
		// Arrange
		string? domain = keyed ? LAB : null;
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseSshProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(22, DescriptorOf(provider, domain).DefaultPort);
		Assert.Equal(SshOptions.DEFAULT_PORT, DescriptorOf(provider, domain).DefaultPort);
	}

	/// <summary>
	/// Verifies that the default port of the options replaces the constant in the descriptor, and that the rest of the descriptor is the one of SSH.
	/// </summary>
	/// <param name="keyed">Whether the builder has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseSshProtocol_WithADefaultPort_RegistersThatPort(bool keyed)
	{
		// Arrange
		string? domain = keyed ? LAB : null;
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseSshProtocol(static options => options.DefaultPort = 2222);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(TransportDescriptor.ForSshLike() with { DefaultPort = 2222 }, DescriptorOf(provider, domain));
	}

	/// <summary>
	/// Verifies that every credential domain has the default port of its own options: the default domain and a keyed domain do not share one.
	/// </summary>
	[Fact]
	public void UseSshProtocol_InTwoDomains_KeepsADefaultPortForEach()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol(static options => options.DefaultPort = 2200);
		_ = services.AddNetTiller(serviceKey: LAB).UseSshProtocol(static options => options.DefaultPort = 2300);
		_ = services.AddNetTiller(serviceKey: "plain").UseSshProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		Assert.Equal(2200, DescriptorOf(provider, null).DefaultPort);
		Assert.Equal(2300, DescriptorOf(provider, LAB).DefaultPort);
		Assert.Equal(22, DescriptorOf(provider, "plain").DefaultPort);
	}

	/// <summary>
	/// Verifies that the default port binds from the configuration section of the domain, <c>NetTiller:Ssh:DefaultPort</c> and <c>NetTiller:Lab:Ssh:DefaultPort</c> for example.
	/// </summary>
	[Fact]
	public void UseSshProtocol_WithSections_BindsTheDefaultPortOfEachDomain()
	{
		// Arrange
		ServiceCollection services = WithConfiguration(
			new Dictionary<string, string?> { ["NetTiller:Ssh:DefaultPort"] = "2200", ["NetTiller:Lab:Ssh:DefaultPort"] = "2300" },
			out _);
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol("NetTiller:Ssh");
		_ = services.AddNetTiller(serviceKey: LAB).UseSshProtocol("NetTiller:Lab:Ssh");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		Assert.Equal(2200, DescriptorOf(provider, null).DefaultPort);
		Assert.Equal(2300, DescriptorOf(provider, LAB).DefaultPort);
	}

	/// <summary>
	/// Verifies that a change of the options through <c>UpdateSshProtocol</c> reaches the descriptor, and that the last callback wins.
	/// </summary>
	[Fact]
	public void UpdateSshProtocol_ChangesTheDefaultPortOfTheDescriptor()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol(static options => options.DefaultPort = 2200).UpdateSshProtocol(static options => options.DefaultPort = 2400);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		Assert.Equal(2400, DescriptorOf(provider, null).DefaultPort);
	}

	/// <summary>
	/// Verifies that the default port is read once, when the descriptor is first resolved: a change of the configuration afterwards is not followed.
	/// </summary>
	[Fact]
	public void UseSshProtocol_ReadsTheDefaultPortOnce_WhenTheDescriptorIsFirstResolved()
	{
		// Arrange
		ServiceCollection services = WithConfiguration(new Dictionary<string, string?> { ["NetTiller:Ssh:DefaultPort"] = "2200" }, out IConfigurationRoot configuration);
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol("NetTiller:Ssh");
		using ServiceProvider provider = services.BuildServiceProvider();
		TransportDescriptor first = DescriptorOf(provider, null);

		// Act
		configuration["NetTiller:Ssh:DefaultPort"] = "2300";
		configuration.Reload();
		TransportDescriptor second = DescriptorOf(provider, null);

		// Assert
		Assert.Equal(2300, provider.GetRequiredService<IOptionsMonitor<SshOptions>>().CurrentValue.DefaultPort);
		Assert.Same(first, second);
		Assert.Equal(2200, second.DefaultPort);
	}

	/// <summary>
	/// Verifies that a default port outside 1 to 65535 fails when the descriptor is first resolved, with the failure of the options validation that names the member, and not with a bare range exception.
	/// </summary>
	/// <param name="port">The default port.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(65536)]
	public void UseSshProtocol_WithADefaultPortOutOfRange_FailsTheFirstResolutionWithTheValidationFailure(int port)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol(options => options.DefaultPort = port);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<TransportDescriptor>());

		// Assert
		Assert.Contains("DefaultPort", string.Join(' ', failure.Failures), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the default port of the SSH options does not leak into a credential domain that selected Telnet afterwards: the descriptor of the domain is the one of Telnet, with its own port.
	/// </summary>
	[Fact]
	public void UseTelnetProtocol_AfterUseSshProtocol_DoesNotCarryTheSshDefaultPort()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol(static options => options.DefaultPort = 2200).UseTelnetProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		Assert.Equal(TelnetOptions.DEFAULT_PORT, DescriptorOf(provider, null).DefaultPort);
	}

	/// <summary>
	/// Verifies, through the endpoint resolver of the domain, the precedence of the sources of the port: the port of the target, then <see cref="NetTillerOptions.Port"/>, then the default port of the SSH options, then the SSH constant.
	/// </summary>
	/// <param name="targetPort">The port of the target, or zero for none.</param>
	/// <param name="optionsPort">The port of <see cref="NetTillerOptions"/>, or zero for none.</param>
	/// <param name="defaultPort">The default port of the SSH options, or zero for none.</param>
	/// <param name="expected">The port of the endpoint.</param>
	[Theory]
	[InlineData(830, 2200, 2300, 830)]
	[InlineData(0, 2200, 2300, 2200)]
	[InlineData(0, 0, 2300, 2300)]
	[InlineData(0, 0, 0, 22)]
	public void EndpointResolver_AppliesThePrecedenceOfThePortSources(int targetPort, int optionsPort, int defaultPort, int expected)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(options => options.Port = optionsPort == 0 ? null : optionsPort).UseSshProtocol(options => options.DefaultPort = defaultPort == 0 ? null : defaultPort);
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceTarget target = _device with { Port = targetPort == 0 ? null : targetPort };

		// Act
		bool resolved = EndpointsOf(provider, null).TryResolve(target, out DeviceEndpoint? endpoint);

		// Assert
		Assert.True(resolved);
		Assert.Equal(expected, endpoint?.Port);
	}
}
