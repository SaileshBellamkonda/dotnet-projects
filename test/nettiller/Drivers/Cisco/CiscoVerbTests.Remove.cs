// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

public sealed partial class CiscoVerbTests
{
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
}
