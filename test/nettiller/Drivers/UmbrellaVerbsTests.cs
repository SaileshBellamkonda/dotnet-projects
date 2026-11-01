// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers;

/// <summary>
/// Tests of the verbs of the umbrella package on the drivers scope: the verb that adds the default drivers calls the verb of each vendor package that the umbrella references, the verb that removes them calls the remove verb of each, the verb that
/// adds the Linux drivers adds the drivers of the Linux package, of the Frr package and of the Vyos package, and every verb returns the builder it was called on and checks its argument first.
/// </summary>
/// <remarks>
/// <para>
/// The model that the drivers scope keeps is internal to NetTiller.Core, so the tests read the effect through two public surfaces. A recording builder shows which calls a verb makes on the scope it receives, in which order, and with which owner and key. Two containers
/// that a host builds with <c>AddNetTiller</c>, one with a verb applied through <c>ConfigureDrivers</c> and one with an empty callback there, show the difference in the driver registry (the keys and the type of the driver behind each key) and in the feature log.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UmbrellaVerbsTests
{
	private const string MIKROTIK_KEY = "mikrotik_routeros";

	private const string MIKROTIK_OWNER = "GoldBull.NetTiller.Drivers.MikroTik";

	private const string NOKIA_KEY = "nokia_srl";

	private const string NOKIA_OWNER = "GoldBull.NetTiller.Drivers.Nokia";

	private const string PALOALTO_KEY = "paloalto_panos";

	private const string PALOALTO_OWNER = "GoldBull.NetTiller.Drivers.PaloAlto";

	private const string JUNIPER_KEY = "juniper_junos";

	private const string JUNIPER_ALIAS = "juniper";

	private const string JUNIPER_OWNER = "GoldBull.NetTiller.Drivers.Juniper";

	private const string FORTINET_KEY = "fortinet";

	private const string FORTINET_OWNER = "GoldBull.NetTiller.Drivers.Fortinet";

	private const string HUAWEI_KEY = "huawei";

	private const string HUAWEI_ALIAS = "huawei_vrp";

	private const string HUAWEI_VRPV8_KEY = "huawei_vrpv8";

	private const string FRR_KEY = "frr";

	private const string FRR_OWNER = "GoldBull.NetTiller.Drivers.Frr";

	private const string LINUX_KEY = "linux";

	private const string LINUX_OWNER = "GoldBull.NetTiller.Drivers.Linux";

	private const string VYOS_KEY = "vyos";

	private const string VYATTA_VYOS_ALIAS = "vyatta_vyos";

	private const string BROCADE_VYOS_ALIAS = "brocade_vyos";

	private const string VYOS_OWNER = "GoldBull.NetTiller.Drivers.Vyos";

	private const string ARISTA_KEY = "arista_eos";

	private const string ARISTA_OWNER = "GoldBull.NetTiller.Drivers.Arista";

	// The owner and the key that the command set of the file transfer to a Linux host is recorded under: the verb that adds a command set is a verb of the core, so the record names the core as its owner.
	private const string CORE_OWNER = "GoldBull.NetTiller.Core";

	private const string LINUX_COMMAND_SET_KEY = "command-set.linux";

	private const string CISCO_IOS_KEY = "cisco_ios";

	private const string CISCO_XE_ALIAS = "cisco_xe";

	private const string CISCO_WLC_ALIAS = "cisco_ioswlc";

	private const string CISCO_XR_KEY = "cisco_xr";

	private const string CISCO_NXOS_KEY = "cisco_nxos";

	private const string CISCO_ASA_KEY = "cisco_asa";

	private const string CISCO_OWNER = "GoldBull.NetTiller.Drivers.Cisco";

	// The key that the command set of the file transfer to a Cisco IOS host is recorded under: the verb that adds a command set is a verb of the core, so the record names the core as its owner, as the record of the Linux command set does.
	private const string CISCO_COMMAND_SET_KEY = "command-set.cisco_ios";

	private static readonly string[] _ciscoKeys = [CISCO_IOS_KEY, CISCO_XE_ALIAS, CISCO_WLC_ALIAS, CISCO_XR_KEY, CISCO_NXOS_KEY, CISCO_ASA_KEY];

	private static readonly string[] _ciscoDriverKeys = [CISCO_IOS_KEY, CISCO_XR_KEY, CISCO_NXOS_KEY, CISCO_ASA_KEY];

	/// <summary>
	/// Verifies that the verb that adds the default drivers adds the driver of each vendor package under the owner of that package and nothing else, in the order of the packages (MikroTik, Nokia, PaloAlto, Juniper, Fortinet, then the Linux driver, the Frr driver and the Vyos driver, then the Arista driver, and then the four Cisco drivers, IOS, IOS XR, NX-OS and the ASA), reads the service collection of the scope as the calls below show, once to put the
	/// configuration rules of the MikroTik driver in force, once for those of the Juniper driver, once for those of the Fortinet driver, (the Nokia and PaloAlto drivers have none), twice for the command set of the file transfer that the Linux driver names (the Linux driver and the Frr driver have no configuration rule), once after the Vyos driver, for the two switches that give its aliases the config family of every family, once after the Arista driver, for its three configuration rules, three times for the IOS driver (twice for the command set of its file transfer, once for the rules and the switches of its family) and once for each of the other three Cisco drivers, reads the name of the scope four times, twice for each of the two command sets, and returns the builder it was called on.
	/// </summary>
	[Fact]
	public void AddDefaultDrivers_OnABuilder_AddsTheDriverOfEachVendorPackageAndReturnsTheSameBuilder()
	{
		// Arrange
		RecordingDriversBuilder builder = new();

		// Act
		IDriversBuilder returned = builder.AddDefaultDrivers();

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal([nameof(IDriversBuilder.Add), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Add), nameof(IDriversBuilder.Add), nameof(IDriversBuilder.Add), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Add), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Add), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Name), nameof(IDriversBuilder.Name), nameof(IDriversBuilder.Add), nameof(IDriversBuilder.Add), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Add), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Add), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Name), nameof(IDriversBuilder.Name), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Add), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Add), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Add), nameof(IDriversBuilder.Services)], builder.Calls);
		Assert.Equal(13, builder.Added.Count);
		Assert.Equal(MIKROTIK_OWNER, builder.Added[0].Owner);
		Assert.Equal(MIKROTIK_KEY, builder.Added[0].Driver.Platform.Name);
		Assert.Equal("MikroTik", builder.Added[0].Driver.Group);
		Assert.Equal(NOKIA_OWNER, builder.Added[1].Owner);
		Assert.Equal(NOKIA_KEY, builder.Added[1].Driver.Platform.Name);
		Assert.Equal("Nokia", builder.Added[1].Driver.Group);
		Assert.Equal(PALOALTO_OWNER, builder.Added[2].Owner);
		Assert.Equal(PALOALTO_KEY, builder.Added[2].Driver.Platform.Name);
		Assert.Equal("PaloAlto", builder.Added[2].Driver.Group);
		Assert.Equal(JUNIPER_OWNER, builder.Added[3].Owner);
		Assert.Equal(JUNIPER_KEY, builder.Added[3].Driver.Platform.Name);
		Assert.Equal("Juniper", builder.Added[3].Driver.Group);
		Assert.Equal(FORTINET_OWNER, builder.Added[4].Owner);
		Assert.Equal(FORTINET_KEY, builder.Added[4].Driver.Platform.Name);
		Assert.Equal("Fortinet", builder.Added[4].Driver.Group);
		Assert.Equal(LINUX_OWNER, builder.Added[5].Owner);
		Assert.Equal(LINUX_KEY, builder.Added[5].Driver.Platform.Name);
		Assert.Equal("Linux", builder.Added[5].Driver.Group);
		Assert.Equal(FRR_OWNER, builder.Added[6].Owner);
		Assert.Equal(FRR_KEY, builder.Added[6].Driver.Platform.Name);
		Assert.Equal("Frr", builder.Added[6].Driver.Group);
		Assert.Equal(VYOS_OWNER, builder.Added[7].Owner);
		Assert.Equal(VYOS_KEY, builder.Added[7].Driver.Platform.Name);
		Assert.Equal("Vyos", builder.Added[7].Driver.Group);
		Assert.Equal(ARISTA_OWNER, builder.Added[8].Owner);
		Assert.Equal(ARISTA_KEY, builder.Added[8].Driver.Platform.Name);
		Assert.Equal("Arista", builder.Added[8].Driver.Group);
		Assert.Equal(CISCO_OWNER, builder.Added[9].Owner);
		Assert.Equal(CISCO_IOS_KEY, builder.Added[9].Driver.Platform.Name);
		Assert.Equal("Cisco", builder.Added[9].Driver.Group);
		Assert.Equal(CISCO_OWNER, builder.Added[10].Owner);
		Assert.Equal(CISCO_XR_KEY, builder.Added[10].Driver.Platform.Name);
		Assert.Equal("Cisco", builder.Added[10].Driver.Group);
		Assert.Equal(CISCO_OWNER, builder.Added[11].Owner);
		Assert.Equal(CISCO_NXOS_KEY, builder.Added[11].Driver.Platform.Name);
		Assert.Equal("Cisco", builder.Added[11].Driver.Group);
		Assert.Equal(CISCO_OWNER, builder.Added[12].Owner);
		Assert.Equal(CISCO_ASA_KEY, builder.Added[12].Driver.Platform.Name);
		Assert.Equal("Cisco", builder.Added[12].Driver.Group);
	}

	/// <summary>
	/// Verifies that the verb that removes the default drivers removes the driver of each vendor package under the owner of that package and nothing else, in the order of the packages, reads the service collection of the scope to take the configuration
	/// rules of the MikroTik driver out, then those of the Juniper driver, then those of the Fortinet driver, then the Linux driver, the Frr driver and the Vyos driver, which have no rule to take out (the two switches of the Vyos aliases stay in force) and so make no read of their own, then, after the Arista driver, the three rules of the Arista driver, and then, after each of the four Cisco drivers, the rules of its family (the switches of the device type names stay in force), and returns the builder it was called on.
	/// </summary>
	[Fact]
	public void RemoveDefaultDrivers_OnABuilder_RemovesTheDriverOfEachVendorPackageAndReturnsTheSameBuilder()
	{
		// Arrange
		RecordingDriversBuilder builder = new();

		// Act
		IDriversBuilder returned = builder.RemoveDefaultDrivers();

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal([nameof(IDriversBuilder.Remove), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Remove), nameof(IDriversBuilder.Remove), nameof(IDriversBuilder.Remove), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Remove), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Remove), nameof(IDriversBuilder.Remove), nameof(IDriversBuilder.Remove), nameof(IDriversBuilder.Remove), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Remove), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Remove), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Remove), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Remove), nameof(IDriversBuilder.Services)], builder.Calls);
		Assert.Equal([(MIKROTIK_OWNER, MIKROTIK_KEY), (NOKIA_OWNER, NOKIA_KEY), (PALOALTO_OWNER, PALOALTO_KEY), (JUNIPER_OWNER, JUNIPER_KEY), (FORTINET_OWNER, FORTINET_KEY), (LINUX_OWNER, LINUX_KEY), (FRR_OWNER, FRR_KEY), (VYOS_OWNER, VYOS_KEY), (ARISTA_OWNER, ARISTA_KEY), (CISCO_OWNER, CISCO_IOS_KEY), (CISCO_OWNER, CISCO_XR_KEY), (CISCO_OWNER, CISCO_NXOS_KEY), (CISCO_OWNER, CISCO_ASA_KEY)], builder.Removed);
	}

	/// <summary>
	/// Verifies that the verb that adds the Linux drivers adds the Linux driver under the owner of its package, in the group Linux, reads the service collection of the scope twice and the name of the scope twice to put the command set of the file transfer in force (the services once to find the model that holds the set and once to record it; the name once for the record and once to judge whether the record applies to every credential domain; the platform has no
	/// configuration rule), then adds the Frr driver under the owner of its package, in the group Frr, with no further read of the scope, then adds the Vyos driver under the owner of its package, in the group Vyos, and reads the service collection once more for the two switches of its aliases, and returns the builder it was called on.
	/// </summary>
	[Fact]
	public void AddLinuxDrivers_OnABuilder_AddsTheLinuxFrrAndVyosDriversAndReturnsTheSameBuilder()
	{
		// Arrange
		RecordingDriversBuilder builder = new();

		// Act
		IDriversBuilder returned = builder.AddLinuxDrivers();

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal([nameof(IDriversBuilder.Add), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Services), nameof(IDriversBuilder.Name), nameof(IDriversBuilder.Name), nameof(IDriversBuilder.Add), nameof(IDriversBuilder.Add), nameof(IDriversBuilder.Services)], builder.Calls);
		Assert.Equal(3, builder.Added.Count);
		Assert.Equal(LINUX_OWNER, builder.Added[0].Owner);
		Assert.Equal(LINUX_KEY, builder.Added[0].Driver.Platform.Name);
		Assert.Equal("Linux", builder.Added[0].Driver.Group);
		Assert.Equal(FRR_OWNER, builder.Added[1].Owner);
		Assert.Equal(FRR_KEY, builder.Added[1].Driver.Platform.Name);
		Assert.Equal("Frr", builder.Added[1].Driver.Group);
		Assert.Equal(VYOS_OWNER, builder.Added[2].Owner);
		Assert.Equal(VYOS_KEY, builder.Added[2].Driver.Platform.Name);
		Assert.Equal("Vyos", builder.Added[2].Driver.Group);
	}

	/// <summary>
	/// Verifies that a host that calls no driver verb holds the built-in drivers of the core and no vendor driver, so that the comparisons of the hosts below are comparisons of real registries and the vendor drivers come from the verb only.
	/// </summary>
	[Fact]
	public void TheHostWithoutTheVerbs_HoldsTheBuiltInDriversAndNoVendorDriver()
	{
		// Act
		HostView plain = BuildHost(null);

		// Assert
		Assert.Contains("generic", plain.DeviceTypes);
		Assert.DoesNotContain(LINUX_KEY, plain.DeviceTypes);
		Assert.DoesNotContain("LinuxDriver", plain.DriverTypes.Select(static type => type.Name));
		Assert.DoesNotContain(FRR_KEY, plain.DeviceTypes);
		Assert.DoesNotContain("FrrDriver", plain.DriverTypes.Select(static type => type.Name));
		Assert.DoesNotContain(VYOS_KEY, plain.DeviceTypes);
		Assert.DoesNotContain(VYATTA_VYOS_ALIAS, plain.DeviceTypes);
		Assert.DoesNotContain(BROCADE_VYOS_ALIAS, plain.DeviceTypes);
		Assert.DoesNotContain("VyosDriver", plain.DriverTypes.Select(static type => type.Name));
		Assert.DoesNotContain(MIKROTIK_KEY, plain.DeviceTypes);
		Assert.DoesNotContain(NOKIA_KEY, plain.DeviceTypes);
		Assert.DoesNotContain(PALOALTO_KEY, plain.DeviceTypes);
		Assert.DoesNotContain(JUNIPER_KEY, plain.DeviceTypes);
		Assert.DoesNotContain(JUNIPER_ALIAS, plain.DeviceTypes);
		Assert.DoesNotContain(FORTINET_KEY, plain.DeviceTypes);
		Assert.DoesNotContain(HUAWEI_KEY, plain.DeviceTypes);
		Assert.DoesNotContain(HUAWEI_ALIAS, plain.DeviceTypes);
		Assert.DoesNotContain(HUAWEI_VRPV8_KEY, plain.DeviceTypes);
		Assert.DoesNotContain(ARISTA_KEY, plain.DeviceTypes);
		Assert.All(_ciscoKeys, key => Assert.DoesNotContain(key, plain.DeviceTypes));
		Assert.Equal(3, plain.DeviceTypes.Count);
		Assert.NotEmpty(plain.History);
	}

	/// <summary>
	/// Verifies that the verb that adds the default drivers adds the keys of the vendor packages to the registry of a host, the key of the MikroTik platform, the key of the Nokia platform, the key of the PaloAlto platform, the key of the Juniper platform with its alias, the key of the Fortinet platform, the key of the Linux platform, the key of the FRRouting platform, the key of the VyOS platform with its two aliases, the key of the Arista platform and the keys of the four Cisco platforms (IOS with its two aliases, IOS XR, NX-OS and the ASA), 21 keys in all on a host that had 3, with the driver of the package behind each, and leaves the driver behind every
	/// other key as it was.
	/// </summary>
	[Fact]
	public void AddDefaultDrivers_OnAHost_AddsTheVendorKeysAndChangesNoOtherDriver()
	{
		// Arrange
		HostView plain = BuildHost(null);

		// Act
		HostView withDefaults = BuildHost(static drivers => drivers.AddDefaultDrivers());

		// Assert
		Assert.Equal([.. plain.DeviceTypes.Concat([MIKROTIK_KEY, NOKIA_KEY, PALOALTO_KEY, JUNIPER_KEY, JUNIPER_ALIAS, FORTINET_KEY, LINUX_KEY, FRR_KEY, VYOS_KEY, VYATTA_VYOS_ALIAS, BROCADE_VYOS_ALIAS, ARISTA_KEY, .. _ciscoKeys]).Order(StringComparer.Ordinal)], withDefaults.DeviceTypes);
		Assert.Equal(3, plain.DeviceTypes.Count);
		Assert.Equal(21, withDefaults.DeviceTypes.Count);
		foreach (string key in plain.DeviceTypes)
		{
			Assert.Equal(plain.DriverTypes[plain.DeviceTypes.ToList().IndexOf(key)], withDefaults.DriverTypes[withDefaults.DeviceTypes.ToList().IndexOf(key)]);
		}

		Type mikroTik = withDefaults.DriverTypes[withDefaults.DeviceTypes.ToList().IndexOf(MIKROTIK_KEY)];
		Assert.Equal("MikroTikDriver", mikroTik.Name);
		Assert.Equal(MIKROTIK_OWNER, mikroTik.Assembly.GetName().Name);
		Type nokia = withDefaults.DriverTypes[withDefaults.DeviceTypes.ToList().IndexOf(NOKIA_KEY)];
		Assert.Equal("NokiaSrlDriver", nokia.Name);
		Assert.Equal(NOKIA_OWNER, nokia.Assembly.GetName().Name);
		Type paloAlto = withDefaults.DriverTypes[withDefaults.DeviceTypes.ToList().IndexOf(PALOALTO_KEY)];
		Assert.Equal("PaloAltoPanosDriver", paloAlto.Name);
		Assert.Equal(PALOALTO_OWNER, paloAlto.Assembly.GetName().Name);
		Type juniper = withDefaults.DriverTypes[withDefaults.DeviceTypes.ToList().IndexOf(JUNIPER_KEY)];
		Assert.Equal("JuniperJunosDriver", juniper.Name);
		Assert.Equal(JUNIPER_OWNER, juniper.Assembly.GetName().Name);
		Assert.Equal(juniper, withDefaults.DriverTypes[withDefaults.DeviceTypes.ToList().IndexOf(JUNIPER_ALIAS)]);
		Type fortinet = withDefaults.DriverTypes[withDefaults.DeviceTypes.ToList().IndexOf(FORTINET_KEY)];
		Assert.Equal("FortinetDriver", fortinet.Name);
		Assert.Equal(FORTINET_OWNER, fortinet.Assembly.GetName().Name);
		Type linux = withDefaults.DriverTypes[withDefaults.DeviceTypes.ToList().IndexOf(LINUX_KEY)];
		Assert.Equal("LinuxDriver", linux.Name);
		Assert.Equal(LINUX_OWNER, linux.Assembly.GetName().Name);
		Type frr = withDefaults.DriverTypes[withDefaults.DeviceTypes.ToList().IndexOf(FRR_KEY)];
		Assert.Equal("FrrDriver", frr.Name);
		Assert.Equal(FRR_OWNER, frr.Assembly.GetName().Name);
		Type vyos = withDefaults.DriverTypes[withDefaults.DeviceTypes.ToList().IndexOf(VYOS_KEY)];
		Assert.Equal("VyosDriver", vyos.Name);
		Assert.Equal(VYOS_OWNER, vyos.Assembly.GetName().Name);
		Assert.Equal(vyos, withDefaults.DriverTypes[withDefaults.DeviceTypes.ToList().IndexOf(VYATTA_VYOS_ALIAS)]);
		Assert.Equal(vyos, withDefaults.DriverTypes[withDefaults.DeviceTypes.ToList().IndexOf(BROCADE_VYOS_ALIAS)]);
		Type arista = withDefaults.DriverTypes[withDefaults.DeviceTypes.ToList().IndexOf(ARISTA_KEY)];
		Assert.Equal("AristaDriver", arista.Name);
		Assert.Equal(ARISTA_OWNER, arista.Assembly.GetName().Name);
		Type ciscoIos = withDefaults.DriverTypes[withDefaults.DeviceTypes.ToList().IndexOf(CISCO_IOS_KEY)];
		Assert.Equal("CiscoIosDriver", ciscoIos.Name);
		Assert.Equal(CISCO_OWNER, ciscoIos.Assembly.GetName().Name);
		Assert.Equal(ciscoIos, withDefaults.DriverTypes[withDefaults.DeviceTypes.ToList().IndexOf(CISCO_XE_ALIAS)]);
		Assert.Equal(ciscoIos, withDefaults.DriverTypes[withDefaults.DeviceTypes.ToList().IndexOf(CISCO_WLC_ALIAS)]);
		Type ciscoXr = withDefaults.DriverTypes[withDefaults.DeviceTypes.ToList().IndexOf(CISCO_XR_KEY)];
		Assert.Equal("CiscoXrDriver", ciscoXr.Name);
		Assert.Equal(CISCO_OWNER, ciscoXr.Assembly.GetName().Name);
		Type ciscoNxos = withDefaults.DriverTypes[withDefaults.DeviceTypes.ToList().IndexOf(CISCO_NXOS_KEY)];
		Assert.Equal("CiscoNxosDriver", ciscoNxos.Name);
		Assert.Equal(CISCO_OWNER, ciscoNxos.Assembly.GetName().Name);
		Type ciscoAsa = withDefaults.DriverTypes[withDefaults.DeviceTypes.ToList().IndexOf(CISCO_ASA_KEY)];
		Assert.Equal("CiscoAsaDriver", ciscoAsa.Name);
		Assert.Equal(CISCO_OWNER, ciscoAsa.Assembly.GetName().Name);
	}

	/// <summary>
	/// Verifies what the verb that adds the default drivers writes to the feature log of a host: the records of the host without it, then the record of the MikroTik driver under the owner of its package, then the records of the two configuration rules, then the record of
	/// the Nokia driver, the record of the PaloAlto driver, the record of the Juniper driver, the records of the two configuration rules of the Juniper driver, the record of the Fortinet driver, the records of the two configuration rules of the Fortinet driver, the record of the Huawei VRP driver, the records of the two configuration rules of the Huawei drivers and the record of the Huawei VRPv8 driver (which puts the same rules in force again and so writes no record of a rule), the record of the Linux driver and the record of the command set of the file transfer to a Linux host (the first under the owner of the package, the second under the core, whose verb adds a command set) the record of the Frr driver, and the record of the Vyos driver under the owner of its package followed by the records of the two switches of its aliases (one record for the driver, whatever the number of its keys; the records of the switches under the core, whose verb puts them in force), the record of the Arista driver and the records of the three configuration rules of the Arista driver, and then the 24 records of the Cisco drivers: the IOS driver, the record of the command set of its file transfer (under the core, whose verb adds a command set), the records of its two prefix switches and six rules, the IOS XR driver and its three rules, the NX-OS driver and its four rules, and the ASA driver, its switch for the FTD and its three rules, each driver under the owner of its package, and no finding.
	/// </summary>
	[Fact]
	public void AddDefaultDrivers_OnAHost_WritesTheDriverRecordAndTheRuleRecordsAfterTheOthers()
	{
		// Arrange
		HostView plain = BuildHost(null);

		// Act
		HostView withDefaults = BuildHost(static drivers => drivers.AddDefaultDrivers());

		// Assert
		Assert.Equal(plain.History, withDefaults.History.Take(plain.History.Count));
		FeatureRecord[] added = [.. withDefaults.History.Skip(plain.History.Count)];
		Assert.Equal(45, added.Length);
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, MIKROTIK_KEY, FeatureAction.Added, FeatureScope.Container, null, MIKROTIK_OWNER), added[0]);
		Assert.All(added.Skip(1).Take(2), static record => Assert.Equal(FeatureSeams.CONFIG_RULE, record.Seam));
		Assert.All(added.Skip(1).Take(2), static record => Assert.Equal(FeatureAction.Added, record.Action));
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, NOKIA_KEY, FeatureAction.Added, FeatureScope.Container, null, NOKIA_OWNER), added[3]);
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, PALOALTO_KEY, FeatureAction.Added, FeatureScope.Container, null, PALOALTO_OWNER), added[4]);
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, JUNIPER_KEY, FeatureAction.Added, FeatureScope.Container, null, JUNIPER_OWNER), added[5]);
		Assert.All(added.Skip(6).Take(2), static record => Assert.Equal(FeatureSeams.CONFIG_RULE, record.Seam));
		Assert.All(added.Skip(6).Take(2), static record => Assert.Equal(FeatureAction.Added, record.Action));
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, FORTINET_KEY, FeatureAction.Added, FeatureScope.Container, null, FORTINET_OWNER), added[8]);
		Assert.All(added.Skip(9).Take(2), static record => Assert.Equal(FeatureSeams.CONFIG_RULE, record.Seam));
		Assert.All(added.Skip(9).Take(2), static record => Assert.Equal(FeatureAction.Added, record.Action));
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, LINUX_KEY, FeatureAction.Added, FeatureScope.Container, null, LINUX_OWNER), added[11]);
		Assert.Equal(new FeatureRecord(FeatureSeams.PLATFORM_DATA, LINUX_COMMAND_SET_KEY, FeatureAction.Added, FeatureScope.Container, null, CORE_OWNER), added[12]);
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, FRR_KEY, FeatureAction.Added, FeatureScope.Container, null, FRR_OWNER), added[13]);
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, VYOS_KEY, FeatureAction.Added, FeatureScope.Container, null, VYOS_OWNER), added[14]);
		Assert.All(added.Skip(15).Take(2), static record => Assert.Equal(FeatureSeams.CONFIG_RULE, record.Seam));
		Assert.All(added.Skip(15).Take(2), static record => Assert.Equal(FeatureAction.Added, record.Action));
		Assert.All(added.Skip(15).Take(2), static record => Assert.Equal(CORE_OWNER, record.Owner));
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, ARISTA_KEY, FeatureAction.Added, FeatureScope.Container, null, ARISTA_OWNER), added[17]);
		Assert.All(added.Skip(18).Take(3), static record => Assert.Equal(FeatureSeams.CONFIG_RULE, record.Seam));
		Assert.All(added.Skip(18).Take(3), static record => Assert.Equal(FeatureAction.Added, record.Action));
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, CISCO_IOS_KEY, FeatureAction.Added, FeatureScope.Container, null, CISCO_OWNER), added[21]);
		Assert.Equal(new FeatureRecord(FeatureSeams.PLATFORM_DATA, CISCO_COMMAND_SET_KEY, FeatureAction.Added, FeatureScope.Container, null, CORE_OWNER), added[22]);
		Assert.All(added.Skip(23).Take(8), static record => Assert.Equal(FeatureSeams.CONFIG_RULE, record.Seam));
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, CISCO_XR_KEY, FeatureAction.Added, FeatureScope.Container, null, CISCO_OWNER), added[31]);
		Assert.All(added.Skip(32).Take(3), static record => Assert.Equal(FeatureSeams.CONFIG_RULE, record.Seam));
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, CISCO_NXOS_KEY, FeatureAction.Added, FeatureScope.Container, null, CISCO_OWNER), added[35]);
		Assert.All(added.Skip(36).Take(4), static record => Assert.Equal(FeatureSeams.CONFIG_RULE, record.Seam));
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, CISCO_ASA_KEY, FeatureAction.Added, FeatureScope.Container, null, CISCO_OWNER), added[40]);
		Assert.All(added.Skip(41), static record => Assert.Equal(FeatureSeams.CONFIG_RULE, record.Seam));
		Assert.All(added.Skip(21), static record => Assert.Equal(FeatureAction.Added, record.Action));
		Assert.Equal(plain.Findings, withDefaults.Findings);
	}

	/// <summary>
	/// Verifies that the verb that adds the default drivers, called twice on a host, leaves the registry and the feature log as one call leaves them, and writes no finding: a second call is the same driver again.
	/// </summary>
	[Fact]
	public void AddDefaultDrivers_CalledTwiceOnAHost_ChangesNothingTheSecondTime()
	{
		// Arrange
		HostView once = BuildHost(static drivers => drivers.AddDefaultDrivers());

		// Act
		HostView twice = BuildHost(static drivers => drivers.AddDefaultDrivers().AddDefaultDrivers());

		// Assert
		Assert.Equal(once.DeviceTypes, twice.DeviceTypes);
		Assert.Equal(once.DriverTypes, twice.DriverTypes);
		Assert.Equal(once.History, twice.History);
		Assert.Equal(once.Findings, twice.Findings);
	}

	/// <summary>
	/// Verifies that the verb that removes the default drivers takes the driver of each vendor package out of a host that added the default drivers, so that the registry has the keys and the drivers of a host that never had them.
	/// </summary>
	[Fact]
	public void RemoveDefaultDrivers_OnAHostThatAddedThem_LeavesTheKeysAndTheDriversOfAHostWithoutThem()
	{
		// Arrange
		HostView plain = BuildHost(null);

		// Act
		HostView removed = BuildHost(static drivers => drivers.AddDefaultDrivers().RemoveDefaultDrivers());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.Equal(plain.DriverTypes, removed.DriverTypes);
		Assert.Contains(removed.History, static record => record.Key == MIKROTIK_KEY && record.Action == FeatureAction.Removed && record.Owner == MIKROTIK_OWNER);
		Assert.Contains(removed.History, static record => record.Key == NOKIA_KEY && record.Action == FeatureAction.Removed && record.Owner == NOKIA_OWNER);
		Assert.Contains(removed.History, static record => record.Key == PALOALTO_KEY && record.Action == FeatureAction.Removed && record.Owner == PALOALTO_OWNER);
		Assert.Contains(removed.History, static record => record.Key == JUNIPER_KEY && record.Action == FeatureAction.Removed && record.Owner == JUNIPER_OWNER);
		Assert.Contains(removed.History, static record => record.Key == FORTINET_KEY && record.Action == FeatureAction.Removed && record.Owner == FORTINET_OWNER);
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == LINUX_KEY && record.Action == FeatureAction.Removed && record.Owner == LINUX_OWNER);
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.PLATFORM_DATA && record.Key == LINUX_COMMAND_SET_KEY && record.Action == FeatureAction.Removed && record.Owner == LINUX_OWNER);
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == FRR_KEY && record.Action == FeatureAction.Removed && record.Owner == FRR_OWNER);
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == VYOS_KEY && record.Action == FeatureAction.Removed && record.Owner == VYOS_OWNER);
		Assert.Contains(removed.History, static record => record.Key == ARISTA_KEY && record.Action == FeatureAction.Removed && record.Owner == ARISTA_OWNER);
		Assert.All(_ciscoDriverKeys, key => Assert.Contains(removed.History, record => record.Seam == FeatureSeams.DRIVER && record.Key == key && record.Action == FeatureAction.Removed && record.Owner == CISCO_OWNER));
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.PLATFORM_DATA && record.Key == CISCO_COMMAND_SET_KEY && record.Action == FeatureAction.Removed && record.Owner == CISCO_OWNER);

		// The switches that the add put in force stay in force, those for the aliases of Vyos, those for the prefixes of the Cisco IOS names and the one for the name of the FTD: the rules scope has no verb that takes a switch out, so the removals counted here are the rules of the other vendors only.
		Assert.Equal(25, removed.History.Count(static record => record.Seam == FeatureSeams.CONFIG_RULE && record.Action == FeatureAction.Removed));
	}

	/// <summary>
	/// Verifies that the verb that removes the default drivers on a host that does not hold them changes no key and records information, never a problem: one finding for each vendor driver (thirteen, the Linux driver, the Frr driver, the Vyos driver, the Arista driver and the four Cisco drivers included) and one for each of the two configuration rules of the MikroTik driver, of the two of the Juniper driver, of the two of the Fortinet driver, of the three of the Arista driver and of the 16 of the Cisco drivers, and the generic driver, which is protected, is not touched.
	/// </summary>
	[Fact]
	public void RemoveDefaultDrivers_OnAHostWithoutThem_ChangesNoKeyAndRecordsInformation()
	{
		// Arrange
		HostView plain = BuildHost(null);

		// Act
		HostView removed = BuildHost(static drivers => drivers.RemoveDefaultDrivers());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.Equal(plain.DriverTypes, removed.DriverTypes);
		FeatureFinding[] added = [.. removed.Findings.Except(plain.Findings)];
		Assert.Equal(38, added.Length);
		Assert.All(added, static finding => Assert.Equal(FeatureSeverity.Information, finding.Severity));
		Assert.Equal([ARISTA_KEY, CISCO_ASA_KEY, CISCO_IOS_KEY, CISCO_NXOS_KEY, CISCO_XR_KEY, FORTINET_KEY, FRR_KEY, JUNIPER_KEY, LINUX_KEY, MIKROTIK_KEY, NOKIA_KEY, PALOALTO_KEY, VYOS_KEY], [.. added.Where(static finding => finding.Seam == FeatureSeams.DRIVER).Select(static finding => finding.Key).Order(StringComparer.Ordinal)]);
		Assert.Equal(25, added.Count(static finding => finding.Seam == FeatureSeams.CONFIG_RULE));
		Assert.Contains("generic", removed.DeviceTypes);
	}

	/// <summary>
	/// Verifies that the verb that adds the Linux drivers adds the key of the Linux platform, the key of the FRRouting platform and the key of the VyOS platform with its two aliases to the registry of a host, with the driver of the Linux package behind the first, the driver of the Frr package behind the second and the driver of the Vyos package behind the three others, and leaves the driver behind every other key as it was.
	/// </summary>
	[Fact]
	public void AddLinuxDrivers_OnAHost_AddsTheLinuxFrrAndVyosKeysAndChangesNoOtherDriver()
	{
		// Arrange
		HostView plain = BuildHost(static _ => { });

		// Act
		HostView withVerb = BuildHost(static drivers => drivers.AddLinuxDrivers());

		// Assert
		Assert.Equal([.. plain.DeviceTypes.Concat([LINUX_KEY, FRR_KEY, VYOS_KEY, VYATTA_VYOS_ALIAS, BROCADE_VYOS_ALIAS]).Order(StringComparer.Ordinal)], withVerb.DeviceTypes);
		foreach (string key in plain.DeviceTypes)
		{
			Assert.Equal(plain.DriverTypes[plain.DeviceTypes.ToList().IndexOf(key)], withVerb.DriverTypes[withVerb.DeviceTypes.ToList().IndexOf(key)]);
		}

		Type linux = withVerb.DriverTypes[withVerb.DeviceTypes.ToList().IndexOf(LINUX_KEY)];
		Assert.Equal("LinuxDriver", linux.Name);
		Assert.Equal(LINUX_OWNER, linux.Assembly.GetName().Name);
		Type frr = withVerb.DriverTypes[withVerb.DeviceTypes.ToList().IndexOf(FRR_KEY)];
		Assert.Equal("FrrDriver", frr.Name);
		Assert.Equal(FRR_OWNER, frr.Assembly.GetName().Name);
		Type vyos = withVerb.DriverTypes[withVerb.DeviceTypes.ToList().IndexOf(VYOS_KEY)];
		Assert.Equal("VyosDriver", vyos.Name);
		Assert.Equal(VYOS_OWNER, vyos.Assembly.GetName().Name);
		Assert.Equal(vyos, withVerb.DriverTypes[withVerb.DeviceTypes.ToList().IndexOf(VYATTA_VYOS_ALIAS)]);
		Assert.Equal(vyos, withVerb.DriverTypes[withVerb.DeviceTypes.ToList().IndexOf(BROCADE_VYOS_ALIAS)]);
	}

	/// <summary>
	/// Verifies what the verb that adds the Linux drivers writes to the feature log of a host: the records of the host without it, then the record of the Linux driver under the owner of its package, the record of the command set of the file transfer to a Linux host under the core, the record of the Frr driver under the owner of its package, the record of the Vyos driver under the owner of its package and the records of the two switches of its aliases under the core, and no finding.
	/// </summary>
	[Fact]
	public void AddLinuxDrivers_OnAHost_WritesTheDriverRecordAndTheCommandSetRecordAfterTheOthers()
	{
		// Arrange
		HostView plain = BuildHost(static _ => { });

		// Act
		HostView withVerb = BuildHost(static drivers => drivers.AddLinuxDrivers());

		// Assert
		Assert.Equal(plain.History, withVerb.History.Take(plain.History.Count));
		FeatureRecord[] added = [.. withVerb.History.Skip(plain.History.Count)];
		Assert.Equal(6, added.Length);
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, LINUX_KEY, FeatureAction.Added, FeatureScope.Container, null, LINUX_OWNER), added[0]);
		Assert.Equal(new FeatureRecord(FeatureSeams.PLATFORM_DATA, LINUX_COMMAND_SET_KEY, FeatureAction.Added, FeatureScope.Container, null, CORE_OWNER), added[1]);
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, FRR_KEY, FeatureAction.Added, FeatureScope.Container, null, FRR_OWNER), added[2]);
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, VYOS_KEY, FeatureAction.Added, FeatureScope.Container, null, VYOS_OWNER), added[3]);
		Assert.All(added.Skip(4), static record => Assert.Equal(FeatureSeams.CONFIG_RULE, record.Seam));
		Assert.All(added.Skip(4), static record => Assert.Equal(FeatureAction.Added, record.Action));
		Assert.All(added.Skip(4), static record => Assert.Equal(CORE_OWNER, record.Owner));
		Assert.Equal(plain.Findings, withVerb.Findings);
	}

	/// <summary>
	/// Verifies that the verb that adds the Linux drivers, called twice on a host, leaves the registry and the feature log as one call leaves them, and writes no finding: a second call is the same driver again.
	/// </summary>
	[Fact]
	public void AddLinuxDrivers_CalledTwiceOnAHost_ChangesNothingTheSecondTime()
	{
		// Arrange
		HostView once = BuildHost(static drivers => drivers.AddLinuxDrivers());

		// Act
		HostView twice = BuildHost(static drivers => drivers.AddLinuxDrivers().AddLinuxDrivers());

		// Assert
		Assert.Equal(once.DeviceTypes, twice.DeviceTypes);
		Assert.Equal(once.DriverTypes, twice.DriverTypes);
		Assert.Equal(once.History, twice.History);
		Assert.Equal(once.Findings, twice.Findings);
	}

	/// <summary>
	/// Verifies that the verb that adds the Linux drivers followed by the verb that adds the default drivers records the Linux driver, the Frr driver and the Vyos driver once each (and the two switches of the Vyos aliases once each), so the default drivers hold the same drivers as the verb of the Linux drivers adds.
	/// </summary>
	[Fact]
	public void AddLinuxDrivers_FollowedByTheDefaultDrivers_RecordsTheLinuxFrrAndVyosDriversOnce()
	{
		// Arrange
		HostView defaults = BuildHost(static drivers => drivers.AddDefaultDrivers());

		// Act
		HostView both = BuildHost(static drivers => drivers.AddLinuxDrivers().AddDefaultDrivers());

		// Assert
		Assert.Equal(defaults.DeviceTypes, both.DeviceTypes);
		Assert.Equal(defaults.DriverTypes, both.DriverTypes);
		Assert.Single(both.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == LINUX_KEY && record.Action == FeatureAction.Added);
		Assert.Single(both.History, static record => record.Seam == FeatureSeams.PLATFORM_DATA && record.Key == LINUX_COMMAND_SET_KEY && record.Action == FeatureAction.Added);
		Assert.Single(both.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == FRR_KEY && record.Action == FeatureAction.Added);
		Assert.Single(both.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == VYOS_KEY && record.Action == FeatureAction.Added);
		Assert.Equal(defaults.History.Count(static record => record.Seam == FeatureSeams.CONFIG_RULE), both.History.Count(static record => record.Seam == FeatureSeams.CONFIG_RULE));
		Assert.Equal(defaults.Findings, both.Findings);
	}

	/// <summary>
	/// Verifies that the verb that adds the Linux drivers takes no vendor driver other than the Linux driver, the Frr driver and the Vyos driver along: the other vendor keys of the umbrella are not in the registry of the host that called it.
	/// </summary>
	[Fact]
	public void AddLinuxDrivers_OnAHost_AddsNoOtherVendorDriver()
	{
		// Act
		HostView withVerb = BuildHost(static drivers => drivers.AddLinuxDrivers());

		// Assert
		Assert.Contains(LINUX_KEY, withVerb.DeviceTypes);
		Assert.Contains(FRR_KEY, withVerb.DeviceTypes);
		Assert.Contains(VYOS_KEY, withVerb.DeviceTypes);
		Assert.Contains(VYATTA_VYOS_ALIAS, withVerb.DeviceTypes);
		Assert.Contains(BROCADE_VYOS_ALIAS, withVerb.DeviceTypes);
		Assert.DoesNotContain(MIKROTIK_KEY, withVerb.DeviceTypes);
		Assert.DoesNotContain(NOKIA_KEY, withVerb.DeviceTypes);
		Assert.DoesNotContain(PALOALTO_KEY, withVerb.DeviceTypes);
		Assert.DoesNotContain(JUNIPER_KEY, withVerb.DeviceTypes);
		Assert.DoesNotContain(FORTINET_KEY, withVerb.DeviceTypes);
		Assert.DoesNotContain(HUAWEI_KEY, withVerb.DeviceTypes);
		Assert.DoesNotContain(HUAWEI_VRPV8_KEY, withVerb.DeviceTypes);
		Assert.All(_ciscoKeys, key => Assert.DoesNotContain(key, withVerb.DeviceTypes));
	}

	/// <summary>
	/// Verifies that the verb that adds the default drivers checks its argument first and names it.
	/// </summary>
	[Fact]
	public void AddDefaultDrivers_OnANullBuilder_ThrowsAndNamesTheBuilder()
	{
		// Act
		ArgumentNullException error = Assert.Throws<ArgumentNullException>(static () => UmbrellaDriverExtensions.AddDefaultDrivers(null!));

		// Assert
		Assert.Equal("drivers", error.ParamName);
	}

	/// <summary>
	/// Verifies that the verb that removes the default drivers checks its argument first and names it.
	/// </summary>
	[Fact]
	public void RemoveDefaultDrivers_OnANullBuilder_ThrowsAndNamesTheBuilder()
	{
		// Act
		ArgumentNullException error = Assert.Throws<ArgumentNullException>(static () => UmbrellaDriverExtensions.RemoveDefaultDrivers(null!));

		// Assert
		Assert.Equal("drivers", error.ParamName);
	}

	/// <summary>
	/// Verifies that the verb that adds the Linux drivers checks its argument first and names it.
	/// </summary>
	[Fact]
	public void AddLinuxDrivers_OnANullBuilder_ThrowsAndNamesTheBuilder()
	{
		// Act
		ArgumentNullException error = Assert.Throws<ArgumentNullException>(static () => UmbrellaDriverExtensions.AddLinuxDrivers(null!));

		// Assert
		Assert.Equal("drivers", error.ParamName);
	}

	/// <summary>
	/// Verifies that the verb that removes the Linux drivers removes the Linux driver, the Frr driver and the Vyos driver under the owners of their packages and nothing else, in the order in which they are added, and returns the builder it was called on.
	/// </summary>
	[Fact]
	public void RemoveLinuxDrivers_OnABuilder_RemovesTheLinuxFrrAndVyosDriversAndReturnsTheSameBuilder()
	{
		// Arrange
		RecordingDriversBuilder builder = new();

		// Act
		IDriversBuilder returned = builder.RemoveLinuxDrivers();

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal([(LINUX_OWNER, LINUX_KEY), (FRR_OWNER, FRR_KEY), (VYOS_OWNER, VYOS_KEY)], builder.Removed);
		Assert.Empty(builder.Added);
	}

	/// <summary>
	/// Verifies that adding and then removing the Linux drivers leaves the keys and the drivers of a host that never held them.
	/// </summary>
	[Fact]
	public void RemoveLinuxDrivers_OnAHostThatAddedThem_LeavesTheKeysAndTheDriversOfAHostWithoutThem()
	{
		// Arrange
		HostView plain = BuildHost(null);

		// Act
		HostView removed = BuildHost(static drivers => drivers.AddLinuxDrivers().RemoveLinuxDrivers());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.Equal(plain.DriverTypes, removed.DriverTypes);
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == LINUX_KEY && record.Action == FeatureAction.Removed && record.Owner == LINUX_OWNER);
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.PLATFORM_DATA && record.Key == LINUX_COMMAND_SET_KEY && record.Action == FeatureAction.Removed && record.Owner == LINUX_OWNER);
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == FRR_KEY && record.Action == FeatureAction.Removed && record.Owner == FRR_OWNER);
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == VYOS_KEY && record.Action == FeatureAction.Removed && record.Owner == VYOS_OWNER);
	}

	/// <summary>
	/// Verifies that removing the Linux drivers from a host that does not hold them changes no key and records information only.
	/// </summary>
	[Fact]
	public void RemoveLinuxDrivers_OnAHostWithoutThem_ChangesNoKeyAndRecordsInformation()
	{
		// Arrange
		HostView plain = BuildHost(null);

		// Act
		HostView removed = BuildHost(static drivers => drivers.RemoveLinuxDrivers());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.Equal(plain.DriverTypes, removed.DriverTypes);
		FeatureFinding[] added = [.. removed.Findings.Except(plain.Findings)];
		Assert.All(added, static finding => Assert.Equal(FeatureSeverity.Information, finding.Severity));
		Assert.Equal([FRR_KEY, LINUX_KEY, VYOS_KEY], [.. added.Where(static finding => finding.Seam == FeatureSeams.DRIVER).Select(static finding => finding.Key).Order(StringComparer.Ordinal)]);
	}

	/// <summary>
	/// Verifies that the verb that removes the Linux drivers checks its argument first and names it.
	/// </summary>
	[Fact]
	public void RemoveLinuxDrivers_OnANullBuilder_ThrowsAndNamesTheBuilder()
	{
		// Act
		ArgumentNullException error = Assert.Throws<ArgumentNullException>(static () => UmbrellaDriverExtensions.RemoveLinuxDrivers(null!));

		// Assert
		Assert.Equal("drivers", error.ParamName);
	}

	// What a host exposes of its drivers through public members: the device types of the registry in ordinal order, the type of the driver that each one creates, the records of the feature log and its findings.
	private static HostView BuildHost(Action<IDriversBuilder>? configure)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		if (configure is not null)
		{
			_ = builder.ConfigureDrivers(configure);
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		return new HostView(
			[.. registry.DeviceTypes],
			[.. registry.DeviceTypes.Select(deviceType => registry.Resolve(deviceType).GetType())],
			[.. catalog.History],
			[.. catalog.Findings]);
	}

	private sealed record HostView(IReadOnlyList<string> DeviceTypes, IReadOnlyList<Type> DriverTypes, IReadOnlyList<FeatureRecord> History, IReadOnlyList<FeatureFinding> Findings);

	// A builder that records the name of every member that is used on it, and the arguments of the calls that change the scope, and changes nothing, so a verb that touches the scope it receives, even to read a property, leaves a trace.
	private sealed class RecordingDriversBuilder : IDriversBuilder
	{
		private readonly ServiceCollection _services = new();

		public List<string> Calls { get; } = [];

		public List<(string Owner, DriverDefinition Driver)> Added { get; } = [];

		public List<(string Owner, string DeviceType)> Removed { get; } = [];

		public IServiceCollection Services
		{
			get
			{
				Calls.Add(nameof(Services));
				return _services;
			}
		}

		public string? Name
		{
			get
			{
				Calls.Add(nameof(Name));
				return null;
			}
		}

		public IDriversBuilder Add(string owner, DriverDefinition driver)
		{
			Calls.Add(nameof(Add));
			Added.Add((owner, driver));
			return this;
		}

		public IDriversBuilder Remove(string owner, string deviceType)
		{
			Calls.Add(nameof(Remove));
			Removed.Add((owner, deviceType));
			return this;
		}

		public IDriversBuilder RemoveGroup(string owner, string group)
		{
			Calls.Add(nameof(RemoveGroup));
			return this;
		}

		public IDriversBuilder Update(string owner, string deviceType, Func<DriverDefinition, DriverDefinition> change)
		{
			Calls.Add(nameof(Update));
			return this;
		}
	}
}
