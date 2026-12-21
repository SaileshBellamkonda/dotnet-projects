// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

public sealed partial class CiscoVerbTests
{
	/// <summary>
	/// Verifies that a host that calls no driver verb holds no Cisco platform under any of the six keys, holds no command set of the IOS file transfer, and holds exactly the keys of the built-in platforms of NetTiller.Core (the generic one and the one without a shell): the Cisco platforms come with the
	/// package of the drivers and with nothing else.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithoutAnyDriverVerb_HoldsNoCiscoPlatformAndOnlyTheBuiltInKeys()
	{
		// Act
		HostView plain = Build(null);

		// Assert
		Assert.Equal(["endpoint_only", "generic", "generic_termserver", "terminal_server"], plain.DeviceTypes);
		Assert.All(_allKeys, key => Assert.Equal(new KeyView(false, null, null, null), plain.Key(key)));
		Assert.All(_allKeys, key => Assert.False(plain.HasPortStateProfile(key)));
		Assert.False(plain.HasCommandSet);
		Assert.Empty(plain.Findings);
	}

	/// <summary>
	/// Verifies that each add verb of a single driver puts the driver of this package in the registry under the keys of its platform and under no other key of the package: the type of the driver is defined in the assembly of this package, the platform is the one the driver
	/// describes whichever key is asked for (an alias gives the platform of its name), and the registry holds the keys of a host without the driver and the keys of the platform.
	/// </summary>
	/// <param name="verb">The name of the add verb.</param>
	/// <param name="keyList">The keys of the platform that the verb adds, separated by commas, in the order of the keys of the registry.</param>
	/// <param name="platformName">The name of the platform.</param>
	/// <param name="typeName">The simple name of the driver type.</param>
	[Theory]
	[InlineData("AddCiscoIosDriver", "cisco_ios,cisco_ioswlc,cisco_xe", "cisco_ios", "CiscoIosDriver")]
	[InlineData("AddCiscoXrDriver", "cisco_xr", "cisco_xr", "CiscoXrDriver")]
	[InlineData("AddCiscoNxosDriver", "cisco_nxos", "cisco_nxos", "CiscoNxosDriver")]
	[InlineData("AddCiscoAsaDriver", "cisco_asa", "cisco_asa", "CiscoAsaDriver")]
	public void TheAddVerbs_OfASingleDriver_ResolveTheDriverUnderItsKeysAndUnderNoOtherKeyOfThePackage(string verb, string keyList, string platformName, string typeName)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(keyList);
		string[] keys = keyList.Split(',');
		HostView plain = Build(null);

		// Act
		HostView host = Build(drivers => AddByName(drivers, verb));

		// Assert
		Assert.Equal(plain.DeviceTypes.Count + keys.Length, host.DeviceTypes.Count);
		Assert.Equal([.. plain.DeviceTypes.Concat(keys).Order(StringComparer.Ordinal)], host.DeviceTypes);
		Assert.Equal(keys, host.CiscoTypes);
		Assert.All(keys, key => Assert.Equal(new KeyView(true, platformName, ASSEMBLY_NAME, typeName), host.Key(key)));
		Assert.All(_allKeys.Except(keys), key => Assert.False(host.Key(key).HasPlatform));
		Assert.All(keys, key => Assert.True(host.HasPortStateProfile(key)));
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that the verb that adds the four drivers puts each of them in the registry under its keys, six keys in all and no other: the three keys of IOS resolve to the driver of IOS, and the keys of IOS XR, NX-OS and the ASA to their own drivers, each with the
	/// name of its platform.
	/// </summary>
	[Fact]
	public void AddCiscoDrivers_OnAHost_ResolvesEachDriverUnderItsKeys()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddCiscoDrivers());

		// Assert
		Assert.Equal(plain.DeviceTypes.Count + 6, host.DeviceTypes.Count);
		Assert.Equal(["cisco_asa", "cisco_ios", "cisco_ioswlc", "cisco_nxos", "cisco_xe", "cisco_xr"], host.CiscoTypes);
		Assert.Equal(new KeyView(true, "cisco_ios", ASSEMBLY_NAME, "CiscoIosDriver"), host.Key(IOS));
		Assert.Equal(new KeyView(true, "cisco_ios", ASSEMBLY_NAME, "CiscoIosDriver"), host.Key(XE));
		Assert.Equal(new KeyView(true, "cisco_ios", ASSEMBLY_NAME, "CiscoIosDriver"), host.Key(WLC));
		Assert.Equal(new KeyView(true, "cisco_xr", ASSEMBLY_NAME, "CiscoXrDriver"), host.Key(XR));
		Assert.Equal(new KeyView(true, "cisco_nxos", ASSEMBLY_NAME, "CiscoNxosDriver"), host.Key(NXOS));
		Assert.Equal(new KeyView(true, "cisco_asa", ASSEMBLY_NAME, "CiscoAsaDriver"), host.Key(ASA));
		Assert.All(_allKeys, key => Assert.True(host.HasPortStateProfile(key)));
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that the keys of the registry are compared without regard to letter case: the spelled key resolves to the driver of its platform, as every key of the registry does.
	/// </summary>
	/// <param name="key">The key as a caller may spell it.</param>
	/// <param name="typeName">The simple name of the driver type that the key resolves to.</param>
	[Theory]
	[InlineData("CISCO_XR", "CiscoXrDriver")]
	[InlineData("Cisco_Asa", "CiscoAsaDriver")]
	[InlineData("CISCO_NXOS", "CiscoNxosDriver")]
	[InlineData("Cisco_IOS", "CiscoIosDriver")]
	[InlineData("CISCO_XE", "CiscoIosDriver")]
	[InlineData("Cisco_IosWlc", "CiscoIosDriver")]
	public void TheKeys_OfTheDrivers_AreComparedWithoutRegardToLetterCase(string key, string typeName)
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddCiscoDrivers());

		// Act
		KeyView view = KeyOf(registry, key);

		// Assert
		Assert.Equal(typeName, view.DriverTypeName);
		Assert.Equal(ASSEMBLY_NAME, view.DriverAssembly);
		Assert.True(view.HasPlatform);
	}

	/// <summary>
	/// Verifies that the registry makes a new driver for every session: the driver of the ASA keeps the state of its preparation and the driver of IOS XR the state of its commit, so two resolutions of a key give two objects of the driver of its platform, and one object is
	/// never shared, whichever key is asked for.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="typeName">The simple name of the driver type that the key resolves to.</param>
	[Theory]
	[InlineData("cisco_ios", "CiscoIosDriver")]
	[InlineData("cisco_xe", "CiscoIosDriver")]
	[InlineData("cisco_ioswlc", "CiscoIosDriver")]
	[InlineData("cisco_xr", "CiscoXrDriver")]
	[InlineData("cisco_nxos", "CiscoNxosDriver")]
	[InlineData("cisco_asa", "CiscoAsaDriver")]
	public void TheDrivers_OnAHost_AreMadeAnewForEveryResolution(string key, string typeName)
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddCiscoDrivers());

		// Act
		DeviceDriver first = registry.Resolve(key);
		DeviceDriver second = registry.Resolve(key);

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal(typeName, first.GetType().Name);
		Assert.Equal(typeName, second.GetType().Name);
	}

	/// <summary>
	/// Verifies which of the drivers can commit a candidate configuration: the driver of IOS XR does, with a candidate that lives as long as the session, and the drivers of IOS, NX-OS and the ASA, whose lines take effect as they are typed, do not.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="supportsCommit">Whether the driver supports a commit.</param>
	[Theory]
	[InlineData("cisco_ios", false)]
	[InlineData("cisco_xe", false)]
	[InlineData("cisco_ioswlc", false)]
	[InlineData("cisco_xr", true)]
	[InlineData("cisco_nxos", false)]
	[InlineData("cisco_asa", false)]
	public void TheDrivers_OnAHost_SupportACommitOnlyForIosXr(string key, bool supportsCommit)
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddCiscoDrivers());

		// Act
		DeviceDriver driver = registry.Resolve(key);

		// Assert
		Assert.Equal(supportsCommit, driver.SupportsCommit);
	}

	/// <summary>
	/// Verifies that each add verb records one Added entry on the driver seam per driver, under the key of the platform and the owner of this package, in the order in which the verb adds them (IOS, IOS XR, NX-OS, the ASA), so the feature log tells which package supplied the
	/// driver; that the alias gets no entry of its own; that the verb of IOS records the command set of the file transfer under the owner of NetTiller.Core and the verb of no other driver does; that the rules and the switches of the config family are recorded as items of the
	/// configuration-rule seam under the owner of NetTiller.Core, each rule once; that they are effective items; and that no finding is written.
	/// </summary>
	/// <param name="verb">The name of the verb.</param>
	/// <param name="driverKeyList">The keys of the Added entries of the driver seam, separated by commas, in the order of the log.</param>
	/// <param name="rules">The number of family rules that the verb puts in force.</param>
	/// <param name="prefixSwitches">The number of switches of a prefix of device type names.</param>
	/// <param name="nameSwitches">The number of switches of a device type name.</param>
	/// <param name="commandSets">The number of command sets of the file transfer.</param>
	[Theory]
	[InlineData("AddCiscoIosDriver", "cisco_ios", 6, 2, 0, 1)]
	[InlineData("AddCiscoXrDriver", "cisco_xr", 3, 0, 0, 0)]
	[InlineData("AddCiscoNxosDriver", "cisco_nxos", 4, 0, 0, 0)]
	[InlineData("AddCiscoAsaDriver", "cisco_asa", 3, 0, 1, 0)]
	[InlineData("AddCiscoDrivers", "cisco_ios,cisco_xr,cisco_nxos,cisco_asa", 16, 2, 1, 1)]
	public void TheAddVerbs_OnAHost_RecordTheDriversTheConfigDataAndTheCommandSet(string verb, string driverKeyList, int rules, int prefixSwitches, int nameSwitches, int commandSets)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(driverKeyList);
		string[] driverKeys = driverKeyList.Split(',');
		HostView plain = Build(null);

		// Act
		HostView host = Build(drivers => AddByName(drivers, verb));
		FeatureRecord[] added = [.. host.History.Where(static record => record.Action == FeatureAction.Added)];

		// Assert
		Assert.DoesNotContain(plain.History, static record => IsFamilyRule(record) || IsPrefixSwitch(record) || IsNameSwitch(record) || IsCommandSet(record));
		FeatureRecord[] driverRecords = [.. added.Where(static record => record.Seam == FeatureSeams.DRIVER)];
		Assert.Equal(driverKeys, driverRecords.Select(static record => record.Key));
		Assert.All(driverRecords, static record =>
		{
			Assert.Equal(ASSEMBLY_NAME, record.Owner);
			Assert.Equal(FeatureScope.Container, record.Scope);
		});
		FeatureRecord[] ruleRecords = [.. added.Where(IsFamilyRule)];
		Assert.Equal(rules, ruleRecords.Length);
		Assert.Equal(rules, ruleRecords.Select(static record => record.Key).Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(prefixSwitches, added.Count(IsPrefixSwitch));
		Assert.Equal(nameSwitches, added.Count(IsNameSwitch));
		Assert.All(added.Where(static record => IsFamilyRule(record) || IsPrefixSwitch(record) || IsNameSwitch(record)), static record =>
		{
			Assert.Equal(CORE_OWNER, record.Owner);
			Assert.Equal(FeatureScope.Container, record.Scope);
		});
		Assert.Equal(commandSets, added.Count(IsCommandSet));
		Assert.All(added.Where(IsCommandSet), static record => Assert.Equal(CORE_OWNER, record.Owner));
		Assert.Equal(rules, host.Effective.Count(IsFamilyRule));
		Assert.Equal(prefixSwitches, host.Effective.Count(IsPrefixSwitch));
		Assert.Equal(nameSwitches, host.Effective.Count(IsNameSwitch));
		Assert.Equal(commandSets, host.Effective.Count(IsCommandSet));
		Assert.Equal(commandSets == 1, host.HasCommandSet);
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that a second call of an add verb changes nothing and says nothing: the definition it adds is the same object every time, the command set is the same instance and the rules and switches are put in force once, so the registry and the feature log are those of
	/// one call, and no finding is written.
	/// </summary>
	/// <param name="verb">The name of the verb.</param>
	[Theory]
	[InlineData("AddCiscoIosDriver")]
	[InlineData("AddCiscoXrDriver")]
	[InlineData("AddCiscoNxosDriver")]
	[InlineData("AddCiscoAsaDriver")]
	[InlineData("AddCiscoDrivers")]
	public void TheAddVerbs_CalledTwice_ChangeNothingTheSecondTimeAndWriteNoFinding(string verb)
	{
		// Arrange
		HostView once = Build(drivers => AddByName(drivers, verb));

		// Act
		HostView twice = Build(drivers => AddByName(AddByName(drivers, verb), verb));

		// Assert
		Assert.Equal(once.DeviceTypes, twice.DeviceTypes);
		Assert.Equal(once.History, twice.History);
		Assert.Equal(once.Effective, twice.Effective);
		Assert.Empty(twice.Findings);
	}

	/// <summary>
	/// Verifies that the verb that adds the four drivers is the four single verbs in the order IOS, IOS XR, NX-OS, the ASA and nothing more: the feature log of the host that called it equals, entry for entry, the log of a host that called the single verbs one after the
	/// other, and the sixteen rules are recorded once each, not once per driver.
	/// </summary>
	[Fact]
	public void AddCiscoDrivers_OnAHost_IsTheFourSingleAddsOneAfterTheOther()
	{
		// Act
		HostView all = Build(static drivers => drivers.AddCiscoDrivers());
		HostView single = Build(static drivers => drivers.AddCiscoIosDriver().AddCiscoXrDriver().AddCiscoNxosDriver().AddCiscoAsaDriver());

		// Assert
		Assert.Equal(single.DeviceTypes, all.DeviceTypes);
		Assert.Equal(single.History, all.History);
		Assert.Equal(single.Effective, all.Effective);
		Assert.Equal(16, all.History.Count(static record => IsFamilyRule(record) && record.Action == FeatureAction.Added));
		Assert.Equal(4, all.History.Count(static record => record.Seam == FeatureSeams.DRIVER && record.Action == FeatureAction.Added));
	}

	/// <summary>
	/// Verifies that the driver of IOS comes with the command set of the file transfer that its description names, as one instance for every host: the command set is registered under the name <c>cisco_ios</c>, no other add verb registers it, and a host without the
	/// verb holds none.
	/// </summary>
	[Fact]
	public void AddCiscoIosDriver_OnTwoHosts_RegistersTheSameCommandSetInstanceAndNoOtherVerbDoes()
	{
		// Arrange
		DeviceDriverRegistry first = RegistryOf(static drivers => drivers.AddCiscoIosDriver());
		DeviceDriverRegistry second = RegistryOf(static drivers => drivers.AddCiscoDrivers());
		DeviceDriverRegistry withoutIos = RegistryOf(static drivers => drivers.AddCiscoXrDriver().AddCiscoNxosDriver().AddCiscoAsaDriver());

		// Act
		bool foundFirst = first.TryGetFileTransferCommandSet("cisco_ios", out FileTransferCommandSet? setOfFirst);
		bool foundSecond = second.TryGetFileTransferCommandSet("cisco_ios", out FileTransferCommandSet? setOfSecond);
		bool foundWithoutIos = withoutIos.TryGetFileTransferCommandSet("cisco_ios", out FileTransferCommandSet? setWithoutIos);

		// Assert
		Assert.True(foundFirst);
		Assert.True(foundSecond);
		Assert.False(foundWithoutIos);
		Assert.Null(setWithoutIos);
		Assert.Equal("CiscoIosFileTransferCommandSet", setOfFirst!.GetType().Name);
		Assert.Equal(ASSEMBLY_NAME, setOfFirst.GetType().Assembly.GetName().Name);
		Assert.Equal("cisco_ios", setOfFirst.Name);
		Assert.Same(setOfFirst, setOfSecond);
	}
}
