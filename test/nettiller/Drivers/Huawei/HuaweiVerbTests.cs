// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

/// <summary>
/// Tests of the verbs of the Huawei package on the drivers scope: what a host holds without them, what the three add verbs put in the registry (the keys <c>huawei</c> and its alias <c>huawei_vrp</c> for the driver of VRP, the key <c>huawei_vrpv8</c> for the driver of
/// VRPv8) and in the feature log, what the three remove verbs take out again, how the two configuration rules of the vendor come and go (every add verb puts them in force, the verbs that remove one driver leave them, only the verb that removes both withdraws them), and how
/// the verbs treat a second call, a missing driver, a key that another owner holds and a missing argument.
/// </summary>
/// <remarks>
/// <para>
/// The model that the drivers scope keeps is internal to NetTiller.Core, so the tests read the result through public surfaces only: the driver registry that a host builds with <c>AddNetTiller</c>, and the feature catalog of its container. Every expected key, owner,
/// group and text is a literal written out here, so a change of one of them is a deliberate change of a test.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HuaweiVerbTests
{
	private const string VRP = "huawei";

	private const string ALIAS = "huawei_vrp";

	private const string VRPV8 = "huawei_vrpv8";

	private const string ASSEMBLY_NAME = "GoldBull.NetTiller.Drivers.Huawei";

	private const string GROUP_NAME = "Huawei";

	private const string HOST_OWNER = "Acme.Host";

	private const string CORE_OWNER = "GoldBull.NetTiller.Core";

	private const string PROFILES_OWNER = "GoldBull.NetTiller.Profiles";

	private const string FINGERPRINT_COMMAND = "display version";

	private const string KEY = "lab";

	// The fixed text of the problem that a second owner on one driver key gets, written out here so that a change of the wording is a deliberate change of this test.
	private const string ADDED_TEXT = "The item was added before by another package, so this call changed nothing. Add it from one package only.";

	// The fixed text of the problem that a driver whose platform name or alias is taken by another driver or alias gets.
	private const string NAME_TAKEN_TEXT = "A name of the driver is taken by another driver or by an alias, so the driver was not added.";

	// The fixed text of the problem that a profile added for a platform whose description holds one gets.
	private const string HELD_TEXT = "The description of the platform holds an entry under this key, so this call changed nothing. Update the extension to replace the entry.";

	/// <summary>
	/// Verifies that a host that calls no driver verb holds no Huawei platform under any of the three keys: the platforms come with the package of the drivers and with nothing else.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithoutAnyDriverVerb_HoldsNoHuaweiPlatform()
	{
		// Act
		HostView plain = Build(null);

		// Assert
		Assert.DoesNotContain(VRP, plain.DeviceTypes);
		Assert.DoesNotContain(ALIAS, plain.DeviceTypes);
		Assert.DoesNotContain(VRPV8, plain.DeviceTypes);
		Assert.False(plain.Vrp.HasPlatform);
		Assert.False(plain.Alias.HasPlatform);
		Assert.False(plain.Vrpv8.HasPlatform);
		Assert.Contains("generic", plain.DeviceTypes);
	}

	/// <summary>
	/// Verifies that the add verb of VRP puts the driver of this package in the registry under both keys, the platform and its alias, and the driver of VRPv8 under neither: the type of the driver is defined in the assembly of this package, and the platform is the one
	/// the driver describes whichever key is asked for.
	/// </summary>
	[Fact]
	public void AddHuaweiDriver_OnAHost_ResolvesTheVrpDriverUnderBothKeysAndNotTheVrpv8Driver()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddHuaweiDriver());

		// Assert
		Assert.Contains(VRP, host.DeviceTypes);
		Assert.Contains(ALIAS, host.DeviceTypes);
		Assert.Equal(new KeyView(true, "huawei", ASSEMBLY_NAME, "HuaweiDriver"), host.Vrp);
		Assert.Equal(new KeyView(true, "huawei", ASSEMBLY_NAME, "HuaweiDriver"), host.Alias);
		Assert.Equal(new KeyView(false, null, null, null), host.Vrpv8);
	}

	/// <summary>
	/// Verifies that the add verb of VRP adds exactly the two keys of the platform and its alias: the registry of a host that added the driver holds the keys of a host that did not and <c>huawei</c> and <c>huawei_vrp</c>, and no other.
	/// </summary>
	[Fact]
	public void AddHuaweiDriver_OnAHost_AddsExactlyTheTwoKeys()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddHuaweiDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes.Count + 2, host.DeviceTypes.Count);
		Assert.Equal([.. plain.DeviceTypes.Concat([ALIAS, VRP]).Order(StringComparer.Ordinal)], host.DeviceTypes);
		Assert.Equal(["huawei", "huawei_vrp"], host.DeviceTypes.Where(static type => type.StartsWith("huawei", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that the add verb of VRPv8 puts the driver of this package in the registry under its one key, which has no alias, and the driver of VRP under neither of its keys.
	/// </summary>
	[Fact]
	public void AddHuaweiVrpv8Driver_OnAHost_ResolvesTheVrpv8DriverUnderItsOneKeyOnly()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddHuaweiVrpv8Driver());

		// Assert
		Assert.Equal(new KeyView(true, "huawei_vrpv8", ASSEMBLY_NAME, "HuaweiVrpv8Driver"), host.Vrpv8);
		Assert.Equal(new KeyView(false, null, null, null), host.Vrp);
		Assert.Equal(new KeyView(false, null, null, null), host.Alias);
		Assert.Equal(plain.DeviceTypes.Count + 1, host.DeviceTypes.Count);
		Assert.Equal(["huawei_vrpv8"], host.DeviceTypes.Where(static type => type.StartsWith("huawei", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that the verb that adds both drivers puts the driver of VRP under <c>huawei</c> and <c>huawei_vrp</c> and the driver of VRPv8 under <c>huawei_vrpv8</c>, three keys and no other, each resolving to the driver of its platform.
	/// </summary>
	[Fact]
	public void AddHuaweiDrivers_OnAHost_ResolvesEachDriverUnderItsKeys()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddHuaweiDrivers());

		// Assert
		Assert.Equal(plain.DeviceTypes.Count + 3, host.DeviceTypes.Count);
		Assert.Equal(["huawei", "huawei_vrp", "huawei_vrpv8"], host.DeviceTypes.Where(static type => type.StartsWith("huawei", StringComparison.Ordinal)));
		Assert.Equal(new KeyView(true, "huawei", ASSEMBLY_NAME, "HuaweiDriver"), host.Vrp);
		Assert.Equal(new KeyView(true, "huawei", ASSEMBLY_NAME, "HuaweiDriver"), host.Alias);
		Assert.Equal(new KeyView(true, "huawei_vrpv8", ASSEMBLY_NAME, "HuaweiVrpv8Driver"), host.Vrpv8);
	}

	/// <summary>
	/// Verifies that each add verb records one Added entry on the driver seam per driver, under the key of the platform and the owner of this package, so the feature log tells which package supplied the driver; the alias gets no entry of its own and no finding is written.
	/// </summary>
	/// <param name="verb">The name of the verb, for the failure text.</param>
	/// <param name="keyList">The keys of the platforms that the verb adds, separated by commas.</param>
	[Theory]
	[InlineData("AddHuaweiDriver", "huawei")]
	[InlineData("AddHuaweiVrpv8Driver", "huawei_vrpv8")]
	[InlineData("AddHuaweiDrivers", "huawei,huawei_vrpv8")]
	public void TheAddVerbs_OnAHost_RecordTheAddUnderTheOwnerOfThePackage(string verb, string keyList)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(keyList);
		string[] keys = keyList.Split(',');

		// Act
		HostView host = Build(drivers => AddByName(drivers, verb));

		// Assert
		FeatureRecord[] added = [.. host.History.Where(static record => record.Seam == FeatureSeams.DRIVER && record.Action == FeatureAction.Added)];
		Assert.Equal(keys, added.Select(static record => record.Key));
		Assert.All(added, static record =>
		{
			Assert.Equal(ASSEMBLY_NAME, record.Owner);
			Assert.Equal(FeatureScope.Container, record.Scope);
		});
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that every add verb puts the two configuration rules of the vendor in force, the verb of VRPv8 as well as the verb of VRP: the feature log of a host that called the verb holds two Added entries on the configuration-rule seam under the family-rule keys that the
	/// host without the driver does not hold, both are effective items, and the add writes no finding.
	/// </summary>
	/// <param name="verb">The name of the verb.</param>
	[Theory]
	[InlineData("AddHuaweiDriver")]
	[InlineData("AddHuaweiVrpv8Driver")]
	[InlineData("AddHuaweiDrivers")]
	public void TheAddVerbs_OnAHost_PutTheTwoFamilyRulesInForce(string verb)
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(drivers => AddByName(drivers, verb));

		// Assert
		Assert.DoesNotContain(plain.History, IsFamilyRule);
		FeatureRecord[] added = [.. host.History.Where(static record => IsFamilyRule(record) && record.Action == FeatureAction.Added)];
		Assert.Equal(2, added.Length);
		Assert.Equal(2, added.Select(static record => record.Key).Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(2, host.Effective.Count(IsFamilyRule));
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that a second call of an add verb changes nothing and says nothing: the definition it adds is the same object every time and the rules are put in force once, so the registry and the feature log are those of one call, with one Added entry for each platform
	/// and one for each of the two rules.
	/// </summary>
	/// <param name="verb">The name of the verb.</param>
	[Theory]
	[InlineData("AddHuaweiDriver")]
	[InlineData("AddHuaweiVrpv8Driver")]
	[InlineData("AddHuaweiDrivers")]
	public void TheAddVerbs_CalledTwice_ChangeNothingTheSecondTimeAndWriteNoFinding(string verb)
	{
		// Arrange
		HostView once = Build(drivers => AddByName(drivers, verb));

		// Act
		HostView twice = Build(drivers => AddByName(AddByName(drivers, verb), verb));

		// Assert
		Assert.Equal(once.DeviceTypes, twice.DeviceTypes);
		Assert.Equal(once.History, twice.History);
		Assert.Equal(2, twice.History.Count(static record => IsFamilyRule(record) && record.Action == FeatureAction.Added));
		Assert.Empty(twice.Findings);
	}

	/// <summary>
	/// Verifies that the verb that adds both drivers is the two single verbs and nothing more: the feature log of the host that called it equals, entry for entry, the log of a host that called the single verbs one after the other, and the two rules are recorded once, not
	/// once per driver.
	/// </summary>
	[Fact]
	public void AddHuaweiDrivers_OnAHost_IsTheSingleAddsOneAfterTheOther()
	{
		// Act
		HostView both = Build(static drivers => drivers.AddHuaweiDrivers());
		HostView single = Build(static drivers => drivers.AddHuaweiDriver().AddHuaweiVrpv8Driver());

		// Assert
		Assert.Equal(single.DeviceTypes, both.DeviceTypes);
		Assert.Equal(single.History, both.History);
		Assert.Equal(single.Effective, both.Effective);
		Assert.Equal(2, both.History.Count(static record => IsFamilyRule(record) && record.Action == FeatureAction.Added));
		Assert.Equal(2, both.History.Count(static record => record.Seam == FeatureSeams.DRIVER && record.Action == FeatureAction.Added));
	}

	/// <summary>
	/// Verifies that the registry makes a new driver for every session: the driver keeps the state of its login dialogue, so two resolutions of a key give two objects of the driver of its platform, and one object is never shared, whichever key is asked for.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="typeName">The simple name of the driver type that the key resolves to.</param>
	[Theory]
	[InlineData("huawei", "HuaweiDriver")]
	[InlineData("huawei_vrp", "HuaweiDriver")]
	[InlineData("huawei_vrpv8", "HuaweiVrpv8Driver")]
	public void TheDrivers_OnAHost_AreMadeAnewForEveryResolution(string key, string typeName)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddHuaweiDrivers());
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Act
		DeviceDriver first = registry.Resolve(key);
		DeviceDriver second = registry.Resolve(key);

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal(typeName, first.GetType().Name);
		Assert.Equal(typeName, second.GetType().Name);
	}

	/// <summary>
	/// Verifies that the remove verb of VRP takes the driver out with its alias and leaves the driver of VRPv8 and the two rules: a host that added both and removed the first holds the keys of a host that added the second only, and the rules are still effective items that
	/// no Removed entry touched.
	/// </summary>
	[Fact]
	public void RemoveHuaweiDriver_AfterTheAddOfBoth_RemovesTheVrpKeysAndLeavesTheVrpv8DriverAndTheRules()
	{
		// Arrange
		HostView onlyVrpv8 = Build(static drivers => drivers.AddHuaweiVrpv8Driver());

		// Act
		HostView removed = Build(static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiDriver());

		// Assert
		Assert.Equal(onlyVrpv8.DeviceTypes, removed.DeviceTypes);
		Assert.DoesNotContain(VRP, removed.DeviceTypes);
		Assert.DoesNotContain(ALIAS, removed.DeviceTypes);
		Assert.False(removed.Vrp.HasPlatform);
		Assert.False(removed.Alias.HasPlatform);
		Assert.Equal(new KeyView(true, "huawei_vrpv8", ASSEMBLY_NAME, "HuaweiVrpv8Driver"), removed.Vrpv8);
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == VRP && record.Action == FeatureAction.Removed && record.Owner == ASSEMBLY_NAME);
		Assert.DoesNotContain(removed.Effective, static record => record.Seam == FeatureSeams.DRIVER && record.Key == VRP);
		Assert.Equal(2, removed.Effective.Count(IsFamilyRule));
		Assert.DoesNotContain(removed.History, static record => IsFamilyRule(record) && record.Action == FeatureAction.Removed);
		Assert.Empty(removed.Findings);
	}

	/// <summary>
	/// Verifies that the remove verb of VRPv8 takes the driver of VRPv8 out and leaves the driver of VRP under both its keys and the two rules.
	/// </summary>
	[Fact]
	public void RemoveHuaweiVrpv8Driver_AfterTheAddOfBoth_RemovesTheVrpv8KeyAndLeavesTheVrpDriverAndTheRules()
	{
		// Arrange
		HostView onlyVrp = Build(static drivers => drivers.AddHuaweiDriver());

		// Act
		HostView removed = Build(static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiVrpv8Driver());

		// Assert
		Assert.Equal(onlyVrp.DeviceTypes, removed.DeviceTypes);
		Assert.DoesNotContain(VRPV8, removed.DeviceTypes);
		Assert.False(removed.Vrpv8.HasPlatform);
		Assert.Equal(new KeyView(true, "huawei", ASSEMBLY_NAME, "HuaweiDriver"), removed.Vrp);
		Assert.Equal(new KeyView(true, "huawei", ASSEMBLY_NAME, "HuaweiDriver"), removed.Alias);
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == VRPV8 && record.Action == FeatureAction.Removed && record.Owner == ASSEMBLY_NAME);
		Assert.DoesNotContain(removed.Effective, static record => record.Seam == FeatureSeams.DRIVER && record.Key == VRPV8);
		Assert.Equal(2, removed.Effective.Count(IsFamilyRule));
		Assert.DoesNotContain(removed.History, static record => IsFamilyRule(record) && record.Action == FeatureAction.Removed);
		Assert.Empty(removed.Findings);
	}

	/// <summary>
	/// Verifies that a single remove verb leaves the two rules in force even when it removes the only driver: a host that added one driver and removed it again holds the keys of a host that never had it, and the two rules are still effective items with no Removed entry.
	/// Only the verb that removes both drivers takes the rules out.
	/// </summary>
	/// <param name="add">The name of the add verb.</param>
	/// <param name="remove">The name of the remove verb.</param>
	[Theory]
	[InlineData("AddHuaweiDriver", "RemoveHuaweiDriver")]
	[InlineData("AddHuaweiVrpv8Driver", "RemoveHuaweiVrpv8Driver")]
	public void TheSingleRemoveVerbs_AfterTheAddOfTheOnlyDriver_LeaveTheRegistryAsWithoutItButKeepTheRules(string add, string remove)
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(drivers => RemoveByName(AddByName(drivers, add), remove));

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.Equal(2, removed.Effective.Count(IsFamilyRule));
		Assert.Equal(2, removed.History.Count(static record => IsFamilyRule(record) && record.Action == FeatureAction.Added));
		Assert.DoesNotContain(removed.History, static record => IsFamilyRule(record) && record.Action == FeatureAction.Removed);
		Assert.Empty(removed.Findings);
	}

	/// <summary>
	/// Verifies that the verb that removes both drivers takes both out with their keys and withdraws the two rules in the same call: each of the two family rules was recorded as added and as removed, none is an effective item, and the removal writes no finding.
	/// </summary>
	[Fact]
	public void RemoveHuaweiDrivers_AfterTheAdd_LeavesTheRegistryAsWithoutThemAndWithdrawsTheTwoFamilyRules()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiDrivers());
		FeatureRecord[] rules = [.. removed.History.Where(IsFamilyRule)];

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.False(removed.Vrp.HasPlatform);
		Assert.False(removed.Alias.HasPlatform);
		Assert.False(removed.Vrpv8.HasPlatform);
		Assert.DoesNotContain(removed.Effective, static record => record.Seam == FeatureSeams.DRIVER && record.Key.StartsWith("huawei", StringComparison.Ordinal));
		Assert.Equal(2, rules.Count(static record => record.Action == FeatureAction.Added));
		Assert.Equal(2, rules.Count(static record => record.Action == FeatureAction.Removed));
		Assert.Equal(2, rules.Select(static record => record.Key).Distinct(StringComparer.Ordinal).Count());
		Assert.DoesNotContain(removed.Effective, IsFamilyRule);
		Assert.Empty(removed.Findings);
	}

	/// <summary>
	/// Verifies that the rules are put back when a driver is added again after both were removed: every add verb puts the rules in force on every call, so the registry holds the driver and the two rules are effective items again.
	/// </summary>
	[Fact]
	public void AddHuaweiDriver_AfterRemoveHuaweiDrivers_PutsTheTwoFamilyRulesBackInForce()
	{
		// Act
		HostView again = Build(static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiDrivers().AddHuaweiVrpv8Driver());

		// Assert
		Assert.True(again.Vrpv8.HasPlatform);
		Assert.False(again.Vrp.HasPlatform);
		Assert.Equal(2, again.Effective.Count(IsFamilyRule));
		Assert.Empty(again.Findings);
	}

	/// <summary>
	/// Verifies that a remove verb on a host that does not hold the driver is information and nothing else: the verb of one driver writes one finding for the driver and none for the rules, which it never touches, and changes no key and no effective item.
	/// </summary>
	/// <param name="remove">The name of the remove verb.</param>
	/// <param name="key">The key of the platform that the verb names.</param>
	[Theory]
	[InlineData("RemoveHuaweiDriver", "huawei")]
	[InlineData("RemoveHuaweiVrpv8Driver", "huawei_vrpv8")]
	public void TheSingleRemoveVerbs_WithoutTheDriver_AreInformationAboutTheDriverAndChangeNothing(string remove, string key)
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(drivers => RemoveByName(drivers, remove));

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.Equal(plain.Effective, removed.Effective);
		FeatureFinding finding = Assert.Single(removed.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(FeatureSeams.DRIVER, finding.Seam);
		Assert.Equal(key, finding.Key);
		Assert.Equal(ASSEMBLY_NAME, finding.Owner);
	}

	/// <summary>
	/// Verifies that the verb that removes both drivers on a host that holds neither is information and nothing else: one finding for each of the two drivers and one for each of the two rules that it would have taken out, none of them a problem, and no key and no
	/// effective item changes.
	/// </summary>
	[Fact]
	public void RemoveHuaweiDrivers_WithoutTheDrivers_IsInformationAndChangesNothing()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(static drivers => drivers.RemoveHuaweiDrivers());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.Equal(plain.Effective, removed.Effective);
		Assert.Equal(4, removed.Findings.Count);
		Assert.All(removed.Findings, static finding => Assert.Equal(FeatureSeverity.Information, finding.Severity));
		Assert.Equal([VRP, VRPV8], removed.Findings.Where(static finding => finding.Seam == FeatureSeams.DRIVER).Select(static finding => finding.Key).Order(StringComparer.Ordinal));
		Assert.All(removed.Findings.Where(static finding => finding.Seam == FeatureSeams.DRIVER), static finding => Assert.Equal(ASSEMBLY_NAME, finding.Owner));
		Assert.Equal(2, removed.Findings.Count(static finding => finding.Seam == FeatureSeams.CONFIG_RULE && finding.Owner == CORE_OWNER));
	}

	/// <summary>
	/// Verifies that the detection signatures go with the drivers: no platform of a host without the drivers carries the fingerprint of Huawei VRP, the keys of the platforms that were added are the only ones that do (the alias of VRP too, which resolves to the same
	/// platform), and a host that removed the drivers again has none.
	/// </summary>
	[Fact]
	public void TheDrivers_ThenRemove_PutTheFingerprintsInThePlatformsAndTakeThemOutAgain()
	{
		// Act
		HostView plain = Build(null);
		HostView vrp = Build(static drivers => drivers.AddHuaweiDriver());
		HostView vrpv8 = Build(static drivers => drivers.AddHuaweiVrpv8Driver());
		HostView both = Build(static drivers => drivers.AddHuaweiDrivers());
		HostView removed = Build(static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiDrivers());

		// Assert
		Assert.Empty(plain.DetectionHolders);
		Assert.Equal([VRP, ALIAS], vrp.DetectionHolders);
		Assert.Equal([VRPV8], vrpv8.DetectionHolders);
		Assert.Equal([VRP, ALIAS, VRPV8], both.DetectionHolders);
		Assert.Empty(removed.DetectionHolders);
	}

	/// <summary>
	/// Verifies that a call of an add verb from the builder of a credential domain writes one piece of information per driver that the drivers apply to every domain, once, and nothing else: the two configuration rules are put in force for the whole container through the
	/// scope of the default domain, so they add no finding of their own. The default builder writes none (see the test of the add record).
	/// </summary>
	/// <param name="verb">The name of the add verb.</param>
	/// <param name="keyList">The keys of the platforms that the verb adds, separated by commas.</param>
	[Theory]
	[InlineData("AddHuaweiDriver", "huawei")]
	[InlineData("AddHuaweiVrpv8Driver", "huawei_vrpv8")]
	[InlineData("AddHuaweiDrivers", "huawei,huawei_vrpv8")]
	public void TheAddVerbs_OnAKeyedBuilder_RecordOneInformationPerDriverThatItAppliesToEveryDomain(string verb, string keyList)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(keyList);
		string[] keys = keyList.Split(',');

		// Act
		HostView keyed = Build(drivers => AddByName(drivers, verb), KEY);

		// Assert
		Assert.Equal(keys.Length, keyed.Findings.Count);
		Assert.Equal(keys, keyed.Findings.Select(static finding => finding.Key).Order(StringComparer.Ordinal));
		Assert.All(keyed.Findings, static finding =>
		{
			Assert.Equal(FeatureSeverity.Information, finding.Severity);
			Assert.Equal(FeatureSeams.DRIVER, finding.Seam);
			Assert.Equal(KEY, finding.Domain);
			Assert.Equal(ASSEMBLY_NAME, finding.Owner);
			Assert.Contains("every credential domain", finding.Text, StringComparison.Ordinal);
		});
		Assert.All(keys, key => Assert.Contains(key, keyed.DeviceTypes));
	}

	/// <summary>
	/// Verifies the same for the pair of verbs: the add and the remove of both drivers from the builder of a credential domain write one piece of information each per driver, all about the drivers, and the rules that the verbs put in force and take out write none.
	/// </summary>
	[Fact]
	public void AddAndRemoveHuaweiDrivers_OnAKeyedBuilder_RecordOneInformationEachPerDriverAboutTheDriversOnly()
	{
		// Act
		HostView keyed = Build(static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiDrivers(), KEY);

		// Assert
		Assert.Equal(4, keyed.Findings.Count);
		Assert.All(keyed.Findings, static finding =>
		{
			Assert.Equal(FeatureSeverity.Information, finding.Severity);
			Assert.Equal(FeatureSeams.DRIVER, finding.Seam);
		});
		Assert.Equal([VRP, VRP, VRPV8, VRPV8], keyed.Findings.Select(static finding => finding.Key).Order(StringComparer.Ordinal));
		Assert.DoesNotContain(keyed.DeviceTypes, static type => type.StartsWith("huawei", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a host of another owner changes a driver of this package in place with the update verb of the drivers scope: the update moves the driver to another group (the group verb of the drivers scope finds it there and no longer in the old group), the
	/// description keeps what was attached to it (the port-state profile), and the call is recorded as an update under the owner of the host. This is the shape of a host that adds the default drivers and then customizes one of them.
	/// </summary>
	/// <param name="add">The name of the add verb.</param>
	/// <param name="key">The key of the platform that the add verb adds.</param>
	/// <param name="removedKeyList">The keys that leave the registry with the platform, separated by commas.</param>
	[Theory]
	[InlineData("AddHuaweiDriver", "huawei", "huawei,huawei_vrp")]
	[InlineData("AddHuaweiVrpv8Driver", "huawei_vrpv8", "huawei_vrpv8")]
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
		Assert.Equal(ASSEMBLY_NAME, KeyOf(oldGroupRemoved, key).DriverAssembly);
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
	[InlineData("AddHuaweiDriver", "huawei")]
	[InlineData("AddHuaweiVrpv8Driver", "huawei_vrpv8")]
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
		Assert.Equal(ASSEMBLY_NAME, KeyOf(host, key).DriverAssembly);
	}

	/// <summary>
	/// Verifies that the owner of a removal is the actor and never a filter: a host of another owner removes the driver of VRP by the key of the platform and the registry no longer holds it under either of its keys, and removes the driver of VRPv8 by its key. The two
	/// rules stay in force, as the verbs of the drivers scope that remove a driver never touch them.
	/// </summary>
	[Fact]
	public void Remove_ByAnotherOwner_RemovesTheDriversOfThisPackageAndLeavesTheRules()
	{
		// Act
		HostView vrp = Build(static drivers => drivers.AddHuaweiDriver().Remove(HOST_OWNER, VRP));
		HostView vrpv8 = Build(static drivers => drivers.AddHuaweiVrpv8Driver().Remove(HOST_OWNER, VRPV8));

		// Assert
		Assert.DoesNotContain(VRP, vrp.DeviceTypes);
		Assert.DoesNotContain(ALIAS, vrp.DeviceTypes);
		Assert.Contains(vrp.History, static record => record.Key == VRP && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
		Assert.Equal(2, vrp.Effective.Count(IsFamilyRule));
		Assert.Empty(vrp.Findings);
		Assert.DoesNotContain(VRPV8, vrpv8.DeviceTypes);
		Assert.Contains(vrpv8.History, static record => record.Key == VRPV8 && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
		Assert.Equal(2, vrpv8.Effective.Count(IsFamilyRule));
		Assert.Empty(vrpv8.Findings);
	}

	/// <summary>
	/// Verifies that the group verb of the drivers scope finds both drivers of this package in their own group, <c>Huawei</c>, whatever the owner that calls it, that the name of another group leaves them where they are, and that the rules stay in force after the removal
	/// by group (a documented limit: only the verb that removes both drivers withdraws them).
	/// </summary>
	[Fact]
	public void RemoveGroup_ByAnotherOwner_RemovesBothDriversByTheNameOfTheirGroupAndLeavesTheRules()
	{
		// Act
		HostView removed = Build(static drivers => drivers.AddHuaweiDrivers().RemoveGroup(HOST_OWNER, GROUP_NAME));
		HostView untouched = Build(static drivers => drivers.AddHuaweiDrivers().RemoveGroup(HOST_OWNER, "Edge"));

		// Assert
		Assert.DoesNotContain(removed.DeviceTypes, static type => type.StartsWith("huawei", StringComparison.Ordinal));
		Assert.Equal(2, removed.History.Count(static record => record.Seam == FeatureSeams.DRIVER && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER));
		Assert.Equal(2, removed.Effective.Count(IsFamilyRule));
		Assert.DoesNotContain(removed.History, static record => IsFamilyRule(record) && record.Action == FeatureAction.Removed);
		Assert.Equal(["huawei", "huawei_vrp", "huawei_vrpv8"], untouched.DeviceTypes.Where(static type => type.StartsWith("huawei", StringComparison.Ordinal)));
		Assert.DoesNotContain(untouched.History, static record => record.Action == FeatureAction.Removed);
	}

	/// <summary>
	/// Verifies that the group of the drivers is <c>Huawei</c>, the name that the group verb of the drivers scope finds the drivers by, and that the owner constant of the verbs is the full name of the assembly that defines them, as the owner of every package is.
	/// </summary>
	[Fact]
	public void GroupAndOwner_OfTheVerbs_AreHuaweiAndTheNameOfTheAssembly()
	{
		// Assert
		Assert.Equal("Huawei", HuaweiDriverExtensions.GROUP);
		Assert.Equal(ASSEMBLY_NAME, typeof(HuaweiDriverExtensions).Assembly.GetName().Name);
		Assert.Equal("GoldBull.NetTiller.Drivers.Huawei", HuaweiDriverExtensions.OWNER);
	}

	/// <summary>
	/// Verifies that an add verb on a host where another owner already holds the key of the platform is a start-up problem and adds nothing: the one finding, unfiltered, is the problem with the fixed text under the owner of this package, it is the one open problem,
	/// the effective driver of the key stays the one of the other owner, the log holds no add by this package for the key, and the options of the container refuse to start with the text of the problem. The three platform keys are tried, each with the verb that adds it.
	/// </summary>
	/// <param name="key">The key of the platform that another owner holds.</param>
	/// <param name="verb">The name of the add verb that adds the key.</param>
	[Theory]
	[InlineData("huawei", "AddHuaweiDriver")]
	[InlineData("huawei_vrpv8", "AddHuaweiVrpv8Driver")]
	public void TheAddVerbs_WhenAnotherOwnerHoldsTheKey_AreAStartupProblemAndAddNothing(string key, string verb)
	{
		// Arrange
		DriverDefinition foreign = key == VRP
			? new DriverDefinition("Edge", HuaweiPlatform.Descriptor, static _ => new HuaweiDriver())
			: new DriverDefinition("Edge", HuaweiVrpv8Platform.Descriptor, static _ => new HuaweiVrpv8Driver());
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
	/// Verifies that the verb that adds both drivers is a start-up problem for the one key that another owner holds and adds the other driver: another owner holds <c>huawei_vrpv8</c>, so the driver of VRP is added and the driver of VRPv8 is not, and the one finding is
	/// the problem about the key of VRPv8.
	/// </summary>
	[Fact]
	public void AddHuaweiDrivers_WhenAnotherOwnerHoldsTheVrpv8Key_AddsTheVrpDriverAndReportsTheProblem()
	{
		// Arrange
		DriverDefinition foreign = new("Edge", HuaweiVrpv8Platform.Descriptor, static _ => new HuaweiVrpv8Driver());
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(drivers => drivers.Add(HOST_OWNER, foreign).AddHuaweiDrivers());
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Act
		FeatureFinding problem = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.DRIVER, VRPV8, null, FeatureSeverity.Problem, ADDED_TEXT, ASSEMBLY_NAME), problem);
		Assert.Equal(ASSEMBLY_NAME, registry.Resolve(VRP).GetType().Assembly.GetName().Name);
		Assert.Equal(HOST_OWNER, Assert.Single(catalog.Effective, static record => record.Seam == FeatureSeams.DRIVER && record.Key == VRPV8).Owner);
	}

	/// <summary>
	/// Verifies that a platform that another owner registered under the alias of VRP, <c>huawei_vrp</c>, makes the add verb of VRP a start-up problem and adds no driver of VRP: the alias is a key of the registry like the platform name, so a name of the driver is taken, the
	/// one finding is the problem with the fixed text under the owner of this package for the key <c>huawei</c>, nothing of the package is added for it, and the options of the container refuse to start with the text of the problem.
	/// </summary>
	[Fact]
	public void AddHuaweiDriver_WhenAnotherOwnerHoldsTheAliasKey_IsAStartupProblem()
	{
		// Arrange
		DriverDefinition foreign = new("Edge", HuaweiPlatform.Descriptor with { Name = ALIAS, Aliases = [] }, static _ => new HuaweiDriver());
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(drivers => drivers.Add(HOST_OWNER, foreign).AddHuaweiDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		FeatureFinding problem = new(FeatureSeams.DRIVER, VRP, null, FeatureSeverity.Problem, NAME_TAKEN_TEXT, ASSEMBLY_NAME);
		Assert.Equal([problem], catalog.Findings);
		Assert.Equal([problem], catalog.OpenProblems);
		Assert.Equal(HOST_OWNER, Assert.Single(catalog.Effective, static record => record.Seam == FeatureSeams.DRIVER && record.Key == ALIAS).Owner);
		Assert.DoesNotContain(catalog.Effective, static record => record.Seam == FeatureSeams.DRIVER && record.Key == VRP);
		Assert.DoesNotContain(catalog.History, static record => record.Seam == FeatureSeams.DRIVER && record.Owner == ASSEMBLY_NAME);
		Assert.Equal([$"NetTiller feature problem on the seam 'driver' (key '{VRP}'): {NAME_TAKEN_TEXT}"], failure.Failures);
	}

	/// <summary>
	/// Verifies that a port-state profile added for the platform of a driver while the driver is registered is a start-up problem and changes nothing, because the description of the platform already holds a profile, and that the update verb of the profiles package replaces
	/// the profile without a problem: the one finding, unfiltered, is the problem with the fixed text under the owner of the profiles package for the key of the platform, the options of the container refuse to start with its text, and the profile read from the registry stays
	/// the one of the driver; with the update verb there is no finding and the read profile is the replacement. Both platforms are tried.
	/// </summary>
	/// <param name="key">The key of the platform.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrpv8")]
	public void AddPortStateProfile_ForThePlatformsOfTheDrivers_IsAStartupProblemAndTheUpdateVerbReplacesTheProfile(string key)
	{
		// Arrange
		PortStateProfile replacement = ProfileOf(key) with { EmptyReplyIsNotFound = true };
		ServiceCollection added = new();
		_ = added.AddNetTiller().ConfigureDrivers(drivers => drivers.AddHuaweiDrivers().AddPortStateProfile(key, replacement));
		ServiceCollection updated = new();
		_ = updated.AddNetTiller().ConfigureDrivers(drivers => drivers.AddHuaweiDrivers().UpdatePortStateProfile(key, replacement));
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
	/// Verifies that every verb checks its argument first and names it.
	/// </summary>
	[Fact]
	public void TheVerbs_OnANullBuilder_ThrowAndNameTheBuilder()
	{
		// Act
		string?[] names =
		[
			Assert.Throws<ArgumentNullException>(static () => HuaweiDriverExtensions.AddHuaweiDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => HuaweiDriverExtensions.RemoveHuaweiDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => HuaweiDriverExtensions.AddHuaweiVrpv8Driver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => HuaweiDriverExtensions.RemoveHuaweiVrpv8Driver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => HuaweiDriverExtensions.AddHuaweiDrivers(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => HuaweiDriverExtensions.RemoveHuaweiDrivers(null!)).ParamName,
		];

		// Assert
		Assert.Equal(6, names.Length);
		Assert.All(names, static name => Assert.Equal("drivers", name));
	}

	private static IDriversBuilder AddByName(IDriversBuilder drivers, string verb) => verb switch
	{
		"AddHuaweiDriver" => drivers.AddHuaweiDriver(),
		"AddHuaweiVrpv8Driver" => drivers.AddHuaweiVrpv8Driver(),
		"AddHuaweiDrivers" => drivers.AddHuaweiDrivers(),
		_ => throw new ArgumentOutOfRangeException(nameof(verb), verb, "Unknown add verb."),
	};

	private static IDriversBuilder RemoveByName(IDriversBuilder drivers, string verb) => verb switch
	{
		"RemoveHuaweiDriver" => drivers.RemoveHuaweiDriver(),
		"RemoveHuaweiVrpv8Driver" => drivers.RemoveHuaweiVrpv8Driver(),
		"RemoveHuaweiDrivers" => drivers.RemoveHuaweiDrivers(),
		_ => throw new ArgumentOutOfRangeException(nameof(verb), verb, "Unknown remove verb."),
	};

	private static bool IsFamilyRule(FeatureRecord record) =>
		record.Seam == FeatureSeams.CONFIG_RULE && record.Key.StartsWith("family-volatile-line.", StringComparison.Ordinal);

	private static KeyView KeyOf(HostView host, string key) => key switch
	{
		VRP => host.Vrp,
		ALIAS => host.Alias,
		VRPV8 => host.Vrpv8,
		_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown key."),
	};

	private static PortStateProfile ProfileOf(string key)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddHuaweiDrivers());
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();
		Assert.True(registry.TryGetPlatform(key, out PlatformDescriptor? platform));
		Assert.True(platform.TryGetExtension("port-state", out PortStateProfile? profile));
		return profile;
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
		string[] detectionHolders = [.. registry.DeviceTypes.Where(type => registry.TryGetPlatform(type, out PlatformDescriptor? described) && described.Detection.Any(static signature => string.Equals(signature.Command, FINGERPRINT_COMMAND, StringComparison.Ordinal))).Order(StringComparer.Ordinal)];
		Dictionary<string, bool> profiles = [];
		foreach (string type in (string[])[VRP, ALIAS, VRPV8])
		{
			profiles[type] = registry.TryGetPlatform(type, out PlatformDescriptor? platform) && platform.Extensions.ContainsKey("port-state");
		}

		return new HostView(
			[.. registry.DeviceTypes.Order(StringComparer.Ordinal)],
			KeyOf(registry, VRP),
			KeyOf(registry, ALIAS),
			KeyOf(registry, VRPV8),
			profiles,
			[.. catalog.History],
			[.. catalog.Effective],
			[.. catalog.Findings],
			detectionHolders);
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
		KeyView Vrp,
		KeyView Alias,
		KeyView Vrpv8,
		IReadOnlyDictionary<string, bool> PortStateProfiles,
		IReadOnlyList<FeatureRecord> History,
		IReadOnlyList<FeatureRecord> Effective,
		IReadOnlyList<FeatureFinding> Findings,
		IReadOnlyList<string> DetectionHolders)
	{
		public bool HasPortStateProfile(string key) => PortStateProfiles[key];
	}
}
