// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

public sealed partial class VyosVerbTests
{
	/// <summary>
	/// Verifies that a host of another owner changes the driver of this package in place with the update verb of the drivers scope: the update moves the driver to another group (the group verb of the drivers scope finds it there and no longer in the old group), the description
	/// keeps what was attached to it (the port-state profile and the fingerprints, under all three keys), and the call is recorded as an update under the owner of the host.
	/// </summary>
	[Fact]
	public void Update_ByAnotherOwner_ChangesTheGroupOfTheDriverAndKeepsWhatIsAttached()
	{
		// Act
		HostView oldGroupRemoved = Build(static drivers => drivers.AddVyosDriver().Update(HOST_OWNER, KEY, static definition => definition with { Group = "Edge" }).RemoveGroup(HOST_OWNER, GROUP_NAME));
		HostView newGroupRemoved = Build(static drivers => drivers.AddVyosDriver().Update(HOST_OWNER, KEY, static definition => definition with { Group = "Edge" }).RemoveGroup(HOST_OWNER, "Edge"));

		// Assert
		Assert.All(_threeKeys, key => Assert.Contains(key, oldGroupRemoved.DeviceTypes));
		Assert.Equal(ASSEMBLY_NAME, oldGroupRemoved.Keys[KEY].DriverAssembly);
		Assert.All(_threeKeys, key => Assert.True(oldGroupRemoved.HasPortStateProfile(key)));
		Assert.Equal(_threeKeys, oldGroupRemoved.DetectionHolders);
		Assert.Contains(oldGroupRemoved.History, static record => record.Key == KEY && record.Action == FeatureAction.Updated && record.Owner == HOST_OWNER);
		Assert.DoesNotContain(oldGroupRemoved.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.All(_threeKeys, key => Assert.DoesNotContain(key, newGroupRemoved.DeviceTypes));
		Assert.Contains(newGroupRemoved.History, static record => record.Key == KEY && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
	}

	/// <summary>
	/// Verifies that the driver keeps the owner that added it when another owner updates it: the verb of this package, called again, finds the driver its own and writes information that the driver was added before, never a problem about a driver of another owner.
	/// </summary>
	[Fact]
	public void AddVyosDriver_AfterAnotherOwnerUpdatedTheDriver_FindsTheDriverItsOwn()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddVyosDriver().Update(HOST_OWNER, KEY, static definition => definition with { Group = "Edge" }).AddVyosDriver());

		// Assert
		FeatureFinding finding = Assert.Single(host.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(ASSEMBLY_NAME, finding.Owner);
		Assert.Equal(KEY, finding.Key);
		Assert.Equal(ADDED_BEFORE_TEXT, finding.Text);
		Assert.Equal(ASSEMBLY_NAME, host.Keys[KEY].DriverAssembly);
	}

	/// <summary>
	/// Verifies that the owner of a removal is the actor and never a filter: a host of another owner removes the driver by the key of the platform, the registry no longer holds the three keys, and the fingerprints and the profile that hang on the description go with it. The two
	/// switches stay in force, as the verbs of the drivers scope that remove a driver never touch them.
	/// </summary>
	[Fact]
	public void Remove_ByAnotherOwner_RemovesTheDriverUnderAllThreeKeysWithItsFingerprintsAndProfileAndLeavesTheSwitches()
	{
		// Act
		HostView removed = Build(static drivers => drivers.AddVyosDriver().Remove(HOST_OWNER, KEY));

		// Assert
		Assert.All(_threeKeys, key => Assert.DoesNotContain(key, removed.DeviceTypes));
		Assert.Empty(removed.DetectionHolders);
		Assert.All(_threeKeys, key => Assert.False(removed.HasPortStateProfile(key)));
		Assert.Contains(removed.History, static record => record.Key == KEY && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
		Assert.Equal(2, removed.Effective.Count(IsAliasSwitch));
		Assert.Empty(removed.Findings);
	}

	/// <summary>
	/// Verifies the limit of the removal by key, as observed: the key of an alias is not the key of a driver, so the call removes nothing and the driver stays under all three keys with its fingerprints and its profile, together with the keys that have a protocol suffix and the key of
	/// another platform; none of them writes a record of a removal of the driver. A call with the alias is information.
	/// </summary>
	/// <param name="key">The key the host removes.</param>
	[Theory]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	[InlineData("vyos_ssh")]
	[InlineData("vyos_telnet")]
	[InlineData("frr")]
	[InlineData("linux")]
	public void Remove_ByAnotherOwner_WithAnotherKey_LeavesTheDriver(string key)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(key);

		// Act
		HostView host = Build(drivers => drivers.AddVyosDriver().Remove(HOST_OWNER, key));

		// Assert
		Assert.All(_threeKeys, name => Assert.Contains(name, host.DeviceTypes));
		Assert.All(_threeKeys, name => Assert.True(host.HasPortStateProfile(name)));
		Assert.Equal(_threeKeys, host.DetectionHolders);
		Assert.DoesNotContain(host.History, record => record.Key == KEY && record.Action == FeatureAction.Removed);
	}

	/// <summary>
	/// Verifies that the group verb of the drivers scope removes the driver by the name of its group, ignoring the letter case, under all three keys, and takes the fingerprints and the profile with it, and that the name of another group (also the group of the Linux and Frr
	/// drivers) removes nothing.
	/// </summary>
	[Fact]
	public void RemoveGroup_ByAnotherOwner_RemovesTheDriverByTheNameOfItsGroup()
	{
		// Act
		HostView removed = Build(static drivers => drivers.AddVyosDriver().RemoveGroup(HOST_OWNER, GROUP_NAME));
		HostView otherCase = Build(static drivers => drivers.AddVyosDriver().RemoveGroup(HOST_OWNER, "VYOS"));
		HostView untouched = Build(static drivers => drivers.AddVyosDriver().RemoveGroup(HOST_OWNER, "Edge"));
		HostView linuxGroup = Build(static drivers => drivers.AddVyosDriver().RemoveGroup(HOST_OWNER, "Linux"));
		HostView frrGroup = Build(static drivers => drivers.AddVyosDriver().RemoveGroup(HOST_OWNER, "Frr"));

		// Assert
		Assert.All(_threeKeys, key => Assert.DoesNotContain(key, removed.DeviceTypes));
		Assert.Empty(removed.DetectionHolders);
		Assert.All(_threeKeys, key => Assert.False(removed.HasPortStateProfile(key)));
		Assert.Equal(1, removed.History.Count(static record => record.Seam == FeatureSeams.DRIVER && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER));
		Assert.Equal(2, removed.Effective.Count(IsAliasSwitch));
		Assert.All(_threeKeys, key => Assert.DoesNotContain(key, otherCase.DeviceTypes));
		Assert.All(_threeKeys, key => Assert.Contains(key, untouched.DeviceTypes));
		Assert.DoesNotContain(untouched.History, static record => record.Action == FeatureAction.Removed);
		Assert.All(_threeKeys, key => Assert.Contains(key, linuxGroup.DeviceTypes));
		Assert.DoesNotContain(linuxGroup.History, static record => record.Action == FeatureAction.Removed);
		Assert.All(_threeKeys, key => Assert.Contains(key, frrGroup.DeviceTypes));
		Assert.DoesNotContain(frrGroup.History, static record => record.Action == FeatureAction.Removed);
	}

	/// <summary>
	/// Verifies, as observed, that the key of the removal is read without regard to letter case, as a device type is: the key <c>VYOS</c> removes the driver of the platform <c>vyos</c> under all three keys, with its fingerprints and its profile.
	/// </summary>
	[Fact]
	public void Remove_ByAnotherOwner_WithTheKeyInAnotherLetterCase_RemovesTheDriver()
	{
		// Act
		HostView removed = Build(static drivers => drivers.AddVyosDriver().Remove(HOST_OWNER, "VYOS"));

		// Assert
		Assert.All(_threeKeys, key => Assert.DoesNotContain(key, removed.DeviceTypes));
		Assert.Empty(removed.DetectionHolders);
		Assert.Contains(removed.History, static record => record.Key == KEY && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
	}

	/// <summary>
	/// Verifies the group and the owner of the verbs with literals: the group of the driver is <c>Vyos</c> and the owner is the full name of the assembly, so the group verb finds the driver by that name and the log names that owner.
	/// </summary>
	[Fact]
	public void GroupAndOwner_OfTheVerbs_AreVyosAndTheNameOfTheAssembly()
	{
		// Assert
		Assert.Equal("Vyos", VyosDriverExtensions.GROUP);
		Assert.Equal("GoldBull.NetTiller.Drivers.Vyos", VyosDriverExtensions.OWNER);
		Assert.Equal(VyosDriverExtensions.OWNER, typeof(VyosDriverExtensions).Assembly.GetName().Name);
		Assert.Equal("GoldBull.NetTiller.Drivers.Vyos", typeof(VyosDriverExtensions).Assembly.GetName().Name);
		Assert.Equal(VyosDriverExtensions.OWNER, VyosTemplateExtensions.OWNER);
	}

	/// <summary>
	/// Verifies that the add verb is a start-up problem when another owner holds the key, and adds neither the driver nor changes the holder: the one finding for the driver is the problem with the fixed text, the options of the container refuse to start with its text, and the
	/// holder stays the effective owner of the key.
	/// </summary>
	[Fact]
	public void AddVyosDriver_WhenAnotherOwnerHoldsTheKey_IsAStartupProblemAndAddsNoDriver()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.Add(HOST_OWNER, new DriverDefinition("Edge", VyosPlatform.Descriptor, static _ => new VyosDriver())).AddVyosDriver());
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
	/// Verifies, as observed, that the verb puts the two switches in force although another owner holds the key and the driver is not added: the switches are made by a call of their own, so the host that refuses to start still holds the two switch entries under the owner of the core.
	/// </summary>
	[Fact]
	public void AddVyosDriver_WhenAnotherOwnerHoldsTheKey_StillPutsTheAliasSwitchesInForce()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.Add(HOST_OWNER, new DriverDefinition("Edge", VyosPlatform.Descriptor, static _ => new VyosDriver())).AddVyosDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Act
		FeatureRecord[] switches = [.. catalog.Effective.Where(IsAliasSwitch)];

		// Assert
		Assert.Equal(2, switches.Length);
		Assert.All(switches, static record => Assert.Equal(CORE_OWNER, record.Owner));
	}

	/// <summary>
	/// Verifies, as observed, what the remove verb does when another owner holds the key: it removes the driver of that owner (the driver is found by the key of the platform, and the removal is not limited to the owner that calls it) under all three keys and writes no problem.
	/// </summary>
	[Fact]
	public void RemoveVyosDriver_WhenAnotherOwnerHoldsTheKey_RemovesThatDriverAndWritesNoProblem()
	{
		// Act
		HostView host = Build(static drivers => drivers.Add(HOST_OWNER, new DriverDefinition("Edge", VyosPlatform.Descriptor, static _ => new VyosDriver())).RemoveVyosDriver());

		// Assert
		Assert.All(_threeKeys, key => Assert.DoesNotContain(key, host.DeviceTypes));
		Assert.DoesNotContain(host.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.Contains(host.History, static record => record.Key == KEY && record.Action == FeatureAction.Removed && record.Owner == ASSEMBLY_NAME);
	}

	/// <summary>
	/// Verifies that a platform that another owner registered under an alias of VyOS makes the add verb a start-up problem and adds no driver: the alias is a key of the registry like the platform name, so a name of the driver is taken, the one finding is the problem with the fixed
	/// text under the owner of this package for the key <c>vyos</c>, nothing of the package is added for it, and the options of the container refuse to start with the text of the problem. Each of the two aliases is tried.
	/// </summary>
	/// <param name="alias">The alias that the other owner registers as the name of a platform.</param>
	[Theory]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public void AddVyosDriver_WhenAnotherOwnerHoldsAnAliasKey_IsAStartupProblem(string alias)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(alias);
		DriverDefinition foreign = new("Edge", VyosPlatform.Descriptor with { Name = alias, Aliases = [] }, static _ => new VyosDriver());
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(drivers => drivers.Add(HOST_OWNER, foreign).AddVyosDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		FeatureFinding problem = new(FeatureSeams.DRIVER, KEY, null, FeatureSeverity.Problem, NAME_TAKEN_TEXT, ASSEMBLY_NAME);
		Assert.Equal([problem], catalog.Findings);
		Assert.Equal([problem], catalog.OpenProblems);
		Assert.Equal(HOST_OWNER, Assert.Single(catalog.Effective, record => record.Seam == FeatureSeams.DRIVER && record.Key == alias).Owner);
		Assert.DoesNotContain(catalog.Effective, static record => record.Seam == FeatureSeams.DRIVER && record.Key == KEY);
		Assert.DoesNotContain(catalog.History, static record => record.Seam == FeatureSeams.DRIVER && record.Owner == ASSEMBLY_NAME);
		Assert.Equal([$"NetTiller feature problem on the seam 'driver' (key '{KEY}'): {NAME_TAKEN_TEXT}"], failure.Failures);
	}
}
