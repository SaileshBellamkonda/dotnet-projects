// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Frr;

/// <summary>
/// Tests of the verbs of the Frr package on the drivers scope: what a host holds without them, what the add verb puts in the registry (the key <c>frr</c>, with no alias) and in the feature log, what the remove verb takes out again, and how the verbs treat a second call, a
/// missing driver, a key that another owner holds, the verbs of the drivers scope that remove or change the driver, and a missing argument. The package has no update verb and no file-transfer command set, so there is none to test.
/// </summary>
/// <remarks>
/// <para>
/// The model that the drivers scope keeps is internal to NetTiller.Core, so the tests read the result through public surfaces only: the driver registry that a host builds with <c>AddNetTiller</c>, and the feature catalog of its container. Every expected key, owner, group and
/// text is a literal written out here, so a change of one of them is a deliberate change of a test.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FrrVerbTests
{
	private const string KEY = "frr";

	private const string ASSEMBLY_NAME = "GoldBull.NetTiller.Drivers.Frr";

	private const string GROUP_NAME = "Frr";

	private const string HOST_OWNER = "Acme.Host";

	private const string PROFILES_OWNER = "GoldBull.NetTiller.Profiles";

	private const string DOMAIN = "lab";

	private const string GREETING_PATTERN = "Hello, this is FRRouting";

	// The fixed text of the problem that a second owner on one driver key gets, written out here so that a change of the wording is a deliberate change of this test.
	private const string ADDED_TEXT = "The item was added before by another package, so this call changed nothing. Add it from one package only.";

	// The fixed text of the information that a second add of a driver that was changed in the meantime gets.
	private const string ADDED_BEFORE_TEXT = "The driver was added before by the same package, so this call changed nothing. Update it to change it.";

	// The fixed text of the problem that a profile added for a platform whose description holds one gets.
	private const string HELD_TEXT = "The description of the platform holds an entry under this key, so this call changed nothing. Update the extension to replace the entry.";

	/// <summary>
	/// Verifies that a host that calls no driver verb holds no FRR platform: the platform, its fingerprints and its port-state profile come with the package of the driver and with nothing else.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithoutAnyDriverVerb_HoldsNoFrrPlatform()
	{
		// Act
		HostView plain = Build(null);

		// Assert
		Assert.DoesNotContain(KEY, plain.DeviceTypes);
		Assert.False(plain.Frr.HasPlatform);
		Assert.False(plain.HasPortStateProfile);
		Assert.Empty(plain.DetectionHolders);
		Assert.Contains("generic", plain.DeviceTypes);
	}

	/// <summary>
	/// Verifies that the add verb puts the driver of this package in the registry under its one key: the type of the driver is defined in the assembly of this package, and the platform is the one the driver describes.
	/// </summary>
	[Fact]
	public void AddFrrDriver_OnAHost_ResolvesTheFrrDriverUnderItsKey()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddFrrDriver());

		// Assert
		Assert.Contains(KEY, host.DeviceTypes);
		Assert.Equal(new KeyView(true, "frr", ASSEMBLY_NAME, "FrrDriver"), host.Frr);
	}

	/// <summary>
	/// Verifies that the add verb adds exactly one key and no alias: the registry of a host that added the driver holds the keys of a host that did not and <c>frr</c>, and no other (no key with a protocol suffix).
	/// </summary>
	[Fact]
	public void AddFrrDriver_OnAHost_AddsExactlyOneKey()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddFrrDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes.Count + 1, host.DeviceTypes.Count);
		Assert.Equal([.. plain.DeviceTypes.Concat([KEY]).Order(StringComparer.Ordinal)], host.DeviceTypes);
		Assert.Equal(["frr"], host.DeviceTypes.Where(static type => type.Contains("frr", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that the add verb records one Added entry on the driver seam under the key of the platform and the owner of this package, and nothing else: no entry of any other seam, and no finding.
	/// </summary>
	[Fact]
	public void AddFrrDriver_OnAHost_RecordsTheAddUnderTheOwnerOfThePackageAndNothingElse()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddFrrDriver());

		// Assert
		FeatureRecord added = Assert.Single(host.History, static record => record.Key == KEY);
		Assert.Equal(FeatureSeams.DRIVER, added.Seam);
		Assert.Equal(FeatureAction.Added, added.Action);
		Assert.Equal(ASSEMBLY_NAME, added.Owner);
		Assert.Equal(FeatureScope.Container, added.Scope);
		Assert.Equal(plain.History.Count + 1, host.History.Count);
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that the add verb adds nothing to the configuration rules: the platform applies every configuration family and so has no rule of its own, so no entry of the configuration-rule seam is recorded and none is an effective item.
	/// </summary>
	[Fact]
	public void AddFrrDriver_OnAHost_PutsNoConfigurationRuleInForce()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddFrrDriver());

		// Assert
		Assert.Contains(plain.Effective, static record => record.Seam == FeatureSeams.CONFIG_RULE);
		Assert.Equal(plain.History.Count(static record => record.Seam == FeatureSeams.CONFIG_RULE), host.History.Count(static record => record.Seam == FeatureSeams.CONFIG_RULE));
		Assert.Equal(plain.Effective.Where(static record => record.Seam == FeatureSeams.CONFIG_RULE), host.Effective.Where(static record => record.Seam == FeatureSeams.CONFIG_RULE));
		Assert.DoesNotContain(host.Effective, static record => record.Seam == FeatureSeams.CONFIG_RULE && record.Key.Contains("frr", StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>
	/// Verifies that the add verb adds no command set of a file transfer and no other platform data: the platform-data seam of a host that added the driver holds the records of a host that did not, and the registry holds no command set under the name of the platform.
	/// </summary>
	[Fact]
	public void AddFrrDriver_OnAHost_AddsNoCommandSetAndNoPlatformDataOtherThanTheDescription()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddFrrDriver());

		// Assert
		Assert.Equal(plain.History.Count(static record => record.Seam == FeatureSeams.PLATFORM_DATA), host.History.Count(static record => record.Seam == FeatureSeams.PLATFORM_DATA));
		Assert.False(host.HasCommandSet);
		Assert.False(plain.HasCommandSet);
	}

	/// <summary>
	/// Verifies that a second call of the add verb changes nothing and says nothing: the definition it adds is the same object every time, so the registry and the feature log are those of one call.
	/// </summary>
	[Fact]
	public void AddFrrDriver_CalledTwice_ChangesNothingTheSecondTimeAndWritesNoFinding()
	{
		// Arrange
		HostView plain = Build(null);
		HostView once = Build(static drivers => drivers.AddFrrDriver());

		// Act
		HostView twice = Build(static drivers => drivers.AddFrrDriver().AddFrrDriver());

		// Assert
		Assert.Equal(once.DeviceTypes, twice.DeviceTypes);
		Assert.Equal(once.History, twice.History);
		Assert.Equal(once.Effective, twice.Effective);
		Assert.Equal(plain.History.Count + 1, twice.History.Count);
		Assert.Empty(twice.Findings);
	}

	/// <summary>
	/// Verifies that the registry makes a new driver for every session: two resolutions of the key give two objects of the driver of the platform, and an object is never shared between sessions.
	/// </summary>
	[Fact]
	public void TheDriver_OnAHost_IsMadeAnewForEveryResolution()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddFrrDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Act
		DeviceDriver first = registry.Resolve(KEY);
		DeviceDriver second = registry.Resolve(KEY);

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal("FrrDriver", first.GetType().Name);
		Assert.Equal("FrrDriver", second.GetType().Name);
	}

	/// <summary>
	/// Verifies that the remove verb takes the driver out of the registry and leaves the registry as a host without it has it: the key is gone, and the other keys and the effective items are those of the host that never added it.
	/// </summary>
	[Fact]
	public void RemoveFrrDriver_AfterTheAdd_LeavesTheRegistryAsWithoutTheDriver()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(static drivers => drivers.AddFrrDriver().RemoveFrrDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.False(removed.Frr.HasPlatform);
		Assert.Equal(plain.Effective, removed.Effective);
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == KEY && record.Action == FeatureAction.Removed && record.Owner == ASSEMBLY_NAME);
		Assert.Empty(removed.Findings);
	}

	/// <summary>
	/// Verifies, as observed, that the driver comes back when the add verb is called after the remove verb: the registry of the host is the one of a host that added the driver once, and the log holds the two adds and the removal of the driver.
	/// </summary>
	[Fact]
	public void AddFrrDriver_AfterTheRemoveVerb_PutsTheDriverBack()
	{
		// Arrange
		HostView once = Build(static drivers => drivers.AddFrrDriver());

		// Act
		HostView again = Build(static drivers => drivers.AddFrrDriver().RemoveFrrDriver().AddFrrDriver());

		// Assert
		Assert.Equal(once.DeviceTypes, again.DeviceTypes);
		Assert.Equal(once.Frr, again.Frr);
		Assert.Equal(once.HasPortStateProfile, again.HasPortStateProfile);
		Assert.Equal(once.DetectionHolders, again.DetectionHolders);
		Assert.Equal(2, again.History.Count(static record => record.Action == FeatureAction.Added && record.Key == KEY));
		Assert.Equal(1, again.History.Count(static record => record.Action == FeatureAction.Removed && record.Key == KEY));
		Assert.Empty(again.Findings);
	}

	/// <summary>
	/// Verifies that the remove verb on a host that does not hold the driver is information and nothing else: one finding for the driver, which names the key and the owner of this package, and no key and no effective item changes.
	/// </summary>
	[Fact]
	public void RemoveFrrDriver_WithoutTheDriver_IsInformationAboutTheDriverAndChangesNothing()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(static drivers => drivers.RemoveFrrDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.Equal(plain.Effective, removed.Effective);
		Assert.Equal(plain.History.Count, removed.History.Count);
		FeatureFinding finding = Assert.Single(removed.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(FeatureSeams.DRIVER, finding.Seam);
		Assert.Equal(KEY, finding.Key);
		Assert.Equal(ASSEMBLY_NAME, finding.Owner);
	}

	/// <summary>
	/// Verifies that the detection signatures and the port-state profile go with the driver: no platform of a host without the driver carries the greeting fingerprint of FRRouting or a profile, the platform of the host that added the driver is the only one that does, and the host
	/// that removed the driver holds neither again.
	/// </summary>
	[Fact]
	public void TheDriver_ThenRemove_PutsTheFingerprintsAndTheProfileInThePlatformAndTakesThemOutAgain()
	{
		// Act
		HostView plain = Build(null);
		HostView host = Build(static drivers => drivers.AddFrrDriver());
		HostView removed = Build(static drivers => drivers.AddFrrDriver().RemoveFrrDriver());

		// Assert
		Assert.Empty(plain.DetectionHolders);
		Assert.False(plain.HasPortStateProfile);
		Assert.Equal(["frr"], host.DetectionHolders);
		Assert.True(host.HasPortStateProfile);
		Assert.Empty(removed.DetectionHolders);
		Assert.False(removed.HasPortStateProfile);
	}

	/// <summary>
	/// Verifies that the add verb from the builder of a credential domain writes one piece of information about the driver, which applies to every domain, once, and nothing else; the default builder writes none (see the test of the add record).
	/// </summary>
	[Fact]
	public void AddFrrDriver_OnAKeyedBuilder_RecordsOneInformationThatItAppliesToEveryDomain()
	{
		// Act
		HostView keyed = Build(static drivers => drivers.AddFrrDriver(), DOMAIN);

		// Assert
		FeatureFinding finding = Assert.Single(keyed.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(FeatureSeams.DRIVER, finding.Seam);
		Assert.Equal(KEY, finding.Key);
		Assert.Equal(DOMAIN, finding.Domain);
		Assert.Equal(ASSEMBLY_NAME, finding.Owner);
		Assert.Contains("every credential domain", finding.Text, StringComparison.Ordinal);
		Assert.Contains(KEY, keyed.DeviceTypes);
	}

	/// <summary>
	/// Verifies the same for the pair of verbs: the add and the remove from the builder of a credential domain write one piece of information each, both about the driver.
	/// </summary>
	[Fact]
	public void AddAndRemoveFrrDriver_OnAKeyedBuilder_RecordOneInformationEach()
	{
		// Act
		HostView keyed = Build(static drivers => drivers.AddFrrDriver().RemoveFrrDriver(), DOMAIN);

		// Assert
		Assert.Equal(2, keyed.Findings.Count);
		Assert.All(keyed.Findings, static finding =>
		{
			Assert.Equal(FeatureSeverity.Information, finding.Severity);
			Assert.Equal(FeatureSeams.DRIVER, finding.Seam);
			Assert.Equal(KEY, finding.Key);
		});
		Assert.DoesNotContain(keyed.DeviceTypes, static type => type == KEY);
	}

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

	/// <summary>
	/// Verifies that a port-state profile added for the platform of the driver while the driver is registered is a start-up problem and changes nothing, because the description of the platform already holds a profile, and that the update verb of the profiles package replaces the
	/// profile without a problem.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_ForThePlatformOfTheDriver_IsAStartupProblemAndTheUpdateVerbReplacesTheProfile()
	{
		// Arrange
		PortStateProfile replacement = ProfileOf() with { ManagementInterfacePatterns = [] };
		ServiceCollection added = new();
		_ = added.AddNetTiller().ConfigureDrivers(drivers => drivers.AddFrrDriver().AddPortStateProfile(KEY, replacement));
		ServiceCollection updated = new();
		_ = updated.AddNetTiller().ConfigureDrivers(drivers => drivers.AddFrrDriver().UpdatePortStateProfile(KEY, replacement));
		using ServiceProvider addedProvider = added.BuildServiceProvider();
		using ServiceProvider updatedProvider = updated.BuildServiceProvider();
		FeatureCatalog addedCatalog = addedProvider.GetRequiredService<FeatureCatalog>();
		FeatureCatalog updatedCatalog = updatedProvider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => addedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		_ = updatedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		FeatureFinding problem = new(FeatureSeams.PLATFORM_DATA, "extension.frr.port-state", null, FeatureSeverity.Problem, HELD_TEXT, PROFILES_OWNER);
		Assert.Equal([problem], addedCatalog.Findings);
		Assert.Equal([problem], addedCatalog.OpenProblems);
		Assert.Equal(["NetTiller feature problem on the seam 'platform-data' (key 'extension.frr.port-state'): " + HELD_TEXT], failure.Failures);
		Assert.Equal([@"^eth0(?:\.\d+)?$"], addedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(KEY)!.Profile.ManagementInterfacePatterns);
		Assert.Empty(updatedCatalog.Findings);
		Assert.Empty(updatedCatalog.OpenProblems);
		Assert.Empty(updatedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(KEY)!.Profile.ManagementInterfacePatterns);
	}

	/// <summary>
	/// Verifies, as observed, what a port-state profile added for the platform of a host that did not add the driver does: the feature log records the add and no problem, the options of the container refuse to start with the fixed message of the registry that no driver is
	/// registered under the platform, and the registry holds no profile for the key.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_ForThePlatformWithoutTheDriver_IsRefusedWhenTheOptionsStart()
	{
		// Arrange
		PortStateProfile profile = ProfileOf();
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(drivers => drivers.AddPortStateProfile(KEY, profile));
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException? failure = Record.Exception(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value) as OptionsValidationException;

		// Assert
		Assert.NotNull(failure);
		Assert.Equal(["The extension 'port-state' is attached to the platform 'frr', which no driver of the registry is registered under."], failure.Failures);
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
		Assert.Contains(catalog.History, static record => record.Seam == FeatureSeams.PLATFORM_DATA && record.Key == "extension.frr.port-state" && record.Action == FeatureAction.Added && record.Owner == PROFILES_OWNER);
		Assert.Null(provider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(KEY));
	}

	/// <summary>
	/// Verifies that every verb checks its argument first and names it.
	/// </summary>
	[Fact]
	public void TheVerbs_OnAMissingBuilder_ThrowAndNameTheBuilder()
	{
		// Act
		ArgumentNullException add = Assert.Throws<ArgumentNullException>(static () => FrrDriverExtensions.AddFrrDriver(null!));
		ArgumentNullException remove = Assert.Throws<ArgumentNullException>(static () => FrrDriverExtensions.RemoveFrrDriver(null!));

		// Assert
		Assert.Equal("drivers", add.ParamName);
		Assert.Equal("drivers", remove.ParamName);
	}

	/// <summary>
	/// Verifies that each verb returns the builder it was given, so the calls chain.
	/// </summary>
	[Fact]
	public void TheVerbs_Return_TheBuilderTheyWereGiven()
	{
		// Arrange
		ServiceCollection services = new();
		bool ran = false;
		_ = services.AddNetTiller().ConfigureDrivers(drivers =>
		{
			Assert.Same(drivers, drivers.AddFrrDriver());
			Assert.Same(drivers, drivers.RemoveFrrDriver());
			ran = true;
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		_ = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.True(ran);
	}

	private static PortStateProfile ProfileOf()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddFrrDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();
		Assert.True(registry.TryGetPlatform(KEY, out PlatformDescriptor? platform));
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
		string[] detectionHolders = [.. registry.DeviceTypes.Where(type => registry.TryGetPlatform(type, out PlatformDescriptor? described) && described.Detection.Any(static signature => string.Equals(signature.Pattern, GREETING_PATTERN, StringComparison.Ordinal))).Order(StringComparer.Ordinal)];
		bool has = registry.TryGetPlatform(KEY, out PlatformDescriptor? platform);
		DeviceDriver? driver = has ? registry.Resolve(KEY) : null;
		KeyView view = new(has, platform?.Name, driver?.GetType().Assembly.GetName().Name, driver?.GetType().Name);

		return new HostView(
			[.. registry.DeviceTypes.Order(StringComparer.Ordinal)],
			view,
			has && platform!.Extensions.ContainsKey("port-state"),
			registry.TryGetFileTransferCommandSet(KEY, out _),
			[.. catalog.History],
			[.. catalog.Effective],
			[.. catalog.Findings],
			detectionHolders);
	}

	private sealed record KeyView(bool HasPlatform, string? PlatformName, string? DriverAssembly, string? DriverTypeName);

	private sealed record HostView(
		IReadOnlyList<string> DeviceTypes,
		KeyView Frr,
		bool HasPortStateProfile,
		bool HasCommandSet,
		IReadOnlyList<FeatureRecord> History,
		IReadOnlyList<FeatureRecord> Effective,
		IReadOnlyList<FeatureFinding> Findings,
		IReadOnlyList<string> DetectionHolders);
}
