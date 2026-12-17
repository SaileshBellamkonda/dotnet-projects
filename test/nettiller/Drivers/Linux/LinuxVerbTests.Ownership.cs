// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

public sealed partial class LinuxVerbTests
{
	/// <summary>
	/// Verifies that a host of another owner changes the driver of this package in place with the update verb of the drivers scope: the update moves the driver to another group (the group verb of the drivers scope finds it there and no longer in the old group), the description keeps
	/// what was attached to it (the port-state profile), and the call is recorded as an update under the owner of the host.
	/// </summary>
	[Fact]
	public void Update_ByAnotherOwner_ChangesTheGroupOfTheDriverAndKeepsWhatIsAttached()
	{
		// Act
		HostView oldGroupRemoved = Build(static drivers => drivers.AddLinuxDriver().Update(HOST_OWNER, KEY, static definition => definition with { Group = "Edge" }).RemoveGroup(HOST_OWNER, GROUP_NAME));
		HostView newGroupRemoved = Build(static drivers => drivers.AddLinuxDriver().Update(HOST_OWNER, KEY, static definition => definition with { Group = "Edge" }).RemoveGroup(HOST_OWNER, "Edge"));

		// Assert
		Assert.Contains(KEY, oldGroupRemoved.DeviceTypes);
		Assert.Equal(ASSEMBLY_NAME, oldGroupRemoved.Linux.DriverAssembly);
		Assert.True(oldGroupRemoved.HasPortStateProfile);
		Assert.Contains(oldGroupRemoved.History, static record => record.Key == KEY && record.Action == FeatureAction.Updated && record.Owner == HOST_OWNER);
		Assert.DoesNotContain(oldGroupRemoved.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.DoesNotContain(KEY, newGroupRemoved.DeviceTypes);
		Assert.Contains(newGroupRemoved.History, static record => record.Key == KEY && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
	}

	/// <summary>
	/// Verifies that the driver keeps the owner that added it when another owner updates it: the verb of this package, called again, finds the driver its own and writes information that the driver was added before, never a problem about a driver of another owner.
	/// </summary>
	[Fact]
	public void AddLinuxDriver_AfterAnotherOwnerUpdatedTheDriver_FindsTheDriverItsOwn()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddLinuxDriver().Update(HOST_OWNER, KEY, static definition => definition with { Group = "Edge" }).AddLinuxDriver());

		// Assert
		FeatureFinding finding = Assert.Single(host.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(ASSEMBLY_NAME, finding.Owner);
		Assert.Equal(KEY, finding.Key);
		Assert.Equal(ADDED_BEFORE_TEXT, finding.Text);
		Assert.Equal(ASSEMBLY_NAME, host.Linux.DriverAssembly);
	}

	/// <summary>
	/// Verifies that the owner of a removal is the actor and never a filter: a host of another owner removes the driver by the key of the platform, the registry no longer holds the key, and the command set goes with it.
	/// </summary>
	[Fact]
	public void Remove_ByAnotherOwner_RemovesTheDriverAndTheCommandSetOfThisPackage()
	{
		// Act
		HostView removed = Build(static drivers => drivers.AddLinuxDriver().Remove(HOST_OWNER, KEY));

		// Assert
		Assert.DoesNotContain(KEY, removed.DeviceTypes);
		Assert.False(removed.HasCommandSet);
		Assert.Contains(removed.History, static record => record.Key == KEY && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
		Assert.Contains(removed.History, static record => record.Key == COMMAND_SET_KEY && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
	}

	/// <summary>
	/// Verifies that the group verb of the drivers scope removes the driver by the name of its group, ignoring the letter case, and removes the command set with it, and that another group name removes nothing.
	/// </summary>
	[Fact]
	public void RemoveGroup_ByAnotherOwner_RemovesTheDriverByTheNameOfItsGroup()
	{
		// Act
		HostView removed = Build(static drivers => drivers.AddLinuxDriver().RemoveGroup(HOST_OWNER, GROUP_NAME));
		HostView otherCase = Build(static drivers => drivers.AddLinuxDriver().RemoveGroup(HOST_OWNER, "LINUX"));
		HostView untouched = Build(static drivers => drivers.AddLinuxDriver().RemoveGroup(HOST_OWNER, "Edge"));

		// Assert
		Assert.DoesNotContain(KEY, removed.DeviceTypes);
		Assert.False(removed.HasCommandSet);
		Assert.Equal(1, removed.History.Count(static record => record.Seam == FeatureSeams.DRIVER && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER));
		Assert.DoesNotContain(KEY, otherCase.DeviceTypes);
		Assert.Contains(KEY, untouched.DeviceTypes);
		Assert.True(untouched.HasCommandSet);
		Assert.DoesNotContain(untouched.History, static record => record.Action == FeatureAction.Removed);
	}

	/// <summary>
	/// Verifies the group and the owner of the verbs with literals: the group of the driver is <c>Linux</c> and the owner is the full name of the assembly, so the group verb finds the driver by that name and the log names that owner.
	/// </summary>
	[Fact]
	public void GroupAndOwner_OfTheVerbs_AreLinuxAndTheNameOfTheAssembly()
	{
		// Assert
		Assert.Equal("Linux", LinuxDriverExtensions.GROUP);
		Assert.Equal("GoldBull.NetTiller.Drivers.Linux", LinuxDriverExtensions.OWNER);
		Assert.Equal(LinuxDriverExtensions.OWNER, typeof(LinuxDriverExtensions).Assembly.GetName().Name);
		Assert.Equal("GoldBull.NetTiller.Drivers.Linux", typeof(LinuxDriverExtensions).Assembly.GetName().Name);
	}

	/// <summary>
	/// Verifies that the add verb is a start-up problem when another owner holds the key, and adds neither the driver nor changes the holder: the one finding for the driver is the problem with the fixed text, the options of the container refuse to start with its text, and the holder stays
	/// the effective owner of the key.
	/// </summary>
	[Fact]
	public void AddLinuxDriver_WhenAnotherOwnerHoldsTheKey_IsAStartupProblemAndAddsNoDriver()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.Add(HOST_OWNER, new DriverDefinition("Edge", LinuxPlatform.Descriptor, static _ => new LinuxDriver())).AddLinuxDriver());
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
	/// Verifies, as observed, what the add verb does with the command set when another owner holds the key of the driver: the command set is still added (the verb of the core adds it on its own account), so the host holds the command set of this package next to the driver of the other owner.
	/// </summary>
	[Fact]
	public void AddLinuxDriver_WhenAnotherOwnerHoldsTheKey_StillRegistersTheCommandSet()
	{
		// Act
		HostView host = Build(static drivers => drivers.Add(HOST_OWNER, new DriverDefinition("Edge", LinuxPlatform.Descriptor, static _ => new LinuxDriver())).AddLinuxDriver());

		// Assert
		Assert.True(host.HasCommandSet);
		Assert.Contains(host.History, static record => record.Seam == FeatureSeams.PLATFORM_DATA && record.Key == COMMAND_SET_KEY && record.Action == FeatureAction.Added);
		Assert.Contains(host.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == KEY && record.Owner == HOST_OWNER);
	}

	/// <summary>
	/// Verifies, as observed, that a command set of the same name that a host added before, with another instance, makes the add verb report a problem about the command set and still adds the driver: the problem has the fixed text, the command set stays the one of the host, and the options of the container refuse to start.
	/// </summary>
	[Fact]
	public void AddLinuxDriver_WhenTheHostHoldsAnotherCommandSetOfTheName_ReportsAProblemAndKeepsTheHeldSet()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddFileTransferCommandSet(new ForeignCommandSet()).AddLinuxDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		FeatureFinding problem = new(FeatureSeams.PLATFORM_DATA, COMMAND_SET_KEY, null, FeatureSeverity.Problem, OTHER_VALUE_TEXT, CORE_OWNER);
		Assert.Equal([problem], catalog.Findings);
		Assert.Equal([$"NetTiller feature problem on the seam 'platform-data' (key '{COMMAND_SET_KEY}'): {OTHER_VALUE_TEXT}"], failure.Failures);
		Assert.True(registry.TryGetFileTransferCommandSet("linux", out FileTransferCommandSet? held));
		Assert.IsType<ForeignCommandSet>(held);
		Assert.Equal(ASSEMBLY_NAME, registry.Resolve(KEY).GetType().Assembly.GetName().Name);
	}

	/// <summary>
	/// Verifies that a port-state profile added for the platform of the driver while the driver is registered is a start-up problem and changes nothing, because the description of the platform already holds a profile, and that the update verb of the profiles package replaces
	/// the profile without a problem.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_ForThePlatformOfTheDriver_IsAStartupProblemAndTheUpdateVerbReplacesTheProfile()
	{
		// Arrange
		PortStateProfile replacement = ProfileOf() with { EmptyReplyIsNotFound = true };
		ServiceCollection added = new();
		_ = added.AddNetTiller().ConfigureDrivers(drivers => drivers.AddLinuxDriver().AddPortStateProfile(KEY, replacement));
		ServiceCollection updated = new();
		_ = updated.AddNetTiller().ConfigureDrivers(drivers => drivers.AddLinuxDriver().UpdatePortStateProfile(KEY, replacement));
		using ServiceProvider addedProvider = added.BuildServiceProvider();
		using ServiceProvider updatedProvider = updated.BuildServiceProvider();
		FeatureCatalog addedCatalog = addedProvider.GetRequiredService<FeatureCatalog>();
		FeatureCatalog updatedCatalog = updatedProvider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => addedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		_ = updatedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		FeatureFinding problem = new(FeatureSeams.PLATFORM_DATA, "extension.linux.port-state", null, FeatureSeverity.Problem, HELD_TEXT, PROFILES_OWNER);
		Assert.Equal([problem], addedCatalog.Findings);
		Assert.Equal([problem], addedCatalog.OpenProblems);
		Assert.Equal(["NetTiller feature problem on the seam 'platform-data' (key 'extension.linux.port-state'): " + HELD_TEXT], failure.Failures);
		Assert.False(addedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(KEY)!.Profile.EmptyReplyIsNotFound);
		Assert.Empty(updatedCatalog.Findings);
		Assert.True(updatedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(KEY)!.Profile.EmptyReplyIsNotFound);
	}
}
