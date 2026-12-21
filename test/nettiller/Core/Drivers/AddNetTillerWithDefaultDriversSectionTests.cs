// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests the configuration-section overload of <see cref="TestRegistries.AddNetTillerWithDefaultDrivers(IServiceCollection, string, string?, bool)"/>: it registers a test host the way <c>AddNetTiller(section, serviceKey, validateOptionsOnStart)</c> does,
/// with the default drivers on top. The section names of these tests are not the usual <c>NetTiller</c>, and the usual section carries other values, so a helper that reads a section of its own is seen.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AddNetTillerWithDefaultDriversSectionTests
{
	// The 25 base keys in ordinal order, written down here and read from no registry.
	private static readonly string[] _baseKeys =
	[
		"arista_eos",
		"brocade_vyos",
		"cisco_asa",
		"cisco_ios",
		"cisco_ioswlc",
		"cisco_nxos",
		"cisco_xe",
		"cisco_xr",
		"endpoint_only",
		"fortinet",
		"frr",
		"generic",
		"generic_termserver",
		"huawei",
		"huawei_vrp",
		"huawei_vrpv8",
		"juniper",
		"juniper_junos",
		"linux",
		"mikrotik_routeros",
		"nokia_srl",
		"paloalto_panos",
		"terminal_server",
		"vyatta_vyos",
		"vyos",
	];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static IConfiguration Config(params (string Key, string Value)[] values) =>
		new ConfigurationBuilder().AddInMemoryCollection(values.Select(static v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

	private static IHostBuilder HostWith(Action<IServiceCollection> register, params (string Key, string Value)[] configuration) =>
		new HostBuilder()
			.ConfigureAppConfiguration(builder => builder.AddInMemoryCollection(configuration.Select(static v => new KeyValuePair<string, string?>(v.Key, v.Value))))
			.ConfigureServices((_, services) => register(services));

	/// <summary>
	/// Verifies that a host registered from a configuration section resolves a registry that holds the 25 base keys.
	/// </summary>
	[Fact]
	public void AddNetTillerWithDefaultDrivers_WithASection_ResolvesARegistryWithTheTwentyFiveBaseKeys()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton(Config(("Edge:Net:Port", "2222")));

		// Act
		_ = services.AddNetTillerWithDefaultDrivers("Edge:Net");
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.Equal(_baseKeys, registry.DeviceTypes);
	}

	/// <summary>
	/// Verifies that the options come from the section that was named, and not from the usual <c>NetTiller</c> section that holds another value.
	/// </summary>
	[Fact]
	public void AddNetTillerWithDefaultDrivers_WithASection_ReadsTheOptionsFromThatSection()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton(Config(("Edge:Net:SessionCloseTimeout", "00:00:42"), ("NetTiller:SessionCloseTimeout", "00:00:07")));

		// Act
		_ = services.AddNetTillerWithDefaultDrivers("Edge:Net");
		using ServiceProvider provider = services.BuildServiceProvider();
		NetTillerOptions options = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(42), options.SessionCloseTimeout);
	}

	/// <summary>
	/// Verifies that a service key makes the registration the keyed one: the builder carries the key, the options of that name are bound from the section, and the client is registered under the key.
	/// </summary>
	[Fact]
	public void AddNetTillerWithDefaultDrivers_WithAServiceKey_RegistersTheKeyedDomainFromTheSection()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton(Config(("Edge:Net:Lab:SessionCloseTimeout", "00:00:42")));

		// Act
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers("Edge:Net:Lab", "lab");
		using ServiceProvider provider = services.BuildServiceProvider();
		NetTillerOptions options = provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get("lab");

		// Assert
		Assert.Equal("lab", builder.Name);
		Assert.Equal(TimeSpan.FromSeconds(42), options.SessionCloseTimeout);
		Assert.Contains(services, static descriptor => descriptor.ServiceType == typeof(INetTillerClient) && descriptor.IsKeyedService && Equals(descriptor.ServiceKey, "lab"));
	}

	/// <summary>
	/// Verifies that a blank section name is refused the way the section overload of <c>AddNetTiller</c> refuses it, naming the parameter.
	/// </summary>
	[Fact]
	public void AddNetTillerWithDefaultDrivers_WithABlankSectionName_ThrowsNamingTheParameter()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => services.AddNetTillerWithDefaultDrivers(" "));

		// Assert
		Assert.Equal("configurationSectionName", exception.ParamName);
	}

	/// <summary>
	/// Verifies that invalid options in the section fail the start of a Generic Host when start-up validation is requested, listing every problem, as they do for <c>AddNetTiller</c>.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task AddNetTillerWithDefaultDrivers_WithValidateOnStartAndAnInvalidSection_FailsHostStart()
	{
		// Arrange
		using IHost host = HostWith(
			static services => services.AddNetTillerWithDefaultDrivers("Edge:Net", validateOptionsOnStart: true).UseSshLikeProtocol(),
			("Edge:Net:Port", "0"),
			("Edge:Net:MaxConcurrentSessionsPerDevice", "0")).Build();

		// Act
		OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(Ct));

		// Assert
		Assert.Equal(2, exception.Failures.Count());
	}

	/// <summary>
	/// Verifies that without start-up validation the host starts, and the error surfaces when the options are first used, as it does for <c>AddNetTiller</c>.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task AddNetTillerWithDefaultDrivers_WithoutValidateOnStartAndAnInvalidSection_StartsTheHostAndFailsOnFirstUse()
	{
		// Arrange
		using IHost host = HostWith(
			static services => services.AddNetTillerWithDefaultDrivers("Edge:Net").UseSshLikeProtocol(),
			("Edge:Net:Port", "0")).Build();

		// Act
		await host.StartAsync(Ct);

		// Assert
		Assert.Throws<OptionsValidationException>(host.Services.GetRequiredService<INetTillerClient>);
		await host.StopAsync(Ct);
	}
}
