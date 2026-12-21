// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests the registry of every driver that the test kit hands to the tests (<see cref="AllDrivers.Registry"/>) and the registration of a test host that starts from the same drivers
/// (<see cref="TestRegistries.AddNetTillerWithDefaultDrivers"/>): both hold the 25 base keys, which this class writes down as a literal and never reads from a registry.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AllDriversRegistryTests
{
	// The 16 names of the platforms and the 8 aliases, each with whether the platform accepts a login dialog in the session (a Telnet-like protocol) besides a login in the transport (an SSH-like protocol),
	// written down here so that a key that goes missing from the registry (or arrives in it) and a platform that changes the sessions it accepts make a test fail.
	private static readonly (string Key, bool AcceptsDialog)[] _registeredKeys =
	[
		("arista_eos", true),
		("brocade_vyos", false),
		("cisco_asa", false),
		("cisco_ios", true),
		("cisco_ioswlc", true),
		("cisco_nxos", true),
		("cisco_xe", true),
		("cisco_xr", true),
		("endpoint_only", false),
		("fortinet", false),
		("frr", false),
		("generic", true),
		("generic_termserver", true),
		("huawei", true),
		("huawei_vrp", true),
		("huawei_vrpv8", false),
		("juniper", true),
		("juniper_junos", true),
		("linux", false),
		("mikrotik_routeros", false),
		("nokia_srl", false),
		("paloalto_panos", true),
		("terminal_server", true),
		("vyatta_vyos", false),
		("vyos", false),
	];

	/// <summary>Gets the 25 base keys, one row per key.</summary>
	/// <value>The key, and whether the platform it names accepts a login dialog in the session, as they are written down in this class.</value>
	public static TheoryData<string, bool> Keys
	{
		get
		{
			TheoryData<string, bool> rows = new();
			foreach ((string key, bool acceptsDialog) in _registeredKeys)
			{
				rows.Add(key, acceptsDialog);
			}

			return rows;
		}
	}

	/// <summary>
	/// Verifies that the registry of every driver holds exactly the 25 base keys, in ordinal order.
	/// </summary>
	[Fact]
	public void AllDriversRegistry_HoldsExactlyTheTwentyFiveBaseKeys()
	{
		// Arrange
		string[] expected = [.. _registeredKeys.Select(static entry => entry.Key).Order(StringComparer.Ordinal)];

		// Act
		IReadOnlyList<string> keys = AllDrivers.Registry.DeviceTypes;

		// Assert
		Assert.Equal(25, keys.Count);
		Assert.Equal(expected, keys);
	}

	/// <summary>
	/// Verifies that the registry that <see cref="TestRegistries.Build"/> returns for an empty callback holds exactly the 25 base keys, in ordinal order: the helper adds the default drivers of the umbrella itself, so a registry that a test builds from it
	/// holds the driver of every vendor package, and a helper that stopped adding them would hand out 23 keys.
	/// </summary>
	[Fact]
	public void TestRegistriesBuild_WithAnEmptyCallback_HoldsExactlyTheTwentyFiveBaseKeys()
	{
		// Arrange
		string[] expected = [.. _registeredKeys.Select(static entry => entry.Key).Order(StringComparer.Ordinal)];

		// Act
		IReadOnlyList<string> keys = TestRegistries.Build(static _ => { }).DeviceTypes;

		// Assert
		Assert.Equal(25, keys.Count);
		Assert.Equal(expected, keys);
	}

	/// <summary>
	/// Verifies that every key of the registry of every driver resolves a driver whose platform accepts the login of an SSH-like transport and accepts the login dialog of a Telnet-like one exactly where the key is written down as accepting it.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="acceptsDialog">Whether the platform of the key accepts a login dialog in the session.</param>
	[Theory]
	[MemberData(nameof(Keys))]
	public void AllDriversRegistry_ResolvesADriverWithATransport_ForEveryKey(string key, bool acceptsDialog)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		_ = registry.Resolve(key);
		bool found = registry.TryGetPlatform(key, out PlatformDescriptor? platform);

		// Assert
		Assert.True(found);
		// The platform of a device without a shell takes no session protocol.
		Assert.Equal(key != "endpoint_only", platform!.AcceptedLogins.Contains(TransportLoginStyle.TransportAuthenticated));
		Assert.Equal(acceptsDialog, platform.AcceptedLogins.Contains(TransportLoginStyle.InBandDialog));
	}

	/// <summary>
	/// Verifies that the registry of every driver is built once: every read returns the same instance.
	/// </summary>
	[Fact]
	public void AllDriversRegistry_ReturnsTheSameInstance_OnEveryRead()
	{
		// Arrange
		DeviceDriverRegistry first = AllDrivers.Registry;

		// Act
		DeviceDriverRegistry second = AllDrivers.Registry;

		// Assert
		Assert.Same(first, second);
	}

	/// <summary>
	/// Verifies that a host registered with the default drivers resolves a registry that holds the 25 base keys.
	/// </summary>
	[Fact]
	public void AddNetTillerWithDefaultDrivers_ResolvesARegistryWithTheTwentyFiveBaseKeys()
	{
		// Arrange
		string[] expected = [.. _registeredKeys.Select(static entry => entry.Key).Order(StringComparer.Ordinal)];
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers();
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.Equal(expected, registry.DeviceTypes);
	}

	/// <summary>
	/// Verifies that the registration of a host with the default drivers applies the options callback to the options of its service key and returns the builder of that key.
	/// </summary>
	[Fact]
	public void AddNetTillerWithDefaultDrivers_AppliesTheOptionsAndTheServiceKey()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(static options => options.SessionCloseTimeout = TimeSpan.FromSeconds(42), serviceKey: "lab");
		using ServiceProvider provider = services.BuildServiceProvider();
		NetTillerOptions options = provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get("lab");

		// Assert
		Assert.Equal("lab", builder.Name);
		Assert.Equal(TimeSpan.FromSeconds(42), options.SessionCloseTimeout);
	}
}
