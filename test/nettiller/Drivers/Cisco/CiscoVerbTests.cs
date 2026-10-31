// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the verbs of the Cisco package on the drivers scope: what a host holds without them, what the four add verbs put in the registry (the keys <c>cisco_ios</c> with its aliases <c>cisco_xe</c> and <c>cisco_ioswlc</c>, <c>cisco_xr</c>, <c>cisco_nxos</c> and
/// <c>cisco_asa</c>) and in the feature log (the driver, the file-transfer command set of IOS, the rules and the switches of the config family), what the four remove verbs take out again (each withdraws the rules of its own family and leaves the switches), how the
/// verbs that add and remove all four relate to the single verbs, and how the verbs treat a second call, a missing driver, a key that another owner holds and a missing argument.
/// </summary>
/// <remarks>
/// <para>
/// The model that the drivers scope keeps is internal to NetTiller.Core, so the tests read the result through public surfaces only: the driver registry that a host builds with <c>AddNetTiller</c>, and the feature catalog of its container. Every expected key, owner, group,
/// count and text is a literal written out here, so a change of one of them is a deliberate change of a test. The command set of the IOS file transfer is added through the public verb of NetTiller.Core, so the feature log names that package as its owner; the rules and the
/// switches of the config families are recorded under it for the same reason.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoVerbTests
{
	private const string IOS = "cisco_ios";

	private const string XE = "cisco_xe";

	private const string WLC = "cisco_ioswlc";

	private const string XR = "cisco_xr";

	private const string NXOS = "cisco_nxos";

	private const string ASA = "cisco_asa";

	private const string ASSEMBLY_NAME = "GoldBull.NetTiller.Drivers.Cisco";

	private const string GROUP_NAME = "Cisco";

	private const string HOST_OWNER = "Acme.Host";

	private const string CORE_OWNER = "GoldBull.NetTiller.Core";

	private const string PROFILES_OWNER = "GoldBull.NetTiller.Profiles";

	private const string COMMAND_SET_KEY = "command-set.cisco_ios";

	private const string KEY = "lab";

	// The fixed text of the problem that a second owner on one driver key gets, written out here so that a change of the wording is a deliberate change of this test.
	private const string ADDED_TEXT = "The item was added before by another package, so this call changed nothing. Add it from one package only.";

	// The fixed text of the problem that a driver whose platform name or alias is taken by another driver or alias gets.
	private const string NAME_TAKEN_TEXT = "A name of the driver is taken by another driver or by an alias, so the driver was not added.";

	// The fixed text of the problem that a profile added for a platform whose description holds one gets.
	private const string HELD_TEXT = "The description of the platform holds an entry under this key, so this call changed nothing. Update the extension to replace the entry.";

	// The fixed text of the information that the removal of the last driver that names a command set writes about the command set.
	private const string COMMAND_SET_WENT_TEXT = "The file-transfer command set was named only by a driver that was removed, so it was removed with it.";

	private static readonly string[] _allKeys = [IOS, XE, WLC, XR, NXOS, ASA];

	/// <summary>
	/// Verifies that a host that calls no driver verb holds no Cisco platform under any of the six keys, holds no command set of the IOS file transfer, and holds exactly the three keys of the one built-in platform of NetTiller.Core (the generic one): the Cisco platforms come with the
	/// package of the drivers and with nothing else.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithoutAnyDriverVerb_HoldsNoCiscoPlatformAndTheThreeBuiltInKeys()
	{
		// Act
		HostView plain = Build(null);

		// Assert
		Assert.Equal(["generic", "generic_termserver", "terminal_server"], plain.DeviceTypes);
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

	/// <summary>
	/// Verifies that the remove verb of a single driver takes the driver out with its aliases, withdraws the rules of its own family in the same call and leaves the other three drivers, their rules, the switches and, unless it removes IOS, the command set: the registry holds
	/// the keys that are left, each rule of the family was recorded as added and as removed, no other family has a Removed entry, and the removal writes no finding, except for IOS, whose command set goes with the driver and is reported as information under the owner of
	/// NetTiller.Core.
	/// </summary>
	/// <param name="remove">The name of the remove verb.</param>
	/// <param name="platform">The name of the platform whose driver the verb removes: the key of the Removed entry on the driver seam.</param>
	/// <param name="removedKeyList">The keys that leave the registry, separated by commas.</param>
	/// <param name="remainingKeyList">The keys of the package that stay, separated by commas, in the order of the keys of the registry.</param>
	/// <param name="removedRules">The number of rules of the family of the driver.</param>
	/// <param name="remainingRules">The number of rules of the other families.</param>
	/// <param name="commandSetRemoved">Whether the command set goes with the driver.</param>
	[Theory]
	[InlineData("RemoveCiscoIosDriver", "cisco_ios", "cisco_ios,cisco_ioswlc,cisco_xe", "cisco_asa,cisco_nxos,cisco_xr", 6, 10, true)]
	[InlineData("RemoveCiscoXrDriver", "cisco_xr", "cisco_xr", "cisco_asa,cisco_ios,cisco_ioswlc,cisco_nxos,cisco_xe", 3, 13, false)]
	[InlineData("RemoveCiscoNxosDriver", "cisco_nxos", "cisco_nxos", "cisco_asa,cisco_ios,cisco_ioswlc,cisco_xe,cisco_xr", 4, 12, false)]
	[InlineData("RemoveCiscoAsaDriver", "cisco_asa", "cisco_asa", "cisco_ios,cisco_ioswlc,cisco_nxos,cisco_xe,cisco_xr", 3, 13, false)]
	public void TheRemoveVerbs_AfterTheAddOfAllFour_RemoveTheirDriverAndTheRulesOfItsFamilyOnly(string remove, string platform, string removedKeyList, string remainingKeyList, int removedRules, int remainingRules, bool commandSetRemoved)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(removedKeyList);
		ArgumentNullException.ThrowIfNull(remainingKeyList);
		string[] removedKeys = removedKeyList.Split(',');
		string[] remainingKeys = remainingKeyList.Split(',');

		// Act
		HostView removed = Build(drivers => RemoveByName(drivers.AddCiscoDrivers(), remove));

		// Assert
		Assert.Equal(remainingKeys, removed.CiscoTypes);
		Assert.All(removedKeys, key => Assert.False(removed.Key(key).HasPlatform));
		Assert.All(remainingKeys, key => Assert.True(removed.Key(key).HasPlatform));
		Assert.Contains(removed.History, record => record.Seam == FeatureSeams.DRIVER && record.Key == platform && record.Action == FeatureAction.Removed && record.Owner == ASSEMBLY_NAME);
		Assert.Equal(removedRules, removed.History.Count(static record => IsFamilyRule(record) && record.Action == FeatureAction.Removed));
		Assert.Equal(16, removed.History.Count(static record => IsFamilyRule(record) && record.Action == FeatureAction.Added));
		Assert.Equal(remainingRules, removed.Effective.Count(IsFamilyRule));
		Assert.Equal(2, removed.Effective.Count(IsPrefixSwitch));
		Assert.Equal(1, removed.Effective.Count(IsNameSwitch));
		Assert.DoesNotContain(removed.History, static record => (IsPrefixSwitch(record) || IsNameSwitch(record)) && record.Action == FeatureAction.Removed);
		Assert.Equal(!commandSetRemoved, removed.HasCommandSet);
		Assert.Equal(commandSetRemoved, removed.History.Any(static record => IsCommandSet(record) && record.Action == FeatureAction.Removed && record.Owner == ASSEMBLY_NAME));
		Assert.Equal(!commandSetRemoved, removed.Effective.Any(IsCommandSet));
		if (commandSetRemoved)
		{
			FeatureFinding finding = Assert.Single(removed.Findings);
			Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, COMMAND_SET_KEY, null, FeatureSeverity.Information, COMMAND_SET_WENT_TEXT, CORE_OWNER), finding);
		}
		else
		{
			Assert.Empty(removed.Findings);
		}
	}

	/// <summary>
	/// Verifies that a remove verb on the only driver that a host added leaves the registry as without it and takes the rules of its family out, but leaves the switches: a host that added one driver and removed it again holds the keys of a host that never had it, every
	/// rule of the family was recorded as added and as removed, no rule is an effective item, the switches of its family are still effective items that no Removed entry touched, and the command set of IOS is gone.
	/// </summary>
	/// <param name="add">The name of the add verb.</param>
	/// <param name="remove">The name of the remove verb.</param>
	/// <param name="rules">The number of rules of the family.</param>
	/// <param name="prefixSwitches">The number of prefix switches of the family.</param>
	/// <param name="nameSwitches">The number of name switches of the family.</param>
	[Theory]
	[InlineData("AddCiscoIosDriver", "RemoveCiscoIosDriver", 6, 2, 0)]
	[InlineData("AddCiscoXrDriver", "RemoveCiscoXrDriver", 3, 0, 0)]
	[InlineData("AddCiscoNxosDriver", "RemoveCiscoNxosDriver", 4, 0, 0)]
	[InlineData("AddCiscoAsaDriver", "RemoveCiscoAsaDriver", 3, 0, 1)]
	public void TheSingleRemoveVerbs_AfterTheAddOfTheOnlyDriver_LeaveTheRegistryAsWithoutItWithdrawTheRulesAndKeepTheSwitches(string add, string remove, int rules, int prefixSwitches, int nameSwitches)
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(drivers => RemoveByName(AddByName(drivers, add), remove));

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.Equal(rules, removed.History.Count(static record => IsFamilyRule(record) && record.Action == FeatureAction.Added));
		Assert.Equal(rules, removed.History.Count(static record => IsFamilyRule(record) && record.Action == FeatureAction.Removed));
		Assert.DoesNotContain(removed.Effective, IsFamilyRule);
		Assert.Equal(prefixSwitches, removed.Effective.Count(IsPrefixSwitch));
		Assert.Equal(nameSwitches, removed.Effective.Count(IsNameSwitch));
		Assert.DoesNotContain(removed.History, static record => (IsPrefixSwitch(record) || IsNameSwitch(record)) && record.Action == FeatureAction.Removed);
		Assert.False(removed.HasCommandSet);
		Assert.DoesNotContain(removed.Effective, static record => record.Seam == FeatureSeams.DRIVER);
	}

	/// <summary>
	/// Verifies that the verb that removes the four drivers takes all of them out with their keys and the command set of IOS, and withdraws the sixteen rules in the same call: each rule was recorded as added and as removed, none is an effective item, the three switches are
	/// still effective items, and the only finding is the information that the command set went with the driver of IOS.
	/// </summary>
	[Fact]
	public void RemoveCiscoDrivers_AfterTheAdd_LeavesTheRegistryAsWithoutThemAndWithdrawsTheSixteenRules()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(static drivers => drivers.AddCiscoDrivers().RemoveCiscoDrivers());
		FeatureRecord[] rules = [.. removed.History.Where(IsFamilyRule)];

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.All(_allKeys, key => Assert.False(removed.Key(key).HasPlatform));
		Assert.False(removed.HasCommandSet);
		Assert.DoesNotContain(removed.Effective, static record => record.Seam == FeatureSeams.DRIVER);
		Assert.Equal(16, rules.Count(static record => record.Action == FeatureAction.Added));
		Assert.Equal(16, rules.Count(static record => record.Action == FeatureAction.Removed));
		Assert.Equal(16, rules.Select(static record => record.Key).Distinct(StringComparer.Ordinal).Count());
		Assert.DoesNotContain(removed.Effective, IsFamilyRule);
		Assert.Equal(2, removed.Effective.Count(IsPrefixSwitch));
		Assert.Equal(1, removed.Effective.Count(IsNameSwitch));
		FeatureFinding finding = Assert.Single(removed.Findings);
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, COMMAND_SET_KEY, null, FeatureSeverity.Information, COMMAND_SET_WENT_TEXT, CORE_OWNER), finding);
	}

	/// <summary>
	/// Verifies that the verb that removes the four drivers removes them in the order IOS, IOS XR, NX-OS, the ASA: the feature log holds one Removed entry on the driver seam for each, under the owner of this package, in that order.
	/// </summary>
	[Fact]
	public void RemoveCiscoDrivers_AfterTheAdd_RemovesTheDriversInTheOrderOfTheSingleVerbs()
	{
		// Act
		HostView removed = Build(static drivers => drivers.AddCiscoDrivers().RemoveCiscoDrivers());
		FeatureRecord[] driverRecords = [.. removed.History.Where(static record => record.Seam == FeatureSeams.DRIVER && record.Action == FeatureAction.Removed)];

		// Assert
		Assert.Equal(["cisco_ios", "cisco_xr", "cisco_nxos", "cisco_asa"], driverRecords.Select(static record => record.Key));
		Assert.All(driverRecords, static record => Assert.Equal(ASSEMBLY_NAME, record.Owner));
	}

	/// <summary>
	/// Verifies that the verb that removes the four drivers is the four single remove verbs and nothing more: the feature log of the host that called it equals, entry for entry, the log of a host that called the single verbs one after the other.
	/// </summary>
	[Fact]
	public void RemoveCiscoDrivers_AfterTheAdd_IsTheFourSingleRemovesOneAfterTheOther()
	{
		// Act
		HostView all = Build(static drivers => drivers.AddCiscoDrivers().RemoveCiscoDrivers());
		HostView single = Build(static drivers => drivers.AddCiscoDrivers().RemoveCiscoIosDriver().RemoveCiscoXrDriver().RemoveCiscoNxosDriver().RemoveCiscoAsaDriver());

		// Assert
		Assert.Equal(single.DeviceTypes, all.DeviceTypes);
		Assert.Equal(single.History, all.History);
		Assert.Equal(single.Effective, all.Effective);
		Assert.Equal(single.Findings, all.Findings);
	}

	/// <summary>
	/// Verifies that the command set of IOS comes back with the driver: a host that removed IOS and added it again holds the driver under its three keys, the command set, and the rules of its family as effective items again, the switches were never taken out so they
	/// are not recorded again, and the only finding is the information that the removal wrote.
	/// </summary>
	[Fact]
	public void AddCiscoIosDriver_AfterRemoveCiscoIosDriver_PutsTheDriverTheCommandSetAndTheRulesBack()
	{
		// Act
		HostView again = Build(static drivers => drivers.AddCiscoIosDriver().RemoveCiscoIosDriver().AddCiscoIosDriver());

		// Assert
		Assert.Equal(["cisco_ios", "cisco_ioswlc", "cisco_xe"], again.CiscoTypes);
		Assert.True(again.HasCommandSet);
		Assert.Equal(2, again.History.Count(static record => IsCommandSet(record) && record.Action == FeatureAction.Added));
		Assert.Equal(1, again.History.Count(static record => IsCommandSet(record) && record.Action == FeatureAction.Removed));
		Assert.Single(again.Effective, IsCommandSet);
		Assert.Equal(6, again.Effective.Count(IsFamilyRule));
		Assert.Equal(18, again.History.Count(IsFamilyRule));
		Assert.Equal(2, again.History.Count(IsPrefixSwitch));
		Assert.Equal(2, again.Effective.Count(IsPrefixSwitch));
		FeatureFinding finding = Assert.Single(again.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(COMMAND_SET_KEY, finding.Key);
	}

	/// <summary>
	/// Verifies that the rules are put back when a driver is added again after all four were removed: every add verb puts the rules of its family in force on every call, so the registry holds the driver and the rules of its family are effective items again while the rules
	/// of the other families are not.
	/// </summary>
	/// <param name="add">The name of the add verb.</param>
	/// <param name="keyList">The keys of the driver, separated by commas, in the order of the keys of the registry.</param>
	/// <param name="rules">The number of rules of the family.</param>
	[Theory]
	[InlineData("AddCiscoIosDriver", "cisco_ios,cisco_ioswlc,cisco_xe", 6)]
	[InlineData("AddCiscoXrDriver", "cisco_xr", 3)]
	[InlineData("AddCiscoNxosDriver", "cisco_nxos", 4)]
	[InlineData("AddCiscoAsaDriver", "cisco_asa", 3)]
	public void TheAddVerbs_AfterRemoveCiscoDrivers_PutTheRulesOfTheirFamilyBackInForce(string add, string keyList, int rules)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(keyList);
		string[] keys = keyList.Split(',');

		// Act
		HostView again = Build(drivers => AddByName(drivers.AddCiscoDrivers().RemoveCiscoDrivers(), add));

		// Assert
		Assert.Equal(keys, again.CiscoTypes);
		Assert.Equal(rules, again.Effective.Count(IsFamilyRule));
		Assert.Equal(16 + 16 + rules, again.History.Count(IsFamilyRule));
		Assert.Equal(16, again.History.Count(static record => IsFamilyRule(record) && record.Action == FeatureAction.Removed));
	}

	/// <summary>
	/// Verifies that a remove verb on a host that does not hold the driver is information and nothing else: the verb of one driver writes one finding for the driver under the owner of this package and one for each rule of its family that it would have taken out, under the
	/// owner of NetTiller.Core, none of them a problem, and it changes no key and no effective item; the verb that removes all four writes the four findings of the drivers and the sixteen of the rules, and never one about the command set, which it did not try to remove.
	/// </summary>
	/// <param name="remove">The name of the remove verb.</param>
	/// <param name="driverKeyList">The keys of the platforms that the verb names, separated by commas.</param>
	/// <param name="rules">The number of rules that the verb would have taken out.</param>
	[Theory]
	[InlineData("RemoveCiscoIosDriver", "cisco_ios", 6)]
	[InlineData("RemoveCiscoXrDriver", "cisco_xr", 3)]
	[InlineData("RemoveCiscoNxosDriver", "cisco_nxos", 4)]
	[InlineData("RemoveCiscoAsaDriver", "cisco_asa", 3)]
	[InlineData("RemoveCiscoDrivers", "cisco_asa,cisco_ios,cisco_nxos,cisco_xr", 16)]
	public void TheRemoveVerbs_WithoutTheDrivers_AreInformationAboutTheDriversAndTheRulesAndChangeNothing(string remove, string driverKeyList, int rules)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(driverKeyList);
		string[] driverKeys = driverKeyList.Split(',');
		HostView plain = Build(null);

		// Act
		HostView removed = Build(drivers => RemoveByName(drivers, remove));

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.Equal(plain.Effective, removed.Effective);
		Assert.Equal(driverKeys.Length + rules, removed.Findings.Count);
		Assert.All(removed.Findings, static finding => Assert.Equal(FeatureSeverity.Information, finding.Severity));
		Assert.Equal(driverKeys, removed.Findings.Where(static finding => finding.Seam == FeatureSeams.DRIVER).Select(static finding => finding.Key).Order(StringComparer.Ordinal));
		Assert.All(removed.Findings.Where(static finding => finding.Seam == FeatureSeams.DRIVER), static finding => Assert.Equal(ASSEMBLY_NAME, finding.Owner));
		Assert.Equal(rules, removed.Findings.Count(static finding => finding.Seam == FeatureSeams.CONFIG_RULE && finding.Owner == CORE_OWNER));
		Assert.DoesNotContain(removed.Findings, static finding => finding.Key == COMMAND_SET_KEY);
	}

	/// <summary>
	/// Verifies that a call of an add verb from the builder of a credential domain writes one piece of information per driver that the drivers apply to every domain, once, and for IOS one more about the command set, which belongs to the whole container: the rules and the
	/// switches are put in force through the scope of the default domain, so they add no finding of their own. The default builder writes none (see the test of the add record).
	/// </summary>
	/// <param name="verb">The name of the add verb.</param>
	/// <param name="driverKeyList">The keys of the platforms that the verb adds, separated by commas.</param>
	/// <param name="commandSets">The number of command sets that the verb adds.</param>
	[Theory]
	[InlineData("AddCiscoIosDriver", "cisco_ios", 1)]
	[InlineData("AddCiscoXrDriver", "cisco_xr", 0)]
	[InlineData("AddCiscoNxosDriver", "cisco_nxos", 0)]
	[InlineData("AddCiscoAsaDriver", "cisco_asa", 0)]
	[InlineData("AddCiscoDrivers", "cisco_asa,cisco_ios,cisco_nxos,cisco_xr", 1)]
	public void TheAddVerbs_OnAKeyedBuilder_RecordOneInformationPerDriverAndOneForTheCommandSetThatTheyApplyToEveryDomain(string verb, string driverKeyList, int commandSets)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(driverKeyList);
		string[] driverKeys = driverKeyList.Split(',');

		// Act
		HostView keyed = Build(drivers => AddByName(drivers, verb), KEY);

		// Assert
		Assert.Equal(driverKeys.Length + commandSets, keyed.Findings.Count);
		Assert.All(keyed.Findings, static finding =>
		{
			Assert.Equal(FeatureSeverity.Information, finding.Severity);
			Assert.Equal(KEY, finding.Domain);
			Assert.Contains("every credential domain", finding.Text, StringComparison.Ordinal);
		});
		FeatureFinding[] driverFindings = [.. keyed.Findings.Where(static finding => finding.Seam == FeatureSeams.DRIVER)];
		Assert.Equal(driverKeys, driverFindings.Select(static finding => finding.Key).Order(StringComparer.Ordinal));
		Assert.All(driverFindings, static finding => Assert.Equal(ASSEMBLY_NAME, finding.Owner));
		FeatureFinding[] commandSetFindings = [.. keyed.Findings.Where(static finding => finding.Seam == FeatureSeams.PLATFORM_DATA)];
		Assert.Equal(commandSets, commandSetFindings.Length);
		Assert.All(commandSetFindings, static finding =>
		{
			Assert.Equal(COMMAND_SET_KEY, finding.Key);
			Assert.Equal(CORE_OWNER, finding.Owner);
		});
		Assert.DoesNotContain(keyed.Findings, static finding => finding.Seam == FeatureSeams.CONFIG_RULE);
		Assert.NotEmpty(keyed.CiscoTypes);
	}

	/// <summary>
	/// Verifies that a host of another owner changes a driver of this package in place with the update verb of the drivers scope: the update moves the driver to another group (the group verb of the drivers scope finds it there and no longer in the old group), the
	/// description keeps what was attached to it (the port-state profile), and the call is recorded as an update under the owner of the host. This is the shape of a host that adds the default drivers and then customizes one of them.
	/// </summary>
	/// <param name="add">The name of the add verb.</param>
	/// <param name="key">The key of the platform that the add verb adds.</param>
	/// <param name="removedKeyList">The keys that leave the registry with the platform, separated by commas.</param>
	[Theory]
	[InlineData("AddCiscoIosDriver", "cisco_ios", "cisco_ios,cisco_ioswlc,cisco_xe")]
	[InlineData("AddCiscoXrDriver", "cisco_xr", "cisco_xr")]
	[InlineData("AddCiscoNxosDriver", "cisco_nxos", "cisco_nxos")]
	[InlineData("AddCiscoAsaDriver", "cisco_asa", "cisco_asa")]
	public void Update_ByAnotherOwner_ChangesTheGroupOfTheDriverAndKeepsWhatIsAttached(string add, string key, string removedKeyList)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(removedKeyList);
		string[] removedKeys = removedKeyList.Split(',');

		// Act
		HostView oldGroupRemoved = Build(drivers => AddByName(drivers, add).Update(HOST_OWNER, key, static definition => definition with { Group = "Edge" }).RemoveGroup(HOST_OWNER, GROUP_NAME));
		HostView newGroupRemoved = Build(drivers => AddByName(drivers, add).Update(HOST_OWNER, key, static definition => definition with { Group = "Edge" }).RemoveGroup(HOST_OWNER, "Edge"));

		// Assert
		Assert.Contains(key, oldGroupRemoved.DeviceTypes);
		Assert.Equal(ASSEMBLY_NAME, oldGroupRemoved.Key(key).DriverAssembly);
		Assert.True(oldGroupRemoved.HasPortStateProfile(key));
		Assert.Contains(oldGroupRemoved.History, record => record.Key == key && record.Action == FeatureAction.Updated && record.Owner == HOST_OWNER);
		Assert.DoesNotContain(oldGroupRemoved.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.All(removedKeys, removed => Assert.DoesNotContain(removed, newGroupRemoved.DeviceTypes));
		Assert.Contains(newGroupRemoved.History, record => record.Key == key && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
	}

	/// <summary>
	/// Verifies that a driver keeps the owner that added it when another owner updates it: the verb of this package, called again, finds the driver its own and writes information that the driver was added before, never a problem about a driver of another owner.
	/// </summary>
	/// <param name="add">The name of the add verb.</param>
	/// <param name="key">The key of the platform that the add verb adds.</param>
	[Theory]
	[InlineData("AddCiscoIosDriver", "cisco_ios")]
	[InlineData("AddCiscoXrDriver", "cisco_xr")]
	[InlineData("AddCiscoNxosDriver", "cisco_nxos")]
	[InlineData("AddCiscoAsaDriver", "cisco_asa")]
	public void TheAddVerbs_AfterAnotherOwnerUpdatedTheDriver_FindTheDriverItsOwn(string add, string key)
	{
		// Act
		HostView host = Build(drivers => AddByName(AddByName(drivers, add).Update(HOST_OWNER, key, static definition => definition with { Group = "Edge" }), add));

		// Assert
		FeatureFinding finding = Assert.Single(host.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(ASSEMBLY_NAME, finding.Owner);
		Assert.Equal(key, finding.Key);
		Assert.DoesNotContain(host.Findings, static found => found.Severity == FeatureSeverity.Problem);
		Assert.Equal(ASSEMBLY_NAME, host.Key(key).DriverAssembly);
	}

	/// <summary>
	/// Verifies that the owner of a removal is the actor and never a filter, and that the verb of the drivers scope that removes a driver does not touch the rules: a host of another owner removes each driver by the key of its platform and the registry no longer holds it under
	/// any of its keys, the rules of its family stay in force (a documented limit: only the verbs of this package withdraw them), and the command set of IOS goes with the driver of IOS with the information that it did.
	/// </summary>
	/// <param name="add">The name of the add verb.</param>
	/// <param name="key">The key of the platform that is removed.</param>
	/// <param name="removedKeyList">The keys that leave the registry, separated by commas.</param>
	/// <param name="rules">The number of rules of the family, which stay in force.</param>
	/// <param name="findings">The number of findings that the removal writes.</param>
	[Theory]
	[InlineData("AddCiscoIosDriver", "cisco_ios", "cisco_ios,cisco_ioswlc,cisco_xe", 6, 1)]
	[InlineData("AddCiscoXrDriver", "cisco_xr", "cisco_xr", 3, 0)]
	[InlineData("AddCiscoNxosDriver", "cisco_nxos", "cisco_nxos", 4, 0)]
	[InlineData("AddCiscoAsaDriver", "cisco_asa", "cisco_asa", 3, 0)]
	public void Remove_ByAnotherOwner_RemovesTheDriverAndLeavesTheRulesOfItsFamily(string add, string key, string removedKeyList, int rules, int findings)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(removedKeyList);
		string[] removedKeys = removedKeyList.Split(',');

		// Act
		HostView removed = Build(drivers => AddByName(drivers, add).Remove(HOST_OWNER, key));

		// Assert
		Assert.Empty(removed.CiscoTypes);
		Assert.All(removedKeys, removedKey => Assert.False(removed.Key(removedKey).HasPlatform));
		Assert.Contains(removed.History, record => record.Seam == FeatureSeams.DRIVER && record.Key == key && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
		Assert.Equal(rules, removed.Effective.Count(IsFamilyRule));
		Assert.DoesNotContain(removed.History, static record => IsFamilyRule(record) && record.Action == FeatureAction.Removed);
		Assert.Equal(findings, removed.Findings.Count);
		Assert.DoesNotContain(removed.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
	}

	/// <summary>
	/// Verifies that the group verb of the drivers scope finds the four drivers of this package in their own group, <c>Cisco</c>, whatever the owner that calls it, removes them last added first, that the name of another group leaves them where they are, and that the rules
	/// stay in force after the removal by group (a documented limit: only the verbs of this package withdraw them) while the command set of IOS goes with its driver.
	/// </summary>
	[Fact]
	public void RemoveGroup_ByAnotherOwner_RemovesTheFourDriversByTheNameOfTheirGroupAndLeavesTheRules()
	{
		// Act
		HostView removed = Build(static drivers => drivers.AddCiscoDrivers().RemoveGroup(HOST_OWNER, GROUP_NAME));
		HostView untouched = Build(static drivers => drivers.AddCiscoDrivers().RemoveGroup(HOST_OWNER, "Edge"));

		// Assert
		Assert.Empty(removed.CiscoTypes);
		FeatureRecord[] driverRemovals = [.. removed.History.Where(static record => record.Seam == FeatureSeams.DRIVER && record.Action == FeatureAction.Removed)];
		Assert.Equal(["cisco_asa", "cisco_nxos", "cisco_xr", "cisco_ios"], driverRemovals.Select(static record => record.Key));
		Assert.All(driverRemovals, static record => Assert.Equal(HOST_OWNER, record.Owner));
		Assert.Equal(16, removed.Effective.Count(IsFamilyRule));
		Assert.DoesNotContain(removed.History, static record => IsFamilyRule(record) && record.Action == FeatureAction.Removed);
		Assert.False(removed.HasCommandSet);
		Assert.Equal(["cisco_asa", "cisco_ios", "cisco_ioswlc", "cisco_nxos", "cisco_xe", "cisco_xr"], untouched.CiscoTypes);
		Assert.DoesNotContain(untouched.History, static record => record.Action == FeatureAction.Removed);
		Assert.True(untouched.HasCommandSet);
	}

	/// <summary>
	/// Verifies that the group of the drivers is <c>Cisco</c>, the name that the group verb of the drivers scope finds the drivers by, and that the owner constant of the verbs is the full name of the assembly that defines them, as the owner of every package is.
	/// </summary>
	[Fact]
	public void GroupAndOwner_OfTheVerbs_AreCiscoAndTheNameOfTheAssembly()
	{
		// Assert
		Assert.Equal("Cisco", CiscoDriverExtensions.GROUP);
		Assert.Equal(ASSEMBLY_NAME, typeof(CiscoDriverExtensions).Assembly.GetName().Name);
		Assert.Equal("GoldBull.NetTiller.Drivers.Cisco", CiscoDriverExtensions.OWNER);
	}

	/// <summary>
	/// Verifies that an add verb on a host where another owner already holds the key of the platform is a start-up problem and adds no driver: the one finding, unfiltered, is the problem with the fixed text under the owner of this package, it is the one open problem, the
	/// effective driver of the key stays the one of the other owner, the log holds no add by this package for the key, and the options of the container refuse to start with the text of the problem. The four platform keys are tried, each with the verb that adds it.
	/// </summary>
	/// <param name="key">The key of the platform that another owner holds.</param>
	/// <param name="verb">The name of the add verb that adds the key.</param>
	[Theory]
	[InlineData("cisco_ios", "AddCiscoIosDriver")]
	[InlineData("cisco_xr", "AddCiscoXrDriver")]
	[InlineData("cisco_nxos", "AddCiscoNxosDriver")]
	[InlineData("cisco_asa", "AddCiscoAsaDriver")]
	public void TheAddVerbs_WhenAnotherOwnerHoldsTheKey_AreAStartupProblemAndAddNoDriver(string key, string verb)
	{
		// Arrange
		DriverDefinition foreign = ForeignDriver(key);
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(drivers => AddByName(drivers.Add(HOST_OWNER, foreign), verb));
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		FeatureFinding problem = new(FeatureSeams.DRIVER, key, null, FeatureSeverity.Problem, ADDED_TEXT, ASSEMBLY_NAME);
		Assert.Equal([problem], catalog.Findings);
		Assert.Equal([problem], catalog.OpenProblems);
		Assert.Equal(HOST_OWNER, Assert.Single(catalog.Effective, record => record.Seam == FeatureSeams.DRIVER && record.Key == key).Owner);
		Assert.DoesNotContain(catalog.History, record => record.Seam == FeatureSeams.DRIVER && record.Key == key && record.Owner == ASSEMBLY_NAME);
		Assert.Equal([$"NetTiller feature problem on the seam 'driver' (key '{key}'): {ADDED_TEXT}"], failure.Failures);
	}

	/// <summary>
	/// Verifies that the verb that adds the four drivers is a start-up problem for the one key that another owner holds and adds the other three drivers: another owner holds <c>cisco_xr</c>, so the drivers of IOS, NX-OS and the ASA are added and the driver of IOS XR is not,
	/// and the one finding is the problem about the key of IOS XR.
	/// </summary>
	[Fact]
	public void AddCiscoDrivers_WhenAnotherOwnerHoldsTheXrKey_AddsTheOtherThreeDriversAndReportsTheProblem()
	{
		// Arrange
		DriverDefinition foreign = ForeignDriver(XR);
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(drivers => drivers.Add(HOST_OWNER, foreign).AddCiscoDrivers());
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Act
		FeatureFinding problem = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.DRIVER, XR, null, FeatureSeverity.Problem, ADDED_TEXT, ASSEMBLY_NAME), problem);
		Assert.Equal("CiscoIosDriver", registry.Resolve(IOS).GetType().Name);
		Assert.Equal("CiscoNxosDriver", registry.Resolve(NXOS).GetType().Name);
		Assert.Equal("CiscoAsaDriver", registry.Resolve(ASA).GetType().Name);
		Assert.Equal(HOST_OWNER, Assert.Single(catalog.Effective, static record => record.Seam == FeatureSeams.DRIVER && record.Key == XR).Owner);
		Assert.Equal(["cisco_asa", "cisco_ios", "cisco_nxos", "cisco_xr"], catalog.Effective.Where(static record => record.Seam == FeatureSeams.DRIVER).Select(static record => record.Key).Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that a platform that another owner registered under an alias of IOS makes the add verb of IOS a start-up problem and adds no driver of IOS: the alias is a key of the registry like the platform name, so a name of the driver is taken, the one finding is the
	/// problem with the fixed text under the owner of this package for the key <c>cisco_ios</c>, nothing of the package is added for it on the driver seam, and the options of the container refuse to start with the text of the problem.
	/// </summary>
	/// <param name="alias">The alias that the other owner holds as the name of a platform.</param>
	[Theory]
	[InlineData("cisco_xe")]
	[InlineData("cisco_ioswlc")]
	public void AddCiscoIosDriver_WhenAnotherOwnerHoldsAnAliasKey_IsAStartupProblem(string alias)
	{
		// Arrange
		DriverDefinition foreign = new("Edge", CiscoIosPlatform.Descriptor with { Name = alias, Aliases = [] }, static _ => new CiscoIosDriver());
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(drivers => drivers.Add(HOST_OWNER, foreign).AddCiscoIosDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		FeatureFinding problem = new(FeatureSeams.DRIVER, IOS, null, FeatureSeverity.Problem, NAME_TAKEN_TEXT, ASSEMBLY_NAME);
		Assert.Equal([problem], catalog.Findings);
		Assert.Equal([problem], catalog.OpenProblems);
		Assert.Equal(HOST_OWNER, Assert.Single(catalog.Effective, record => record.Seam == FeatureSeams.DRIVER && record.Key == alias).Owner);
		Assert.DoesNotContain(catalog.Effective, static record => record.Seam == FeatureSeams.DRIVER && record.Key == IOS);
		Assert.DoesNotContain(catalog.History, static record => record.Seam == FeatureSeams.DRIVER && record.Owner == ASSEMBLY_NAME);
		Assert.Equal([$"NetTiller feature problem on the seam 'driver' (key '{IOS}'): {NAME_TAKEN_TEXT}"], failure.Failures);
	}

	/// <summary>
	/// Verifies that a port-state profile added for the platform of a driver while the driver is registered is a start-up problem and changes nothing, because the description of the platform already holds a profile, and that the update verb of the profiles package replaces
	/// the profile without a problem: the one finding, unfiltered, is the problem with the fixed text under the owner of the profiles package for the key of the platform, the options of the container refuse to start with its text, and the profile read from the registry stays
	/// the one of the driver; with the update verb there is no finding and the read profile is the replacement. The four platforms are tried.
	/// </summary>
	/// <param name="key">The key of the platform.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_xr")]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_asa")]
	public void AddPortStateProfile_ForThePlatformsOfTheDrivers_IsAStartupProblemAndTheUpdateVerbReplacesTheProfile(string key)
	{
		// Arrange
		PortStateProfile replacement = ProfileOf(key) with { EmptyReplyIsNotFound = true };
		ServiceCollection added = new();
		_ = added.AddNetTiller().ConfigureDrivers(drivers => drivers.AddCiscoDrivers().AddPortStateProfile(key, replacement));
		ServiceCollection updated = new();
		_ = updated.AddNetTiller().ConfigureDrivers(drivers => drivers.AddCiscoDrivers().UpdatePortStateProfile(key, replacement));
		using ServiceProvider addedProvider = added.BuildServiceProvider();
		using ServiceProvider updatedProvider = updated.BuildServiceProvider();
		FeatureCatalog addedCatalog = addedProvider.GetRequiredService<FeatureCatalog>();
		FeatureCatalog updatedCatalog = updatedProvider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => addedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		_ = updatedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		FeatureFinding problem = new(FeatureSeams.PLATFORM_DATA, $"extension.{key}.port-state", null, FeatureSeverity.Problem, HELD_TEXT, PROFILES_OWNER);
		Assert.Equal([problem], addedCatalog.Findings);
		Assert.Equal([problem], addedCatalog.OpenProblems);
		Assert.Equal([$"NetTiller feature problem on the seam 'platform-data' (key 'extension.{key}.port-state'): " + HELD_TEXT], failure.Failures);
		Assert.False(addedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(key)!.Profile.EmptyReplyIsNotFound);
		Assert.Empty(updatedCatalog.Findings);
		Assert.Empty(updatedCatalog.OpenProblems);
		Assert.True(updatedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(key)!.Profile.EmptyReplyIsNotFound);
	}

	/// <summary>
	/// Verifies that the port-state profile is part of the description of each platform and goes with the driver: a host that added the drivers reads the profile entry from each of the six keys, a host that did not add them has none, and a host that removed them again has
	/// none.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDrivers_IsOnTheDescriptionOfAHostThatAddedThemAndOnlyThere()
	{
		// Act
		HostView added = Build(static drivers => drivers.AddCiscoDrivers());
		HostView never = Build(null);
		HostView removed = Build(static drivers => drivers.AddCiscoDrivers().RemoveCiscoDrivers());

		// Assert
		Assert.All(_allKeys, key => Assert.True(added.HasPortStateProfile(key)));
		Assert.All(_allKeys, key => Assert.False(never.HasPortStateProfile(key)));
		Assert.All(_allKeys, key => Assert.False(removed.HasPortStateProfile(key)));
	}

	/// <summary>
	/// Verifies that every verb checks its argument first and names it.
	/// </summary>
	[Fact]
	public void TheVerbs_OnANullBuilder_ThrowAndNameTheBuilder()
	{
		// Act
		string?[] names =
		[
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.AddCiscoIosDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.RemoveCiscoIosDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.AddCiscoXrDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.RemoveCiscoXrDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.AddCiscoNxosDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.RemoveCiscoNxosDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.AddCiscoAsaDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.RemoveCiscoAsaDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.AddCiscoDrivers(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => CiscoDriverExtensions.RemoveCiscoDrivers(null!)).ParamName,
		];

		// Assert
		Assert.Equal(10, names.Length);
		Assert.All(names, static name => Assert.Equal("drivers", name));
	}

	private static IDriversBuilder AddByName(IDriversBuilder drivers, string verb) => verb switch
	{
		"AddCiscoIosDriver" => drivers.AddCiscoIosDriver(),
		"AddCiscoXrDriver" => drivers.AddCiscoXrDriver(),
		"AddCiscoNxosDriver" => drivers.AddCiscoNxosDriver(),
		"AddCiscoAsaDriver" => drivers.AddCiscoAsaDriver(),
		"AddCiscoDrivers" => drivers.AddCiscoDrivers(),
		_ => throw new ArgumentOutOfRangeException(nameof(verb), verb, "Unknown add verb."),
	};

	private static IDriversBuilder RemoveByName(IDriversBuilder drivers, string verb) => verb switch
	{
		"RemoveCiscoIosDriver" => drivers.RemoveCiscoIosDriver(),
		"RemoveCiscoXrDriver" => drivers.RemoveCiscoXrDriver(),
		"RemoveCiscoNxosDriver" => drivers.RemoveCiscoNxosDriver(),
		"RemoveCiscoAsaDriver" => drivers.RemoveCiscoAsaDriver(),
		"RemoveCiscoDrivers" => drivers.RemoveCiscoDrivers(),
		_ => throw new ArgumentOutOfRangeException(nameof(verb), verb, "Unknown remove verb."),
	};

	private static bool IsFamilyRule(FeatureRecord record) =>
		record.Seam == FeatureSeams.CONFIG_RULE && record.Key.StartsWith("family-volatile-line.", StringComparison.Ordinal);

	private static bool IsPrefixSwitch(FeatureRecord record) =>
		record.Seam == FeatureSeams.CONFIG_RULE && record.Key.StartsWith("family-prefix.", StringComparison.Ordinal);

	private static bool IsNameSwitch(FeatureRecord record) =>
		record.Seam == FeatureSeams.CONFIG_RULE && record.Key.StartsWith("family-name.", StringComparison.Ordinal);

	private static bool IsCommandSet(FeatureRecord record) =>
		record.Seam == FeatureSeams.PLATFORM_DATA && record.Key == COMMAND_SET_KEY;

	private static DriverDefinition ForeignDriver(string key) => key switch
	{
		IOS => new DriverDefinition("Edge", CiscoIosPlatform.Descriptor, static _ => new CiscoIosDriver()),
		XR => new DriverDefinition("Edge", CiscoXrPlatform.Descriptor, static _ => new CiscoXrDriver()),
		NXOS => new DriverDefinition("Edge", CiscoNxosPlatform.Descriptor, static _ => new CiscoNxosDriver()),
		ASA => new DriverDefinition("Edge", CiscoAsaPlatform.Descriptor, static _ => new CiscoAsaDriver()),
		_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown key."),
	};

	private static PortStateProfile ProfileOf(string key)
	{
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddCiscoDrivers());
		Assert.True(registry.TryGetPlatform(key, out PlatformDescriptor? platform));
		Assert.True(platform.TryGetExtension("port-state", out PortStateProfile? profile));
		return profile;
	}

	private static DeviceDriverRegistry RegistryOf(Action<IDriversBuilder> configure)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(configure);
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<DeviceDriverRegistry>();
	}

	private static HostView Build(Action<IDriversBuilder>? configure, string? serviceKey = null)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller(configure: null, serviceKey: serviceKey);
		if (configure is not null)
		{
			_ = builder.ConfigureDrivers(configure);
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		Dictionary<string, KeyView> keys = [];
		Dictionary<string, bool> profiles = [];
		foreach (string type in _allKeys)
		{
			keys[type] = KeyOf(registry, type);
			profiles[type] = registry.TryGetPlatform(type, out PlatformDescriptor? platform) && platform.Extensions.ContainsKey("port-state");
		}

		return new HostView(
			[.. registry.DeviceTypes.Order(StringComparer.Ordinal)],
			keys,
			profiles,
			registry.TryGetFileTransferCommandSet("cisco_ios", out _),
			[.. catalog.History],
			[.. catalog.Effective],
			[.. catalog.Findings]);
	}

	private static KeyView KeyOf(DeviceDriverRegistry registry, string deviceType)
	{
		bool has = registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform);
		DeviceDriver? driver = has ? registry.Resolve(deviceType) : null;
		return new KeyView(has, platform?.Name, driver?.GetType().Assembly.GetName().Name, driver?.GetType().Name);
	}

	private sealed record KeyView(bool HasPlatform, string? PlatformName, string? DriverAssembly, string? DriverTypeName);

	private sealed record HostView(
		IReadOnlyList<string> DeviceTypes,
		IReadOnlyDictionary<string, KeyView> Keys,
		IReadOnlyDictionary<string, bool> PortStateProfiles,
		bool HasCommandSet,
		IReadOnlyList<FeatureRecord> History,
		IReadOnlyList<FeatureRecord> Effective,
		IReadOnlyList<FeatureFinding> Findings)
	{
		public IReadOnlyList<string> CiscoTypes => [.. DeviceTypes.Where(static type => type.StartsWith("cisco", StringComparison.Ordinal))];

		public KeyView Key(string key) => Keys[key];

		public bool HasPortStateProfile(string key) => PortStateProfiles[key];
	}
}
