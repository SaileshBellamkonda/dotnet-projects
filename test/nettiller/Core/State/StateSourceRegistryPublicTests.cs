// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The tests cover the experimental state-source seam.

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// Tests of the public face of <see cref="StateSourceRegistry"/>: the type is public with an internal constructor, a host resolves it from the container, the preference key trims a transport suffix, and the order of the sources
/// across two packages is the order the packages added them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StateSourceRegistryPublicTests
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
	private sealed class GnmiSource : IStateSource
	{
		public string Name => "gnmi";
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class SecondCliSource : IStateSource
	{
		public string Name => "CLI";
	}

	// The verbs of the first package: two sources and a preference list for junos.
	private static INetTillerBuilder AddFirst(INetTillerBuilder builder) => builder.ConfigureState(static state => state.AddStateSource<SnmpSource>().AddStateSource<CliSource>().UpdateStateSourceOrder("junos", "snmp", "cli"));

	// The verbs of the second package: three sources, one of which shares a name with a source of the first, and another preference list for junos.
	private static INetTillerBuilder AddSecond(INetTillerBuilder builder) =>
		builder.ConfigureState(static state => state.AddStateSource<GnmiSource>().AddStateSource<SecondCliSource>().AddStateSource<NetconfSource>().UpdateStateSourceOrder("junos", "gnmi", "netconf"));

	private static string[] NamesOf(IReadOnlyList<IStateSource> sources) => [.. sources.Select(static source => source.Name)];

	private static StateSourceRegistry RegistryOf(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<StateSourceRegistry>();
	}

	#region Public surface

	/// <summary>
	/// Verifies that the registry is a public sealed class of the state namespace, exported from the assembly, with an internal constructor and the two documented members.
	/// </summary>
	[Fact]
	public void Registry_IsAPublicSealedClass_WithAnInternalConstructor()
	{
		// Arrange
		Type type = typeof(StateSourceRegistry);

		// Act
		bool exported = typeof(NetTillerClient).Assembly.GetExportedTypes().Contains(type);
		string[] members = [.. type.GetMembers(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly).Where(static member => member is not ConstructorInfo).Select(static member => member.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.True(type.IsPublic);
		Assert.True(type.IsSealed);
		Assert.True(exported);
		Assert.Equal("GoldBull.NetTiller.Core.State", type.Namespace);
		Assert.Empty(type.GetConstructors(BindingFlags.Instance | BindingFlags.Public));
		Assert.Equal(["All", "For", "get_All"], members);
	}

	/// <summary>
	/// Verifies that a host resolves the registry from the container as a singleton after a package registered sources.
	/// </summary>
	[Fact]
	public void Registry_ResolvedFromTheContainer_IsOneSingletonThatListsTheRegisteredSources()
	{
		// Arrange
		ServiceCollection services = new();
		_ = AddFirst(services.AddNetTillerWithDefaultDrivers());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		StateSourceRegistry first = provider.GetRequiredService<StateSourceRegistry>();
		StateSourceRegistry second = provider.GetRequiredService<StateSourceRegistry>();

		// Assert
		Assert.Same(first, second);
		Assert.Equal(["snmp", "cli"], NamesOf(first.All));
	}

	#endregion

	#region Preference key

	/// <summary>
	/// Verifies that a lookup finds the list set for the device type, whatever the case and the spaces around it.
	/// </summary>
	/// <param name="deviceType">The device type as the caller spells it.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("CISCO_IOS")]
	[InlineData("  cisco_ios  ")]
	public void For_ADeviceType_FindsTheListSetForIt(string deviceType)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<CliSource>().AddStateSource<NetconfSource>().UpdateStateSourceOrder("cisco_ios", "netconf"));

		// Act
		IReadOnlyList<IStateSource> sources = RegistryOf(services).For(deviceType);

		// Assert
		Assert.Equal(["netconf"], NamesOf(sources));
	}

	/// <summary>
	/// Verifies that a list set for one key applies to that key only: another key, an alias of the platform included, keeps the list set for it.
	/// </summary>
	[Fact]
	public void For_AListSetForOneKey_AppliesToThatKeyOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<CliSource>().AddStateSource<NetconfSource>().UpdateStateSourceOrder("cisco_ios", "cli").UpdateStateSourceOrder("cisco_xe", "netconf"));
		StateSourceRegistry registry = RegistryOf(services);

		// Act
		string[] alias = NamesOf(registry.For("cisco_xe"));
		string[] platform = NamesOf(registry.For("cisco_ios"));
		string[] suffixed = NamesOf(registry.For("cisco_ios_ssh"));

		// Assert
		Assert.Equal(["netconf"], alias);
		Assert.Equal(["cli"], platform);
		Assert.Equal(["cli", "netconf"], suffixed);
	}

	/// <summary>
	/// Verifies that a list set for the name that carries a protocol suffix does not apply to the platform name: the platform without a list of its own tries every source.
	/// </summary>
	[Fact]
	public void For_AListSetForANameWithAProtocolSuffix_DoesNotApplyToThePlatformName()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<CliSource>().AddStateSource<NetconfSource>().UpdateStateSourceOrder("cisco_ios_ssh", "netconf"));

		// Act
		IReadOnlyList<IStateSource> sources = RegistryOf(services).For("cisco_ios");

		// Assert
		Assert.Equal(["cli", "netconf"], NamesOf(sources));
	}

	/// <summary>
	/// Verifies that the suffix of a custom transport is not cut, so such a device type is found by its exact key only.
	/// </summary>
	[Fact]
	public void For_TheSuffixOfACustomTransport_IsNotCut()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<CliSource>().AddStateSource<NetconfSource>().UpdateStateSourceOrder("acme_os", "cli").UpdateStateSourceOrder("acme_os_acme-link", "netconf"));
		StateSourceRegistry registry = RegistryOf(services);

		// Act
		string[] custom = NamesOf(registry.For("acme_os_acme-link"));
		string[] otherCustom = NamesOf(registry.For("acme_os_other-link"));

		// Assert
		Assert.Equal(["netconf"], custom);
		Assert.Equal(["cli", "netconf"], otherCustom);
	}

	/// <summary>
	/// Verifies that a device type for which no list is set gets every source.
	/// </summary>
	[Fact]
	public void For_ADeviceTypeWithoutAnyList_ReturnsEverySource()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<CliSource>().AddStateSource<NetconfSource>().UpdateStateSourceOrder("junos", "netconf"));

		// Act
		IReadOnlyList<IStateSource> sources = RegistryOf(services).For("linux");

		// Assert
		Assert.Equal(["cli", "netconf"], NamesOf(sources));
	}

	/// <summary>
	/// Verifies that an alias is not expanded: a list set for the name of a platform does not apply to the alias of the platform.
	/// </summary>
	[Fact]
	public void For_AnAlias_IsNotExpandedToItsPlatform()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(static state => state.AddStateSource<CliSource>().AddStateSource<NetconfSource>().UpdateStateSourceOrder("cisco_ios", "netconf"));

		// Act
		IReadOnlyList<IStateSource> sources = RegistryOf(services).For("cisco_xe");

		// Assert
		Assert.Equal(["cli", "netconf"], NamesOf(sources));
	}

	#endregion

	#region Two packages

	/// <summary>
	/// Verifies that the sources of two packages are listed in the order the packages added them, one source per name.
	/// </summary>
	[Fact]
	public void All_AcrossTwoPackages_IsInTheOrderThePackagesAddedThem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = AddSecond(AddFirst(services.AddNetTillerWithDefaultDrivers()));

		// Act
		IReadOnlyList<IStateSource> sources = RegistryOf(services).All;

		// Assert
		Assert.Equal(["snmp", "cli", "gnmi", "netconf"], NamesOf(sources));
		_ = Assert.IsType<CliSource>(sources[1]);
	}

	/// <summary>
	/// Verifies that adding the same two packages in the other order gives the other order, and that the source of the package added first is the one used when two share a name.
	/// </summary>
	[Fact]
	public void All_WithThePackagesInTheOtherOrder_IsInThatOrder_AndTheFirstSourceOfANameWins()
	{
		// Arrange
		ServiceCollection services = new();
		_ = AddFirst(AddSecond(services.AddNetTillerWithDefaultDrivers()));

		// Act
		IReadOnlyList<IStateSource> sources = RegistryOf(services).All;

		// Assert
		Assert.Equal(["gnmi", "CLI", "netconf", "snmp"], NamesOf(sources));
		_ = Assert.IsType<SecondCliSource>(sources[1]);
	}

	/// <summary>
	/// Verifies that the list of the package added later replaces the list of the earlier one for the same device type.
	/// </summary>
	[Fact]
	public void For_TheListOfTheLaterPackage_ReplacesTheListOfTheEarlierOne()
	{
		// Arrange
		ServiceCollection services = new();
		_ = AddSecond(AddFirst(services.AddNetTillerWithDefaultDrivers()));

		// Act
		IReadOnlyList<IStateSource> sources = RegistryOf(services).For("junos");

		// Assert
		Assert.Equal(["gnmi", "netconf"], NamesOf(sources));
	}

	/// <summary>
	/// Verifies that a list the host sets after the packages overrides the lists of both.
	/// </summary>
	[Fact]
	public void For_AListTheHostSetsAfterThePackages_Wins()
	{
		// Arrange
		ServiceCollection services = new();
		_ = AddSecond(AddFirst(services.AddNetTillerWithDefaultDrivers())).ConfigureState(static state => state.UpdateStateSourceOrder("junos", "cli", "snmp"));

		// Act
		IReadOnlyList<IStateSource> sources = RegistryOf(services).For("junos");

		// Assert
		Assert.Equal(["cli", "snmp"], NamesOf(sources));
	}

	#endregion
}
