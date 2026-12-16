// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

public sealed partial class CiscoVerbTests
{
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
}
