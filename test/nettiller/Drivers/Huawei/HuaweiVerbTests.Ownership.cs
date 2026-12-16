// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

public sealed partial class HuaweiVerbTests
{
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
}
