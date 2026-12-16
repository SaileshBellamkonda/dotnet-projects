// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Arista;

public sealed partial class AristaVerbTests
{
	/// <summary>
	/// Verifies that a host of another owner changes the driver of this package in place with the update verb of the drivers scope: the update moves the driver to another group (the group verb of the drivers scope finds it there and no longer in the old group), the
	/// description keeps what was attached to it (the port-state profile), and the call is recorded as an update under the owner of the host. This is the shape of a host that adds the default drivers and then customizes one of them.
	/// </summary>
	[Fact]
	public void Update_ByAnotherOwner_ChangesTheGroupOfTheDriverAndKeepsWhatIsAttached()
	{
		// Act
		HostView oldGroupRemoved = Build(static drivers => drivers.AddAristaDriver().Update(HOST_OWNER, DEVICE_TYPE, static definition => definition with { Group = "Edge" }).RemoveGroup(HOST_OWNER, GROUP_NAME));
		HostView newGroupRemoved = Build(static drivers => drivers.AddAristaDriver().Update(HOST_OWNER, DEVICE_TYPE, static definition => definition with { Group = "Edge" }).RemoveGroup(HOST_OWNER, "Edge"));

		// Assert
		Assert.Contains(DEVICE_TYPE, oldGroupRemoved.DeviceTypes);
		Assert.True(oldGroupRemoved.HasPortStateProfile);
		Assert.Equal(ASSEMBLY_NAME, oldGroupRemoved.Primary.DriverAssembly);
		Assert.Contains(oldGroupRemoved.History, static record => record.Key == DEVICE_TYPE && record.Action == FeatureAction.Updated && record.Owner == HOST_OWNER);
		Assert.DoesNotContain(oldGroupRemoved.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.DoesNotContain(DEVICE_TYPE, newGroupRemoved.DeviceTypes);
		Assert.Contains(newGroupRemoved.History, static record => record.Key == DEVICE_TYPE && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
	}

	/// <summary>
	/// Verifies that the driver keeps the owner that added it when another owner updates it: the verb of this package, called again, finds the driver its own and writes information that the driver was added before, never a problem about a driver of another owner.
	/// </summary>
	[Fact]
	public void AddAristaDriver_AfterAnotherOwnerUpdatedTheDriver_FindsTheDriverItsOwn()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddAristaDriver().Update(HOST_OWNER, DEVICE_TYPE, static definition => definition with { Group = "Edge" }).AddAristaDriver());

		// Assert
		FeatureFinding finding = Assert.Single(host.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(ASSEMBLY_NAME, finding.Owner);
		Assert.Equal(DEVICE_TYPE, finding.Key);
		Assert.DoesNotContain(host.Findings, static found => found.Severity == FeatureSeverity.Problem);
		Assert.Equal(ASSEMBLY_NAME, host.Primary.DriverAssembly);
	}

	/// <summary>
	/// Verifies that the owner of a removal is the actor and never a filter: a host of another owner removes the driver of this package by the key of the platform, the registry no longer holds it, and the three rules stay in force, because the verb of the core knows nothing of
	/// them (a documented limit: <see cref="AristaDriverExtensions.RemoveAristaDriver"/> withdraws them).
	/// </summary>
	[Fact]
	public void Remove_ByAnotherOwner_RemovesTheDriverOfThisPackageAndLeavesTheRules()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddAristaDriver().Remove(HOST_OWNER, DEVICE_TYPE));

		// Assert
		Assert.DoesNotContain(DEVICE_TYPE, host.DeviceTypes);
		Assert.Contains(host.History, static record => record.Key == DEVICE_TYPE && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
		Assert.Equal(3, host.Effective.Count(IsFamilyRule));
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that the group verb of the drivers scope finds the driver of this package in its own group, <c>Arista</c>, whatever the owner that calls it, that the name of another group leaves the driver where it is, and that the three rules stay in force either way.
	/// </summary>
	[Fact]
	public void RemoveGroup_ByAnotherOwner_RemovesTheDriverOfThisPackageByTheNameOfItsGroupAndLeavesTheRules()
	{
		// Act
		HostView removed = Build(static drivers => drivers.AddAristaDriver().RemoveGroup(HOST_OWNER, GROUP_NAME));
		HostView untouched = Build(static drivers => drivers.AddAristaDriver().RemoveGroup(HOST_OWNER, "Edge"));

		// Assert
		Assert.DoesNotContain(DEVICE_TYPE, removed.DeviceTypes);
		Assert.Contains(removed.History, static record => record.Key == DEVICE_TYPE && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
		Assert.Equal(3, removed.Effective.Count(IsFamilyRule));
		Assert.Contains(DEVICE_TYPE, untouched.DeviceTypes);
		Assert.DoesNotContain(untouched.History, static record => record.Action == FeatureAction.Removed);
		Assert.Equal(3, untouched.Effective.Count(IsFamilyRule));
	}

	/// <summary>
	/// Verifies that the add verb on a host where another owner already holds the key of the platform is a start-up problem and adds nothing: the one finding, unfiltered, is the problem with the fixed text under the owner of this package, it is the one open problem, the
	/// effective driver of the key stays the one of the other owner, the log holds no add of the driver by this package, and the options of the container refuse to start with the text of the problem.
	/// </summary>
	[Fact]
	public void AddAristaDriver_WhenAnotherOwnerHoldsTheKey_IsAStartupProblemAndAddsNoDriver()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.Add(HOST_OWNER, new DriverDefinition("Edge", AristaPlatform.Descriptor, static _ => new AristaDriver())).AddAristaDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		FeatureFinding problem = new(FeatureSeams.DRIVER, DEVICE_TYPE, null, FeatureSeverity.Problem, ADDED_TEXT, ASSEMBLY_NAME);
		Assert.Equal([problem], catalog.Findings);
		Assert.Equal([problem], catalog.OpenProblems);
		Assert.Equal(HOST_OWNER, Assert.Single(catalog.Effective, static record => record.Seam == FeatureSeams.DRIVER && record.Key == DEVICE_TYPE).Owner);
		Assert.DoesNotContain(catalog.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == DEVICE_TYPE && record.Owner == ASSEMBLY_NAME);
		Assert.Equal([$"NetTiller feature problem on the seam 'driver' (key '{DEVICE_TYPE}'): {ADDED_TEXT}"], failure.Failures);
	}

	/// <summary>
	/// Verifies that the verbs check their argument first and name it: the add verb and the remove verb both name the builder, and the two helpers that put the rules in force and take them out name the builder of the rules.
	/// </summary>
	[Fact]
	public void TheVerbs_OnANullBuilder_ThrowAndNameTheBuilder()
	{
		// Act
		ArgumentNullException add = Assert.Throws<ArgumentNullException>(static () => AristaDriverExtensions.AddAristaDriver(null!));
		ArgumentNullException remove = Assert.Throws<ArgumentNullException>(static () => AristaDriverExtensions.RemoveAristaDriver(null!));
		ArgumentNullException addRules = Assert.Throws<ArgumentNullException>(static () => AristaConfigData.AddRules(null!));
		ArgumentNullException removeRules = Assert.Throws<ArgumentNullException>(static () => AristaConfigData.RemoveRules(null!));

		// Assert
		Assert.Equal("drivers", add.ParamName);
		Assert.Equal("drivers", remove.ParamName);
		Assert.Equal("rules", addRules.ParamName);
		Assert.Equal("rules", removeRules.ParamName);
	}

	/// <summary>
	/// Verifies that the owner constant of the verbs is the full name of the assembly that defines them, as the owner of every package is, and that the templates of the package are added under the same owner.
	/// </summary>
	[Fact]
	public void Owner_OfTheVerbs_IsTheNameOfTheAssembly()
	{
		// Assert
		Assert.Equal(ASSEMBLY_NAME, typeof(AristaDriverExtensions).Assembly.GetName().Name);
		Assert.Equal("GoldBull.NetTiller.Drivers.Arista", AristaDriverExtensions.OWNER);
		Assert.Equal("GoldBull.NetTiller.Drivers.Arista", AristaTemplateExtensions.OWNER);
	}

	/// <summary>
	/// Verifies that the group constant of the verbs is <c>Arista</c>, the name that the group verb of the drivers scope finds the driver by.
	/// </summary>
	[Fact]
	public void Group_OfTheDriver_IsArista()
	{
		// Assert
		Assert.Equal("Arista", AristaDriverExtensions.GROUP);
	}
}
