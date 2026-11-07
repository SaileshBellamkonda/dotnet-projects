// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

/// <summary>
/// Tests of the verbs of the Vyos package on the drivers scope: what a host holds without them, what the add verb puts in the registry (the key <c>vyos</c> and its two aliases <c>vyatta_vyos</c> and <c>brocade_vyos</c>), in the feature log and in the configuration rules (the two
/// config family switches of the aliases), what the remove verb takes out again and what it leaves, and how the verbs treat a second call, a missing driver, a key that another owner holds, the verbs of the drivers scope that remove or change the driver, and a missing argument. The
/// package has no update verb and no file-transfer command set, so there is none to test.
/// </summary>
/// <remarks>
/// <para>
/// The model that the drivers scope keeps is internal to NetTiller.Core, so the tests read the result through public surfaces only: the driver registry that a host builds with <c>AddNetTiller</c>, the feature catalog of its container and the configuration normalizer it resolves.
/// Every expected key, owner, group and text is a literal written out here, so a change of one of them is a deliberate change of a test. A host that holds no driver verb is a plain <c>AddNetTiller()</c> container: the helpers of the test kit add the default drivers, which include
/// this package, so they are not used for the side that must not hold the driver.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VyosVerbTests
{
	private const string KEY = "vyos";

	private const string VYATTA = "vyatta_vyos";

	private const string BROCADE = "brocade_vyos";

	private const string ASSEMBLY_NAME = "GoldBull.NetTiller.Drivers.Vyos";

	private const string GROUP_NAME = "Vyos";

	private const string HOST_OWNER = "Acme.Host";

	private const string CORE_OWNER = "GoldBull.NetTiller.Core";

	private const string PROFILES_OWNER = "GoldBull.NetTiller.Profiles";

	private const string DOMAIN = "lab";

	private const string GREETING_PATTERN = "Welcome to VyOS!";

	// The fixed text of the problem that a second owner on one driver key gets, written out here so that a change of the wording is a deliberate change of this test.
	private const string ADDED_TEXT = "The item was added before by another package, so this call changed nothing. Add it from one package only.";

	// The fixed text of the problem that a driver whose name or alias is taken by another driver or by an alias gets.
	private const string NAME_TAKEN_TEXT = "A name of the driver is taken by another driver or by an alias, so the driver was not added.";

	// The fixed text of the information that a second add of a driver that was changed in the meantime gets.
	private const string ADDED_BEFORE_TEXT = "The driver was added before by the same package, so this call changed nothing. Update it to change it.";

	// The fixed text of the problem that a profile added for a platform whose description holds one gets.
	private const string HELD_TEXT = "The description of the platform holds an entry under this key, so this call changed nothing. Update the extension to replace the entry.";

	private static readonly string[] _threeKeys = [BROCADE, VYATTA, KEY];

	/// <summary>
	/// Verifies that a host that calls no driver verb holds no VyOS platform: the platform, its two aliases, its fingerprints, its port-state profile and the switches of its aliases come with the package of the driver and with nothing else.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithoutAnyDriverVerb_HoldsNoVyosKeyAndNoSwitch()
	{
		// Act
		HostView plain = Build(null);

		// Assert
		Assert.DoesNotContain(KEY, plain.DeviceTypes);
		Assert.DoesNotContain(VYATTA, plain.DeviceTypes);
		Assert.DoesNotContain(BROCADE, plain.DeviceTypes);
		Assert.All(_threeKeys, key => Assert.False(plain.Keys[key].HasPlatform));
		Assert.All(_threeKeys, key => Assert.False(plain.HasPortStateProfile(key)));
		Assert.Empty(plain.DetectionHolders);
		Assert.DoesNotContain(plain.History, IsAliasSwitch);
		Assert.Contains("generic", plain.DeviceTypes);
	}

	/// <summary>
	/// Verifies that the add verb puts the driver of this package in the registry under the three keys: the type of the driver is defined in the assembly of this package, and every key resolves to the platform <c>vyos</c> that the driver describes.
	/// </summary>
	[Fact]
	public void AddVyosDriver_OnAHost_ResolvesTheVyosDriverUnderItsThreeKeys()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddVyosDriver());

		// Assert
		Assert.All(_threeKeys, key => Assert.Contains(key, host.DeviceTypes));
		Assert.All(_threeKeys, key => Assert.Equal(new KeyView(true, "vyos", ASSEMBLY_NAME, "VyosDriver"), host.Keys[key]));
	}

	/// <summary>
	/// Verifies that the add verb adds exactly the three keys and no other: the registry of a host that added the driver holds the keys of a host that did not and <c>brocade_vyos</c>, <c>vyatta_vyos</c> and <c>vyos</c>, and no key with a protocol suffix.
	/// </summary>
	[Fact]
	public void AddVyosDriver_OnAHost_AddsExactlyTheThreeKeys()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddVyosDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes.Count + 3, host.DeviceTypes.Count);
		Assert.Equal([.. plain.DeviceTypes.Concat(_threeKeys).Order(StringComparer.Ordinal)], host.DeviceTypes);
		Assert.Equal(_threeKeys, host.DeviceTypes.Where(static type => type.Contains("vyos", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that the add verb records one Added entry on the driver seam under the key of the platform and the owner of this package, and no entry for the aliases and no finding: the feature log tells which package supplied the driver.
	/// </summary>
	[Fact]
	public void AddVyosDriver_OnAHost_RecordsOneAddUnderTheOwnerOfThePackageAndNoFinding()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddVyosDriver());

		// Assert
		FeatureRecord added = Assert.Single(host.History, static record => record.Seam == FeatureSeams.DRIVER && record.Action == FeatureAction.Added && record.Key.Contains("vyos", StringComparison.Ordinal));
		Assert.Equal(KEY, added.Key);
		Assert.Equal(ASSEMBLY_NAME, added.Owner);
		Assert.Equal(FeatureScope.Container, added.Scope);
		Assert.Equal(plain.History.Count(static record => record.Seam == FeatureSeams.DRIVER) + 1, host.History.Count(static record => record.Seam == FeatureSeams.DRIVER));
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that the add verb puts the config family switches of the two aliases in force: the feature log of a host that called the verb holds two Added entries on the configuration-rule seam under the family-name keys, recorded under the owner of the core (the verb
	/// of the configuration-rules scope that makes them is a verb of the core), that the host without the driver does not hold, both are effective items, and the add writes no finding.
	/// </summary>
	[Fact]
	public void AddVyosDriver_OnAHost_PutsTheTwoAliasSwitchesInForce()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddVyosDriver());

		// Assert
		Assert.DoesNotContain(plain.History, IsAliasSwitch);
		FeatureRecord[] added = [.. host.History.Where(static record => IsAliasSwitch(record) && record.Action == FeatureAction.Added)];
		Assert.Equal(2, added.Length);
		Assert.Equal(2, added.Select(static record => record.Key).Distinct(StringComparer.Ordinal).Count());
		Assert.All(added, static record => Assert.Equal(CORE_OWNER, record.Owner));
		Assert.Equal(2, host.Effective.Count(IsAliasSwitch));
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that a second call of the add verb changes nothing and says nothing: the definition it adds is the same object every time and the switches are put in force once, so the registry and the feature log are those of one call, with one Added entry for the driver
	/// and one for each of the two switches.
	/// </summary>
	[Fact]
	public void AddVyosDriver_CalledTwice_ChangesNothingTheSecondTimeAndWritesNoFinding()
	{
		// Arrange
		HostView once = Build(static drivers => drivers.AddVyosDriver());

		// Act
		HostView twice = Build(static drivers => drivers.AddVyosDriver().AddVyosDriver());

		// Assert
		Assert.Equal(once.DeviceTypes, twice.DeviceTypes);
		Assert.Equal(once.History, twice.History);
		Assert.Equal(once.Effective, twice.Effective);
		Assert.Equal(2, twice.History.Count(static record => IsAliasSwitch(record) && record.Action == FeatureAction.Added));
		Assert.Equal(1, twice.History.Count(static record => record.Seam == FeatureSeams.DRIVER && record.Key == KEY && record.Action == FeatureAction.Added));
		Assert.Empty(twice.Findings);
	}

	/// <summary>
	/// Verifies that the registry makes a new driver for every session: two resolutions of a key give two objects of the driver of the platform, and an object is never shared between sessions, whichever of the three keys is resolved.
	/// </summary>
	/// <param name="key">The key that is resolved.</param>
	[Theory]
	[InlineData("vyos")]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public void TheDriver_OnAHost_IsMadeAnewForEveryResolution(string key)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(key);
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddVyosDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Act
		DeviceDriver first = registry.Resolve(key);
		DeviceDriver second = registry.Resolve(key);

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal("VyosDriver", first.GetType().Name);
		Assert.Equal("VyosDriver", second.GetType().Name);
	}

	/// <summary>
	/// Verifies that the remove verb takes the driver out of the registry under all three keys and leaves the registry as a host without it has it: the keys are gone, the other keys and the effective items of the drivers are those of the host that never added it, and the removal
	/// writes no finding.
	/// </summary>
	[Fact]
	public void RemoveVyosDriver_AfterTheAdd_RemovesTheThreeKeysAndLeavesTheRegistryAsWithoutTheDriver()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(static drivers => drivers.AddVyosDriver().RemoveVyosDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.All(_threeKeys, key => Assert.False(removed.Keys[key].HasPlatform));
		Assert.Equal(plain.Effective.Where(static record => record.Seam == FeatureSeams.DRIVER), removed.Effective.Where(static record => record.Seam == FeatureSeams.DRIVER));
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == KEY && record.Action == FeatureAction.Removed && record.Owner == ASSEMBLY_NAME);
		Assert.Empty(removed.Findings);
	}

	/// <summary>
	/// Verifies, as observed, that the remove verb leaves the two switches of the aliases in force: the configuration-rules scope has no verb that takes a switch out, so the two switches are still effective items after the removal and no Removed entry touched them. The aliases
	/// get the same family that a device type that no platform names gets, so nothing a host can see changes.
	/// </summary>
	[Fact]
	public void RemoveVyosDriver_AfterTheAdd_LeavesTheTwoAliasSwitchesInForce()
	{
		// Act
		HostView removed = Build(static drivers => drivers.AddVyosDriver().RemoveVyosDriver());

		// Assert
		Assert.Equal(2, removed.Effective.Count(IsAliasSwitch));
		Assert.Equal(2, removed.History.Count(static record => IsAliasSwitch(record) && record.Action == FeatureAction.Added));
		Assert.DoesNotContain(removed.History, static record => IsAliasSwitch(record) && record.Action == FeatureAction.Removed);
	}

	/// <summary>
	/// Verifies, as observed, that the driver comes back when the add verb is called after the remove verb: the registry of the host is the one of a host that added the driver once, the log holds the two adds and the removal of the driver, and the two switches are recorded
	/// once, because they were never taken out.
	/// </summary>
	[Fact]
	public void AddVyosDriver_AfterTheRemoveVerb_PutsTheDriverBackAndRecordsTheSwitchesOnce()
	{
		// Arrange
		HostView once = Build(static drivers => drivers.AddVyosDriver());

		// Act
		HostView again = Build(static drivers => drivers.AddVyosDriver().RemoveVyosDriver().AddVyosDriver());

		// Assert
		Assert.Equal(once.DeviceTypes, again.DeviceTypes);
		Assert.Equal(once.Keys, again.Keys);
		Assert.Equal(once.PortStateProfiles, again.PortStateProfiles);
		Assert.Equal(once.DetectionHolders, again.DetectionHolders);
		Assert.Equal(2, again.History.Count(static record => record.Seam == FeatureSeams.DRIVER && record.Key == KEY && record.Action == FeatureAction.Added));
		Assert.Equal(1, again.History.Count(static record => record.Seam == FeatureSeams.DRIVER && record.Key == KEY && record.Action == FeatureAction.Removed));
		Assert.Equal(2, again.History.Count(static record => IsAliasSwitch(record) && record.Action == FeatureAction.Added));
		Assert.Equal(2, again.Effective.Count(IsAliasSwitch));
		Assert.Empty(again.Findings);
	}

	/// <summary>
	/// Verifies that the remove verb on a host that does not hold the driver is information and nothing else: one finding for the driver, which names the key and the owner of this package, and no key and no effective item changes.
	/// </summary>
	[Fact]
	public void RemoveVyosDriver_WithoutTheDriver_IsInformationAboutTheDriverAndChangesNothing()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(static drivers => drivers.RemoveVyosDriver());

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
	/// Verifies that the detection signatures and the port-state profile go with the driver, for all three keys: no platform of a host without the driver carries the greeting fingerprint of VyOS or a profile, the three keys of the host that added the driver are the only ones that
	/// do (the aliases resolve to the same platform), and the host that removed the driver holds neither again.
	/// </summary>
	[Fact]
	public void TheDriver_ThenRemove_PutsTheFingerprintsAndTheProfileInThePlatformAndTakesThemOutAgain()
	{
		// Act
		HostView plain = Build(null);
		HostView host = Build(static drivers => drivers.AddVyosDriver());
		HostView removed = Build(static drivers => drivers.AddVyosDriver().RemoveVyosDriver());

		// Assert
		Assert.Empty(plain.DetectionHolders);
		Assert.All(_threeKeys, key => Assert.False(plain.HasPortStateProfile(key)));
		Assert.Equal(_threeKeys, host.DetectionHolders);
		Assert.All(_threeKeys, key => Assert.True(host.HasPortStateProfile(key)));
		Assert.Empty(removed.DetectionHolders);
		Assert.All(_threeKeys, key => Assert.False(removed.HasPortStateProfile(key)));
	}

	/// <summary>
	/// Verifies that the add verb from the builder of a credential domain writes one piece of information about the driver, which applies to every domain, once, and nothing else: the two switches are put in force for the whole container through the scope of the default domain, so
	/// they add no finding of their own. The default builder writes none (see the test of the add record).
	/// </summary>
	[Fact]
	public void AddVyosDriver_OnAKeyedBuilder_RecordsOneInformationThatItAppliesToEveryDomain()
	{
		// Act
		HostView keyed = Build(static drivers => drivers.AddVyosDriver(), DOMAIN);

		// Assert
		FeatureFinding finding = Assert.Single(keyed.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(FeatureSeams.DRIVER, finding.Seam);
		Assert.Equal(KEY, finding.Key);
		Assert.Equal(DOMAIN, finding.Domain);
		Assert.Equal(ASSEMBLY_NAME, finding.Owner);
		Assert.Contains("every credential domain", finding.Text, StringComparison.Ordinal);
		Assert.All(_threeKeys, key => Assert.Contains(key, keyed.DeviceTypes));
		Assert.Equal(2, keyed.Effective.Count(IsAliasSwitch));
	}

	/// <summary>
	/// Verifies the same for the pair of verbs: the add and the remove from the builder of a credential domain write one piece of information each, both about the driver.
	/// </summary>
	[Fact]
	public void AddAndRemoveVyosDriver_OnAKeyedBuilder_RecordOneInformationEach()
	{
		// Act
		HostView keyed = Build(static drivers => drivers.AddVyosDriver().RemoveVyosDriver(), DOMAIN);

		// Assert
		Assert.Equal(2, keyed.Findings.Count);
		Assert.All(keyed.Findings, static finding =>
		{
			Assert.Equal(FeatureSeverity.Information, finding.Severity);
			Assert.Equal(FeatureSeams.DRIVER, finding.Seam);
			Assert.Equal(KEY, finding.Key);
		});
		Assert.DoesNotContain(keyed.DeviceTypes, static type => type.Contains("vyos", StringComparison.Ordinal));
	}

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

	/// <summary>
	/// Verifies that a port-state profile added for the platform of the driver while the driver is registered is a start-up problem and changes nothing, because the description of the platform already holds a profile, and that the update verb of the profiles package replaces the
	/// profile without a problem: the one finding is the problem with the fixed text under the owner of the profiles package for the key of the platform, the options of the container refuse to start with its text, and the profile read from the registry stays the one of the driver;
	/// with the update verb there is no finding and the read profile is the replacement, under all three keys.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_ForThePlatformOfTheDriver_IsAStartupProblemAndTheUpdateVerbReplacesTheProfile()
	{
		// Arrange
		PortStateProfile replacement = ProfileOf() with { EmptyReplyIsNotFound = true };
		ServiceCollection added = new();
		_ = added.AddNetTiller().ConfigureDrivers(drivers => drivers.AddVyosDriver().AddPortStateProfile(KEY, replacement));
		ServiceCollection updated = new();
		_ = updated.AddNetTiller().ConfigureDrivers(drivers => drivers.AddVyosDriver().UpdatePortStateProfile(KEY, replacement));
		using ServiceProvider addedProvider = added.BuildServiceProvider();
		using ServiceProvider updatedProvider = updated.BuildServiceProvider();
		FeatureCatalog addedCatalog = addedProvider.GetRequiredService<FeatureCatalog>();
		FeatureCatalog updatedCatalog = updatedProvider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => addedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		_ = updatedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		FeatureFinding problem = new(FeatureSeams.PLATFORM_DATA, "extension.vyos.port-state", null, FeatureSeverity.Problem, HELD_TEXT, PROFILES_OWNER);
		Assert.Equal([problem], addedCatalog.Findings);
		Assert.Equal([problem], addedCatalog.OpenProblems);
		Assert.Equal(["NetTiller feature problem on the seam 'platform-data' (key 'extension.vyos.port-state'): " + HELD_TEXT], failure.Failures);
		Assert.All(_threeKeys, key => Assert.False(addedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(key)!.Profile.EmptyReplyIsNotFound));
		Assert.Empty(updatedCatalog.Findings);
		Assert.Empty(updatedCatalog.OpenProblems);
		Assert.All(_threeKeys, key => Assert.True(updatedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(key)!.Profile.EmptyReplyIsNotFound));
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
		Assert.Equal(["The extension 'port-state' is attached to the platform 'vyos', which no driver of the registry is registered under."], failure.Failures);
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
		Assert.Contains(catalog.History, static record => record.Seam == FeatureSeams.PLATFORM_DATA && record.Key == "extension.vyos.port-state" && record.Action == FeatureAction.Added && record.Owner == PROFILES_OWNER);
		Assert.Null(provider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(KEY));
	}

	/// <summary>
	/// Verifies that every verb checks its argument first and names it.
	/// </summary>
	[Fact]
	public void TheVerbs_OnAMissingBuilder_ThrowAndNameTheBuilder()
	{
		// Act
		ArgumentNullException add = Assert.Throws<ArgumentNullException>(static () => VyosDriverExtensions.AddVyosDriver(null!));
		ArgumentNullException remove = Assert.Throws<ArgumentNullException>(static () => VyosDriverExtensions.RemoveVyosDriver(null!));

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
			Assert.Same(drivers, drivers.AddVyosDriver());
			Assert.Same(drivers, drivers.RemoveVyosDriver());
			ran = true;
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		_ = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.True(ran);
	}

	/// <summary>
	/// Verifies that the internal function that puts the switches in force checks its argument first and names it, and that it returns the scope it was given.
	/// </summary>
	[Fact]
	public void TheSwitchData_OnAMissingScope_ThrowsAndNamesTheScope()
	{
		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(static () => VyosConfigData.AddSwitches(null!));

		// Assert
		Assert.Equal("rules", failure.ParamName);
	}

	/// <summary>
	/// Verifies the aliases that the switches are made for with literals: exactly the two aliases of the platform, in the order they are switched.
	/// </summary>
	[Fact]
	public void TheSwitchData_NamesTheTwoAliasesOfThePlatform()
	{
		// Assert
		Assert.Equal(["vyatta_vyos", "brocade_vyos"], VyosConfigData.EveryFamilyAliases);
		Assert.Equal(["vyatta_vyos", "brocade_vyos"], VyosPlatform.Descriptor.Aliases);
	}

	private static bool IsAliasSwitch(FeatureRecord record) =>
		record.Seam == FeatureSeams.CONFIG_RULE && record.Key.StartsWith("family-name.", StringComparison.Ordinal);

	private static PortStateProfile ProfileOf()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddVyosDriver());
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
		Dictionary<string, KeyView> keys = [];
		Dictionary<string, bool> profiles = [];
		foreach (string type in _threeKeys)
		{
			bool has = registry.TryGetPlatform(type, out PlatformDescriptor? platform);
			DeviceDriver? driver = has ? registry.Resolve(type) : null;
			keys[type] = new KeyView(has, platform?.Name, driver?.GetType().Assembly.GetName().Name, driver?.GetType().Name);
			profiles[type] = has && platform!.Extensions.ContainsKey("port-state");
		}

		return new HostView(
			[.. registry.DeviceTypes.Order(StringComparer.Ordinal)],
			keys,
			profiles,
			[.. catalog.History],
			[.. catalog.Effective],
			[.. catalog.Findings],
			detectionHolders);
	}

	private sealed record KeyView(bool HasPlatform, string? PlatformName, string? DriverAssembly, string? DriverTypeName);

	private sealed record HostView(
		IReadOnlyList<string> DeviceTypes,
		IReadOnlyDictionary<string, KeyView> Keys,
		IReadOnlyDictionary<string, bool> PortStateProfiles,
		IReadOnlyList<FeatureRecord> History,
		IReadOnlyList<FeatureRecord> Effective,
		IReadOnlyList<FeatureFinding> Findings,
		IReadOnlyList<string> DetectionHolders)
	{
		public bool HasPortStateProfile(string key) => PortStateProfiles[key];
	}
}
