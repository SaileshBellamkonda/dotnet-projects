// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

public sealed partial class HuaweiVerbTests
{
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
}
