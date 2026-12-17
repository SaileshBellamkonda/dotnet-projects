// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The tests cover the experimental state-source seam.

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// Tests of the state source seam: registration order, the preference list of a platform as data, and what is skipped.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StateSourceRegistryTests
{
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class CliSource : IStateSource
	{
		public string Name => "cli";
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class NetconfSource : IStateSource
	{
		public string Name => "netconf";
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class SnmpSource : IStateSource
	{
		public string Name => "snmp";
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class AnotherCliSource : IStateSource
	{
		public string Name => "CLI";
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class BadNameSource : IStateSource
	{
		public string Name => "not valid";
	}

	private static StateSourceRegistry RegistryOf(ServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<StateSourceRegistry>();
	}

	private static string[] NamesOf(IReadOnlyList<IStateSource> sources) => [.. sources.Select(static source => source.Name)];

	/// <summary>
	/// Verifies that a platform without a preference list gets every registered source, in the order they were registered.
	/// </summary>
	[Fact]
	public void For_WithoutAPreferenceList_ReturnsEverySourceInRegistrationOrder()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<SnmpSource>().AddStateSource<CliSource>().AddStateSource<NetconfSource>());

		// Act
		IReadOnlyList<IStateSource> sources = RegistryOf(services).For("cisco_ios");

		// Assert
		Assert.Equal(["snmp", "cli", "netconf"], NamesOf(sources));
	}

	/// <summary>
	/// Verifies that the preference list decides the order, not the order of registration.
	/// </summary>
	[Fact]
	public void For_WithAPreferenceList_ReturnsTheNamedSourcesInTheOrderOfTheList()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<SnmpSource>().AddStateSource<CliSource>().AddStateSource<NetconfSource>().UpdateStateSourceOrder("junos", "netconf", "cli"));

		// Act
		IReadOnlyList<IStateSource> sources = RegistryOf(services).For("junos");

		// Assert
		Assert.Equal(["netconf", "cli"], NamesOf(sources));
	}

	/// <summary>
	/// Verifies that the list belongs to one device type: the others are not touched.
	/// </summary>
	[Fact]
	public void For_AnotherDeviceType_IgnoresTheListOfThisOne()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<CliSource>().AddStateSource<NetconfSource>().UpdateStateSourceOrder("junos", "netconf"));

		// Act
		IReadOnlyList<IStateSource> other = RegistryOf(services).For("linux");

		// Assert
		Assert.Equal(["cli", "netconf"], NamesOf(other));
	}

	/// <summary>
	/// Verifies that device types are compared ignoring case and ignoring the spaces around them.
	/// </summary>
	/// <param name="deviceType">The device type as the caller spells it.</param>
	[Theory]
	[InlineData("JUNOS")]
	[InlineData("Junos")]
	[InlineData(" junos ")]
	public void For_TheDeviceTypeIgnoresCaseAndOuterSpaces(string deviceType)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<CliSource>().AddStateSource<NetconfSource>().UpdateStateSourceOrder("junos", "netconf"));

		// Act
		IReadOnlyList<IStateSource> sources = RegistryOf(services).For(deviceType);

		// Assert
		Assert.Equal(["netconf"], NamesOf(sources));
	}

	/// <summary>
	/// Verifies that a name in the list that no source answers to is skipped, which lets a preference name a source of a package that is not installed.
	/// </summary>
	[Fact]
	public void For_AListThatNamesAnUnregisteredSource_SkipsIt()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<CliSource>().UpdateStateSourceOrder("junos", "gnmi", "cli", "netconf"));

		// Act
		IReadOnlyList<IStateSource> sources = RegistryOf(services).For("junos");

		// Assert
		Assert.Equal(["cli"], NamesOf(sources));
	}

	/// <summary>
	/// Verifies that an explicit list that names no registered source gives nothing, not "everything": the list is the decision of the host.
	/// </summary>
	[Fact]
	public void For_AListThatNamesNoRegisteredSource_ReturnsNothing()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<CliSource>().UpdateStateSourceOrder("junos", "gnmi"));

		// Act
		IReadOnlyList<IStateSource> sources = RegistryOf(services).For("junos");

		// Assert
		Assert.Empty(sources);
	}

	/// <summary>
	/// Verifies that a name that appears twice in a list selects its source once.
	/// </summary>
	[Fact]
	public void For_AListThatRepeatsAName_SelectsTheSourceOnce()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<CliSource>().UpdateStateSourceOrder("junos", "cli", "CLI"));

		// Act
		IReadOnlyList<IStateSource> sources = RegistryOf(services).For("junos");

		// Assert
		Assert.Equal(["cli"], NamesOf(sources));
	}

	/// <summary>
	/// Verifies that the last list set for a device type replaces the earlier one, so a host overrides what a package set.
	/// </summary>
	[Fact]
	public void UpdateStateSourceOrder_TheLastListForADeviceTypeWins()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<CliSource>().AddStateSource<NetconfSource>().UpdateStateSourceOrder("junos", "cli").UpdateStateSourceOrder("junos", "netconf"));

		// Act
		IReadOnlyList<IStateSource> sources = RegistryOf(services).For("junos");

		// Assert
		Assert.Equal(["netconf"], NamesOf(sources));
	}

	/// <summary>
	/// Verifies that when two sources share a name, ignoring case, the one registered first is the source of that name.
	/// </summary>
	[Fact]
	public void For_TwoSourcesWithOneName_UsesTheOneRegisteredFirst()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<CliSource>().AddStateSource<AnotherCliSource>());

		// Act
		IReadOnlyList<IStateSource> sources = RegistryOf(services).For("linux");

		// Assert
		IStateSource only = Assert.Single(sources);
		_ = Assert.IsType<CliSource>(only);
	}

	/// <summary>
	/// Verifies that registering the same source twice, from the same or another credential domain, registers it once.
	/// </summary>
	[Fact]
	public void AddStateSource_Again_RegistersItOnce()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<CliSource>().AddStateSource<CliSource>());
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureState(static state => state.AddStateSource<CliSource>());

		// Act
		IReadOnlyList<IStateSource> sources = RegistryOf(services).All;

		// Assert
		_ = Assert.Single(sources);
	}

	/// <summary>
	/// Verifies that the sources and the lists are shared by every credential domain: one registry serves the container.
	/// </summary>
	[Fact]
	public void Registry_IsOneSingleton_ForEveryCredentialDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<CliSource>());
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureState(static state => state.UpdateStateSourceOrder("junos", "cli"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		StateSourceRegistry first = provider.GetRequiredService<StateSourceRegistry>();
		StateSourceRegistry second = provider.GetRequiredService<StateSourceRegistry>();

		// Assert
		Assert.Same(first, second);
		Assert.Equal(["cli"], NamesOf(first.For("junos")));
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(StateSourcePreferences));
	}

	/// <summary>
	/// Verifies that sources and a preference list registered through the builder in one chain are all in the registry.
	/// </summary>
	[Fact]
	public void AddStateSource_WithAPreferenceList_RegistersSourcesAndTheList()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<NetconfSource>().AddStateSource<CliSource>().UpdateStateSourceOrder("junos", "netconf", "cli"));

		// Act
		StateSourceRegistry registry = RegistryOf(services);

		// Assert
		Assert.Equal(["netconf", "cli"], NamesOf(registry.For("junos")));
		Assert.Equal(["netconf", "cli"], NamesOf(registry.For("linux")));
	}

	/// <summary>
	/// Verifies that a source whose name cannot be used fails the registry with fixed text instead of being skipped in silence.
	/// </summary>
	[Fact]
	public void Registry_WithASourceOfAnInvalidName_FailsWithFixedText()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<BadNameSource>());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(provider.GetRequiredService<StateSourceRegistry>);

		// Assert
		Assert.Equal("A registered state source has a name that is not valid. A name has 1 to 64 letters, digits, dots, hyphens or underscores.", failure.Message);
	}

	/// <summary>
	/// Verifies that the arguments of the registration are checked and that a message never quotes a name.
	/// </summary>
	[Fact]
	public void UpdateStateSourceOrder_RefusesBadArguments()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act
		ArgumentException badName = Assert.Throws<ArgumentException>(() => builder.ConfigureState(static state => state.UpdateStateSourceOrder("junos", "ok", "no way")));

		// Assert
		_ = Assert.Throws<ArgumentNullException>(static () => NetTillerStateBuilderExtensions.UpdateStateSourceOrder(null!, "junos", "cli"));
		_ = Assert.Throws<ArgumentNullException>(() => builder.ConfigureState(static state => state.UpdateStateSourceOrder("junos", null!)));
		_ = Assert.Throws<ArgumentException>(() => builder.ConfigureState(static state => state.UpdateStateSourceOrder(" ", "cli")));
		_ = Assert.Throws<ArgumentException>(() => builder.ConfigureState(static state => state.UpdateStateSourceOrder("junos")));
		Assert.DoesNotContain("no way", badName.Message, StringComparison.Ordinal);
		_ = Assert.Throws<ArgumentNullException>(static () => NetTillerStateBuilderExtensions.AddStateSource<CliSource>(null!));
	}

	/// <summary>
	/// Verifies that the registry refuses a null device type.
	/// </summary>
	[Fact]
	public void For_RefusesANullDeviceType()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<CliSource>());

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => RegistryOf(services).For(null!));
	}
}
