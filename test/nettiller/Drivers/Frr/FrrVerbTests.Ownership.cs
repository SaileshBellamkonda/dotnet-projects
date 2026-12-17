// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Frr;

public sealed partial class FrrVerbTests
{
	/// <summary>
	/// Verifies that a host of another owner changes the driver of this package in place with the update verb of the drivers scope: the update moves the driver to another group (the group verb of the drivers scope finds it there and no longer in the old group), the description
	/// keeps what was attached to it (the port-state profile and the fingerprints), and the call is recorded as an update under the owner of the host.
	/// </summary>
	[Fact]
	public void Update_ByAnotherOwner_ChangesTheGroupOfTheDriverAndKeepsWhatIsAttached()
	{
		// Act
		HostView oldGroupRemoved = Build(static drivers => drivers.AddFrrDriver().Update(HOST_OWNER, KEY, static definition => definition with { Group = "Edge" }).RemoveGroup(HOST_OWNER, GROUP_NAME));
		HostView newGroupRemoved = Build(static drivers => drivers.AddFrrDriver().Update(HOST_OWNER, KEY, static definition => definition with { Group = "Edge" }).RemoveGroup(HOST_OWNER, "Edge"));

		// Assert
		Assert.Contains(KEY, oldGroupRemoved.DeviceTypes);
		Assert.Equal(ASSEMBLY_NAME, oldGroupRemoved.Frr.DriverAssembly);
		Assert.True(oldGroupRemoved.HasPortStateProfile);
		Assert.Equal(["frr"], oldGroupRemoved.DetectionHolders);
		Assert.Contains(oldGroupRemoved.History, static record => record.Key == KEY && record.Action == FeatureAction.Updated && record.Owner == HOST_OWNER);
		Assert.DoesNotContain(oldGroupRemoved.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.DoesNotContain(KEY, newGroupRemoved.DeviceTypes);
		Assert.Contains(newGroupRemoved.History, static record => record.Key == KEY && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
	}

	/// <summary>
	/// Verifies that the driver keeps the owner that added it when another owner updates it: the verb of this package, called again, finds the driver its own and writes information that the driver was added before, never a problem about a driver of another owner.
	/// </summary>
	[Fact]
	public void AddFrrDriver_AfterAnotherOwnerUpdatedTheDriver_FindsTheDriverItsOwn()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddFrrDriver().Update(HOST_OWNER, KEY, static definition => definition with { Group = "Edge" }).AddFrrDriver());

		// Assert
		FeatureFinding finding = Assert.Single(host.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(ASSEMBLY_NAME, finding.Owner);
		Assert.Equal(KEY, finding.Key);
		Assert.Equal(ADDED_BEFORE_TEXT, finding.Text);
		Assert.Equal(ASSEMBLY_NAME, host.Frr.DriverAssembly);
	}

	/// <summary>
	/// Verifies that the owner of a removal is the actor and never a filter: a host of another owner removes the driver by the key of the platform, the registry no longer holds the key, and the fingerprints and the profile that hang on the description go with it.
	/// </summary>
	[Fact]
	public void Remove_ByAnotherOwner_RemovesTheDriverWithItsFingerprintsAndProfile()
	{
		// Act
		HostView removed = Build(static drivers => drivers.AddFrrDriver().Remove(HOST_OWNER, KEY));

		// Assert
		Assert.DoesNotContain(KEY, removed.DeviceTypes);
		Assert.Empty(removed.DetectionHolders);
		Assert.False(removed.HasPortStateProfile);
		Assert.Contains(removed.History, static record => record.Key == KEY && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
		Assert.Empty(removed.Findings);
	}

	/// <summary>
	/// Verifies the limit of the removal by key, as observed: another key, the key with a protocol suffix and the key of another platform leave the driver where it is, with its fingerprints and its profile, and write no record of a removal of the driver.
	/// </summary>
	/// <param name="key">The key the host removes.</param>
	[Theory]
	[InlineData("frr_ssh")]
	[InlineData("frr_telnet")]
	[InlineData("vyos")]
	[InlineData("linux")]
	public void Remove_ByAnotherOwner_WithAnotherKey_LeavesTheDriver(string key)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(key);

		// Act
		HostView host = Build(drivers => drivers.AddFrrDriver().Remove(HOST_OWNER, key));

		// Assert
		Assert.Contains(KEY, host.DeviceTypes);
		Assert.True(host.HasPortStateProfile);
		Assert.Equal(["frr"], host.DetectionHolders);
		Assert.DoesNotContain(host.History, record => record.Key == KEY && record.Action == FeatureAction.Removed);
	}

	/// <summary>
	/// Verifies that the group verb of the drivers scope removes the driver by the name of its group, ignoring the letter case, and takes the fingerprints and the profile with it, and that the name of another group removes nothing.
	/// </summary>
	[Fact]
	public void RemoveGroup_ByAnotherOwner_RemovesTheDriverByTheNameOfItsGroup()
	{
		// Act
		HostView removed = Build(static drivers => drivers.AddFrrDriver().RemoveGroup(HOST_OWNER, GROUP_NAME));
		HostView otherCase = Build(static drivers => drivers.AddFrrDriver().RemoveGroup(HOST_OWNER, "FRR"));
		HostView untouched = Build(static drivers => drivers.AddFrrDriver().RemoveGroup(HOST_OWNER, "Edge"));
		HostView linuxGroup = Build(static drivers => drivers.AddFrrDriver().RemoveGroup(HOST_OWNER, "Linux"));

		// Assert
		Assert.DoesNotContain(KEY, removed.DeviceTypes);
		Assert.Empty(removed.DetectionHolders);
		Assert.False(removed.HasPortStateProfile);
		Assert.Equal(1, removed.History.Count(static record => record.Seam == FeatureSeams.DRIVER && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER));
		Assert.DoesNotContain(KEY, otherCase.DeviceTypes);
		Assert.Contains(KEY, untouched.DeviceTypes);
		Assert.DoesNotContain(untouched.History, static record => record.Action == FeatureAction.Removed);
		Assert.Contains(KEY, linuxGroup.DeviceTypes);
		Assert.DoesNotContain(linuxGroup.History, static record => record.Action == FeatureAction.Removed);
	}

	/// <summary>
	/// Verifies, as observed, that the key of the removal is read without regard to letter case and white space around it, as a device type is: the key <c>FRR</c> removes the driver of the platform <c>frr</c>, with its fingerprints and its profile.
	/// </summary>
	[Fact]
	public void Remove_ByAnotherOwner_WithTheKeyInAnotherLetterCase_RemovesTheDriver()
	{
		// Act
		HostView removed = Build(static drivers => drivers.AddFrrDriver().Remove(HOST_OWNER, "FRR"));

		// Assert
		Assert.DoesNotContain(KEY, removed.DeviceTypes);
		Assert.Empty(removed.DetectionHolders);
		Assert.False(removed.HasPortStateProfile);
		Assert.Contains(removed.History, static record => record.Key == KEY && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
	}

	/// <summary>
	/// Verifies the group and the owner of the verbs with literals: the group of the driver is <c>Frr</c> and the owner is the full name of the assembly, so the group verb finds the driver by that name and the log names that owner.
	/// </summary>
	[Fact]
	public void GroupAndOwner_OfTheVerbs_AreFrrAndTheNameOfTheAssembly()
	{
		// Assert
		Assert.Equal("Frr", FrrDriverExtensions.GROUP);
		Assert.Equal("GoldBull.NetTiller.Drivers.Frr", FrrDriverExtensions.OWNER);
		Assert.Equal(FrrDriverExtensions.OWNER, typeof(FrrDriverExtensions).Assembly.GetName().Name);
		Assert.Equal("GoldBull.NetTiller.Drivers.Frr", typeof(FrrDriverExtensions).Assembly.GetName().Name);
	}

	/// <summary>
	/// Verifies that the add verb is a start-up problem when another owner holds the key, and adds neither the driver nor changes the holder: the one finding for the driver is the problem with the fixed text, the options of the container refuse to start with its text, and the
	/// holder stays the effective owner of the key.
	/// </summary>
	[Fact]
	public void AddFrrDriver_WhenAnotherOwnerHoldsTheKey_IsAStartupProblemAndAddsNoDriver()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.Add(HOST_OWNER, new DriverDefinition("Edge", FrrPlatform.Descriptor, static _ => new FrrDriver())).AddFrrDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		FeatureFinding problem = new(FeatureSeams.DRIVER, KEY, null, FeatureSeverity.Problem, ADDED_TEXT, ASSEMBLY_NAME);
		Assert.Equal([problem], catalog.Findings);
		Assert.Equal([problem], catalog.OpenProblems);
		Assert.Equal(HOST_OWNER, Assert.Single(catalog.Effective, static record => record.Seam == FeatureSeams.DRIVER && record.Key == KEY).Owner);
		Assert.DoesNotContain(catalog.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == KEY && record.Owner == ASSEMBLY_NAME);
		Assert.Equal([$"NetTiller feature problem on the seam 'driver' (key '{KEY}'): {ADDED_TEXT}"], failure.Failures);
	}

	/// <summary>
	/// Verifies, as observed, what the remove verb does when another owner holds the key: it removes the driver of that owner (the driver is found by the key of the platform, and the removal is not limited to the owner that calls it) and writes no problem.
	/// </summary>
	[Fact]
	public void RemoveFrrDriver_WhenAnotherOwnerHoldsTheKey_RemovesThatDriverAndWritesNoProblem()
	{
		// Act
		HostView host = Build(static drivers => drivers.Add(HOST_OWNER, new DriverDefinition("Edge", FrrPlatform.Descriptor, static _ => new FrrDriver())).RemoveFrrDriver());

		// Assert
		Assert.DoesNotContain(KEY, host.DeviceTypes);
		Assert.DoesNotContain(host.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.Contains(host.History, static record => record.Key == KEY && record.Action == FeatureAction.Removed && record.Owner == ASSEMBLY_NAME);
	}
}
