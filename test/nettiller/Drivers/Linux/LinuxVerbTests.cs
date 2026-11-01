// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// Tests of the verbs of the Linux package on the drivers scope: what a host holds without them, what the add verb puts in the registry (the key <c>linux</c>, with no alias, and the command set of the file transfer) and in the feature log, what the remove verb takes out again,
/// what the update verb changes (the command that reads the configuration) and keeps, and how the verbs treat a second call, a missing driver, a key that another owner holds and a missing argument.
/// </summary>
/// <remarks>
/// <para>
/// The model that the drivers scope keeps is internal to NetTiller.Core, so the tests read the result through public surfaces only: the driver registry that a host builds with <c>AddNetTiller</c>, and the feature catalog of its container. Every expected key, owner, group and
/// text is a literal written out here, so a change of one of them is a deliberate change of a test.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LinuxVerbTests
{
	private const string KEY = "linux";

	private const string ASSEMBLY_NAME = "GoldBull.NetTiller.Drivers.Linux";

	private const string GROUP_NAME = "Linux";

	private const string HOST_OWNER = "Acme.Host";

	private const string CORE_OWNER = "GoldBull.NetTiller.Core";

	private const string PROFILES_OWNER = "GoldBull.NetTiller.Profiles";

	private const string COMMAND_SET_KEY = "command-set.linux";

	private const string DOMAIN = "lab";

	private const string SSHD_CONFIG_COMMAND = "cat /etc/ssh/sshd_config";

	// The fixed text of the problem that a second owner on one driver key gets, written out here so that a change of the wording is a deliberate change of this test.
	private const string ADDED_TEXT = "The item was added before by another package, so this call changed nothing. Add it from one package only.";

	// The fixed text of the information that a second add of a driver that was changed in the meantime gets.
	private const string ADDED_BEFORE_TEXT = "The driver was added before by the same package, so this call changed nothing. Update it to change it.";

	// The fixed text of the problem that an update of a driver that is not there gets.
	private const string NOTHING_TO_UPDATE_TEXT = "There was nothing to update, so this call changed nothing.";

	// The fixed text of the problem that an item that is there with another value gets from the same owner.
	private const string OTHER_VALUE_TEXT = "The item is there with another value, so this call changed nothing. Update it to change it.";

	// The fixed text of the problem that a profile added for a platform whose description holds one gets.
	private const string HELD_TEXT = "The description of the platform holds an entry under this key, so this call changed nothing. Update the extension to replace the entry.";

	/// <summary>
	/// Verifies that a host that calls no driver verb holds no Linux platform and no command set of a file transfer to a Linux host: the platform and its command set come with the package of the driver and with nothing else.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithoutAnyDriverVerb_HoldsNoLinuxPlatformAndNoCommandSet()
	{
		// Act
		HostView plain = Build(null);

		// Assert
		Assert.DoesNotContain(KEY, plain.DeviceTypes);
		Assert.False(plain.Linux.HasPlatform);
		Assert.False(plain.HasCommandSet);
		Assert.Contains("generic", plain.DeviceTypes);
	}

	/// <summary>
	/// Verifies that the add verb puts the driver of this package in the registry under its one key: the type of the driver is defined in the assembly of this package, and the platform is the one the driver describes.
	/// </summary>
	[Fact]
	public void AddLinuxDriver_OnAHost_ResolvesTheLinuxDriverUnderItsKey()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddLinuxDriver());

		// Assert
		Assert.Contains(KEY, host.DeviceTypes);
		Assert.Equal(new KeyView(true, "linux", ASSEMBLY_NAME, "LinuxDriver"), host.Linux);
	}

	/// <summary>
	/// Verifies that the add verb adds exactly one key and no alias: the registry of a host that added the driver holds the keys of a host that did not and <c>linux</c>, and no other.
	/// </summary>
	[Fact]
	public void AddLinuxDriver_OnAHost_AddsExactlyOneKey()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddLinuxDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes.Count + 1, host.DeviceTypes.Count);
		Assert.Equal([.. plain.DeviceTypes.Concat([KEY]).Order(StringComparer.Ordinal)], host.DeviceTypes);
		Assert.Equal(["linux"], host.DeviceTypes.Where(static type => type.Contains("linux", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that the add verb registers the command set of the file transfer with the driver: the registry holds a command set of the platform name <c>linux</c> that is the one of this package, and the host without the verb holds none.
	/// </summary>
	[Fact]
	public void AddLinuxDriver_OnAHost_RegistersTheCommandSetOfTheFileTransferWithTheDriver()
	{
		// Act
		HostView plain = Build(null);
		HostView host = Build(static drivers => drivers.AddLinuxDriver());

		// Assert
		Assert.False(plain.HasCommandSet);
		Assert.True(host.HasCommandSet);
		Assert.Equal(new CommandSetView("linux", ASSEMBLY_NAME, "LinuxFileTransferCommandSet", "/var/tmp"), host.CommandSet);
	}

	/// <summary>
	/// Verifies that the add verb records one Added entry on the driver seam under the key of the platform and the owner of this package, and one on the platform-data seam for the command set under the key of the set and the owner of the core (the verb of the drivers scope that
	/// adds a command set is the verb of the core), and writes no finding.
	/// </summary>
	[Fact]
	public void AddLinuxDriver_OnAHost_RecordsTheAddOfTheDriverAndOfTheCommandSet()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddLinuxDriver());

		// Assert
		FeatureRecord driver = Assert.Single(host.History, static record => record.Seam == FeatureSeams.DRIVER);
		Assert.Equal(KEY, driver.Key);
		Assert.Equal(FeatureAction.Added, driver.Action);
		Assert.Equal(ASSEMBLY_NAME, driver.Owner);
		Assert.Equal(FeatureScope.Container, driver.Scope);
		FeatureRecord commandSet = Assert.Single(host.History, static record => record.Seam == FeatureSeams.PLATFORM_DATA);
		Assert.Equal(COMMAND_SET_KEY, commandSet.Key);
		Assert.Equal(FeatureAction.Added, commandSet.Action);
		Assert.Equal(CORE_OWNER, commandSet.Owner);
		Assert.Equal(FeatureScope.Container, commandSet.Scope);
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that the add verb adds nothing to the configuration rules: the platform applies no configuration pattern of its own, so no entry of the configuration-rule seam is recorded and none is an effective item.
	/// </summary>
	[Fact]
	public void AddLinuxDriver_OnAHost_PutsNoConfigurationRuleInForce()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddLinuxDriver());

		// Assert
		Assert.Equal(plain.History.Count(static record => record.Seam == FeatureSeams.CONFIG_RULE), host.History.Count(static record => record.Seam == FeatureSeams.CONFIG_RULE));
		Assert.Equal(plain.Effective.Count(static record => record.Seam == FeatureSeams.CONFIG_RULE), host.Effective.Count(static record => record.Seam == FeatureSeams.CONFIG_RULE));
	}

	/// <summary>
	/// Verifies that a second call of the add verb changes nothing and says nothing: the definition it adds is the same object every time and the command set is one instance, so the registry and the feature log are those of one call.
	/// </summary>
	[Fact]
	public void AddLinuxDriver_CalledTwice_ChangesNothingTheSecondTimeAndWritesNoFinding()
	{
		// Arrange
		HostView plain = Build(null);
		HostView once = Build(static drivers => drivers.AddLinuxDriver());

		// Act
		HostView twice = Build(static drivers => drivers.AddLinuxDriver().AddLinuxDriver());

		// Assert
		Assert.Equal(once.DeviceTypes, twice.DeviceTypes);
		Assert.Equal(once.History, twice.History);
		Assert.Equal(once.Effective, twice.Effective);
		Assert.Equal(plain.History.Count + 2, twice.History.Count);
		Assert.Empty(twice.Findings);
		Assert.Equal(once.CommandSet, twice.CommandSet);
	}

	/// <summary>
	/// Verifies that the registry makes a new driver for every session: two resolutions of the key give two objects of the driver of the platform, and an object is never shared between sessions.
	/// </summary>
	[Fact]
	public void TheDriver_OnAHost_IsMadeAnewForEveryResolution()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddLinuxDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Act
		DeviceDriver first = registry.Resolve(KEY);
		DeviceDriver second = registry.Resolve(KEY);

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal("LinuxDriver", first.GetType().Name);
		Assert.Equal("LinuxDriver", second.GetType().Name);
	}

	/// <summary>
	/// Verifies that the remove verb takes the driver and the command set of the file transfer out of the registry and leaves the registry as a host without them has it: the key is gone, the command set is gone, and the other keys are those of the host that never added them.
	/// </summary>
	[Fact]
	public void RemoveLinuxDriver_AfterTheAdd_LeavesTheRegistryAsWithoutTheDriver()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(static drivers => drivers.AddLinuxDriver().RemoveLinuxDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.False(removed.Linux.HasPlatform);
		Assert.False(removed.HasCommandSet);
		Assert.Equal(plain.Effective, removed.Effective);
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == KEY && record.Action == FeatureAction.Removed && record.Owner == ASSEMBLY_NAME);
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.PLATFORM_DATA && record.Key == COMMAND_SET_KEY && record.Action == FeatureAction.Removed && record.Owner == ASSEMBLY_NAME);
	}

	/// <summary>
	/// Verifies, as observed, that the driver and the command set come back when the add verb is called after the remove verb, and that the update does not: the add verb puts back the definition of the package, so a command that the update verb gave is gone with the removal,
	/// and the registry of the host is the one of a host that added the driver once.
	/// </summary>
	[Fact]
	public void AddLinuxDriver_AfterTheRemoveVerb_PutsTheDriverAndTheCommandSetBackWithoutTheEarlierUpdate()
	{
		// Arrange
		HostView once = Build(static drivers => drivers.AddLinuxDriver());
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddLinuxDriver().UpdateLinuxDriver(static options => options.RunningConfigCommand = SSHD_CONFIG_COMMAND).RemoveLinuxDriver().AddLinuxDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Act
		HostView again = Build(static drivers => drivers.AddLinuxDriver().RemoveLinuxDriver().AddLinuxDriver());
		string? command = registry.Resolve(KEY).GetConfigCommand(ConfigSource.Running);

		// Assert
		Assert.Equal(once.DeviceTypes, again.DeviceTypes);
		Assert.Equal(once.Linux, again.Linux);
		Assert.Equal(once.CommandSet, again.CommandSet);
		Assert.Equal(once.HasPortStateProfile, again.HasPortStateProfile);
		Assert.Equal(once.DetectionHolders, again.DetectionHolders);
		Assert.True(registry.TryGetFileTransferCommandSet("linux", out FileTransferCommandSet? set));
		Assert.NotNull(set);
		Assert.Null(command);
		Assert.Equal(4, again.History.Count(static record => record.Action == FeatureAction.Added && record.Key is KEY or COMMAND_SET_KEY));
		Assert.Equal(1, again.History.Count(static record => record.Action == FeatureAction.Removed && record.Key == KEY));
	}

	/// <summary>
	/// Verifies what the removal says to whom: the command set was added under the owner of the core, so the removal that the owner of this package makes writes one piece of information to the owner of the core about the command set, never a problem, and none about the driver.
	/// </summary>
	[Fact]
	public void RemoveLinuxDriver_AfterTheAdd_TellsTheOwnerOfTheCommandSetAndNoProblem()
	{
		// Act
		HostView removed = Build(static drivers => drivers.AddLinuxDriver().RemoveLinuxDriver());

		// Assert
		FeatureFinding finding = Assert.Single(removed.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(FeatureSeams.PLATFORM_DATA, finding.Seam);
		Assert.Equal(COMMAND_SET_KEY, finding.Key);
		Assert.Equal(CORE_OWNER, finding.Owner);
	}

	/// <summary>
	/// Verifies that the remove verb on a host that does not hold the driver is information and nothing else: one finding for the driver, which names the key and the owner of this package, and no key and no effective item changes.
	/// </summary>
	[Fact]
	public void RemoveLinuxDriver_WithoutTheDriver_IsInformationAboutTheDriverAndChangesNothing()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(static drivers => drivers.RemoveLinuxDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.Equal(plain.Effective, removed.Effective);
		FeatureFinding finding = Assert.Single(removed.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(FeatureSeams.DRIVER, finding.Seam);
		Assert.Equal(KEY, finding.Key);
		Assert.Equal(ASSEMBLY_NAME, finding.Owner);
	}

	/// <summary>
	/// Verifies that the detection signature and the port-state profile go with the driver: no platform of a host without the driver carries the fingerprint of a Linux shell or the profile, the platform of the host that added the driver does, and the host that removed the driver
	/// holds neither again.
	/// </summary>
	[Fact]
	public void TheDriver_ThenRemove_PutsTheFingerprintAndTheProfileInThePlatformAndTakesThemOutAgain()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddLinuxDriver());
		HostView removed = Build(static drivers => drivers.AddLinuxDriver().RemoveLinuxDriver());

		// Assert
		Assert.Empty(plain.DetectionHolders);
		Assert.False(plain.HasPortStateProfile);
		Assert.Equal(["linux"], host.DetectionHolders);
		Assert.True(host.HasPortStateProfile);
		Assert.Empty(removed.DetectionHolders);
		Assert.False(removed.HasPortStateProfile);
	}

	/// <summary>
	/// Verifies that the command set goes with the last driver whose description names it: a driver of another owner that names the same file-transfer platform keeps the command set when the Linux driver is removed, and the removal of that driver takes it out.
	/// </summary>
	[Fact]
	public void RemoveLinuxDriver_WhileAnotherDriverNamesTheCommandSet_KeepsTheSetUntilTheLastDriverGoes()
	{
		// Arrange
		DriverDefinition other = new("Edge", OtherPlatform("linux_edge"), static _ => new LinuxLikeDriver());

		// Act
		HostView first = Build(drivers => drivers.AddLinuxDriver().Add(HOST_OWNER, other).RemoveLinuxDriver());
		HostView both = Build(drivers => drivers.AddLinuxDriver().Add(HOST_OWNER, other).RemoveLinuxDriver().Remove(HOST_OWNER, "linux_edge"));

		// Assert
		Assert.False(first.Linux.HasPlatform);
		Assert.True(first.HasCommandSet);
		Assert.DoesNotContain(first.History, static record => record.Seam == FeatureSeams.PLATFORM_DATA && record.Key == COMMAND_SET_KEY && record.Action == FeatureAction.Removed);
		Assert.False(both.HasCommandSet);
		Assert.Contains(both.History, static record => record.Seam == FeatureSeams.PLATFORM_DATA && record.Key == COMMAND_SET_KEY && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
	}

	/// <summary>
	/// Verifies that the add verb from the builder of a credential domain writes one piece of information about the driver, which applies to every domain, once, and nothing else; the default builder writes none (see the test of the add record).
	/// </summary>
	[Fact]
	public void AddLinuxDriver_OnAKeyedBuilder_RecordsOneInformationThatItAppliesToEveryDomain()
	{
		// Act
		HostView keyed = Build(static drivers => drivers.AddLinuxDriver(), DOMAIN);

		// Assert
		Assert.Equal(2, keyed.Findings.Count);
		Assert.All(keyed.Findings, static finding =>
		{
			Assert.Equal(FeatureSeverity.Information, finding.Severity);
			Assert.Equal(DOMAIN, finding.Domain);
			Assert.Contains("every credential domain", finding.Text, StringComparison.Ordinal);
		});
		FeatureFinding driver = Assert.Single(keyed.Findings, static finding => finding.Seam == FeatureSeams.DRIVER);
		Assert.Equal(KEY, driver.Key);
		Assert.Equal(ASSEMBLY_NAME, driver.Owner);
		FeatureFinding commandSet = Assert.Single(keyed.Findings, static finding => finding.Seam == FeatureSeams.PLATFORM_DATA);
		Assert.Equal(COMMAND_SET_KEY, commandSet.Key);
		Assert.Equal(CORE_OWNER, commandSet.Owner);
		Assert.Contains(KEY, keyed.DeviceTypes);
	}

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

	/// <summary>
	/// Verifies that the update verb reaches the driver that the registry creates: the driver that the registry resolves for the key answers the command that was set for the running configuration, for every resolution, and nothing for the startup configuration.
	/// </summary>
	[Fact]
	public void UpdateLinuxDriver_WithARunningConfigCommand_ReachesTheDriverThatTheRegistryCreates()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddLinuxDriver().UpdateLinuxDriver(static options => options.RunningConfigCommand = SSHD_CONFIG_COMMAND));
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Act
		DeviceDriver first = registry.Resolve(KEY);
		DeviceDriver second = registry.Resolve(KEY);

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal(SSHD_CONFIG_COMMAND, first.GetConfigCommand(ConfigSource.Running));
		Assert.Equal(SSHD_CONFIG_COMMAND, second.GetConfigCommand(ConfigSource.Running));
		Assert.Null(first.GetConfigCommand(ConfigSource.Startup));
		Assert.Equal("LinuxDriver", first.GetType().Name);
	}

	/// <summary>
	/// Verifies that the driver of the add verb alone has no command that reads the configuration, for either source: a host names the command with the update verb or has none.
	/// </summary>
	[Fact]
	public void AddLinuxDriver_WithoutTheUpdateVerb_HasNoConfigurationCommand()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddLinuxDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriver driver = provider.GetRequiredService<DeviceDriverRegistry>().Resolve(KEY);

		// Act
		string? running = driver.GetConfigCommand(ConfigSource.Running);
		string? startup = driver.GetConfigCommand(ConfigSource.Startup);

		// Assert
		Assert.Null(running);
		Assert.Null(startup);
	}

	/// <summary>
	/// Verifies that the update verb trims the command at its ends, as the options do, so the driver holds the trimmed text.
	/// </summary>
	[Fact]
	public void UpdateLinuxDriver_WithABlankPaddedCommand_GivesTheDriverTheTrimmedCommand()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddLinuxDriver().UpdateLinuxDriver(static options => options.RunningConfigCommand = "  " + SSHD_CONFIG_COMMAND + " "));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		string? command = provider.GetRequiredService<DeviceDriverRegistry>().Resolve(KEY).GetConfigCommand(ConfigSource.Running);

		// Assert
		Assert.Equal(SSHD_CONFIG_COMMAND, command);
	}

	/// <summary>
	/// Verifies that a second call of the update verb replaces what the first one set, because the options of every call start from their defaults: a second call that sets another command gives the driver the other command, and a second call that sets nothing leaves the driver without a command.
	/// </summary>
	[Fact]
	public void UpdateLinuxDriver_CalledTwice_ReplacesTheFirstCall()
	{
		// Arrange
		ServiceCollection replaced = new();
		_ = replaced.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddLinuxDriver().UpdateLinuxDriver(static options => options.RunningConfigCommand = "uname -a").UpdateLinuxDriver(static options => options.RunningConfigCommand = SSHD_CONFIG_COMMAND));
		ServiceCollection cleared = new();
		_ = cleared.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddLinuxDriver().UpdateLinuxDriver(static options => options.RunningConfigCommand = "uname -a").UpdateLinuxDriver(static _ => { }));
		using ServiceProvider replacedProvider = replaced.BuildServiceProvider();
		using ServiceProvider clearedProvider = cleared.BuildServiceProvider();

		// Act
		string? replacedCommand = replacedProvider.GetRequiredService<DeviceDriverRegistry>().Resolve(KEY).GetConfigCommand(ConfigSource.Running);
		string? clearedCommand = clearedProvider.GetRequiredService<DeviceDriverRegistry>().Resolve(KEY).GetConfigCommand(ConfigSource.Running);

		// Assert
		Assert.Equal(SSHD_CONFIG_COMMAND, replacedCommand);
		Assert.Null(clearedCommand);
	}

	/// <summary>
	/// Verifies that the driver keeps what the callback set and not the options object itself: a caller that keeps the options object and changes its command after the verb has run (and after the registry was built) does not change the command that the driver gives.
	/// </summary>
	[Fact]
	public void UpdateLinuxDriver_WhenTheCallerChangesTheKeptOptionsAfterTheCall_GivesTheDriverTheCommandOfTheCall()
	{
		// Arrange
		LinuxDriverOptions? kept = null;
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(drivers => drivers.AddLinuxDriver().UpdateLinuxDriver(options =>
		{
			options.RunningConfigCommand = SSHD_CONFIG_COMMAND;
			kept = options;
		}));
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Act
		Assert.NotNull(kept);
		kept.RunningConfigCommand = "uname -a";
		string? command = registry.Resolve(KEY).GetConfigCommand(ConfigSource.Running);

		// Assert
		Assert.Equal(SSHD_CONFIG_COMMAND, command);
		Assert.Equal("uname -a", kept.RunningConfigCommand);
	}

	/// <summary>
	/// Verifies that the update verb keeps everything that hangs on the driver: the command set of the file transfer, the port-state profile and the fingerprint of the platform are those of a host that did not update the driver, and the driver is still the driver of this package under its owner.
	/// </summary>
	[Fact]
	public void UpdateLinuxDriver_OnTheDriver_KeepsTheCommandSetTheProfileAndTheDetection()
	{
		// Arrange
		HostView added = Build(static drivers => drivers.AddLinuxDriver());

		// Act
		HostView updated = Build(static drivers => drivers.AddLinuxDriver().UpdateLinuxDriver(static options => options.RunningConfigCommand = SSHD_CONFIG_COMMAND));

		// Assert
		Assert.Equal(added.CommandSet, updated.CommandSet);
		Assert.True(updated.HasPortStateProfile);
		Assert.Equal(["linux"], updated.DetectionHolders);
		Assert.Equal(added.Linux, updated.Linux);
		Assert.Equal(added.DeviceTypes, updated.DeviceTypes);
		Assert.Equal(ASSEMBLY_NAME, updated.Linux.DriverAssembly);
	}

	/// <summary>
	/// Verifies what the feature log says of an update: one Updated entry on the driver seam under the key of the platform and the owner of this package, in addition to the Added entries of the add verb, and no finding.
	/// </summary>
	[Fact]
	public void UpdateLinuxDriver_OnTheDriver_RecordsOneUpdateUnderTheOwnerOfThePackage()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddLinuxDriver().UpdateLinuxDriver(static options => options.RunningConfigCommand = SSHD_CONFIG_COMMAND));

		// Assert
		FeatureRecord update = Assert.Single(host.History, static record => record.Action == FeatureAction.Updated);
		Assert.Equal(FeatureSeams.DRIVER, update.Seam);
		Assert.Equal(KEY, update.Key);
		Assert.Equal(ASSEMBLY_NAME, update.Owner);
		Assert.Equal(FeatureScope.Container, update.Scope);
		Assert.Equal(plain.History.Count + 3, host.History.Count);
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that the add verb called after the update verb keeps the update: the definition that the update made is the one that is held, so the driver still answers the command, and the repeated add is information that the driver was added before, never a problem.
	/// </summary>
	[Fact]
	public void AddLinuxDriver_AfterTheUpdate_KeepsTheUpdateAndSaysTheDriverWasAddedBefore()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddLinuxDriver().UpdateLinuxDriver(static options => options.RunningConfigCommand = SSHD_CONFIG_COMMAND).AddLinuxDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Act
		string? command = provider.GetRequiredService<DeviceDriverRegistry>().Resolve(KEY).GetConfigCommand(ConfigSource.Running);

		// Assert
		Assert.Equal(SSHD_CONFIG_COMMAND, command);
		FeatureFinding finding = Assert.Single(catalog.Findings);
		Assert.Equal(new FeatureFinding(FeatureSeams.DRIVER, KEY, null, FeatureSeverity.Information, ADDED_BEFORE_TEXT, ASSEMBLY_NAME), finding);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that the update verb on a host that does not hold the driver is a start-up problem and changes nothing: a verb that the host called must not do nothing without saying so. The one finding has the fixed text under the owner of this package, the options of the
	/// container refuse to start with it, and the callback of the options has run (the options are read before the driver is looked for).
	/// </summary>
	[Fact]
	public void UpdateLinuxDriver_WithoutTheDriver_IsAStartupProblemAndChangesNothing()
	{
		// Arrange
		int calls = 0;
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(drivers => drivers.UpdateLinuxDriver(options =>
		{
			calls++;
			options.RunningConfigCommand = SSHD_CONFIG_COMMAND;
		}));
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		FeatureFinding problem = new(FeatureSeams.DRIVER, KEY, null, FeatureSeverity.Problem, NOTHING_TO_UPDATE_TEXT, ASSEMBLY_NAME);
		Assert.Equal([problem], catalog.Findings);
		Assert.Equal([problem], catalog.OpenProblems);
		Assert.Equal([$"NetTiller feature problem on the seam 'driver' (key '{KEY}'): {NOTHING_TO_UPDATE_TEXT}"], failure.Failures);
		Assert.Equal(1, calls);
		Assert.DoesNotContain(KEY, provider.GetRequiredService<DeviceDriverRegistry>().DeviceTypes);
		Assert.DoesNotContain(catalog.History, static record => record.Key == KEY || record.Action == FeatureAction.Updated);
	}

	/// <summary>
	/// Verifies that a value the options refuse throws from the assignment, before the drivers scope is changed: the exception is an argument exception that names the value parameter and never quotes the command, no Updated entry is recorded, and the driver of the host has no command.
	/// </summary>
	/// <param name="value">The refused command.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("cat /etc/hostname\nrm -rf /tmp/x")]
	[InlineData("cat\t/etc/hostname")]
	[InlineData("cat /etc/hostname\u001b[2J")]
	public void UpdateLinuxDriver_WithARefusedCommand_ThrowsFromTheAssignmentAndChangesNothing(string value)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(value);
		ServiceCollection services = new();
		ArgumentException? thrown = null;
		_ = services.AddNetTiller().ConfigureDrivers(drivers =>
		{
			_ = drivers.AddLinuxDriver();
			thrown = Assert.Throws<ArgumentException>(() => drivers.UpdateLinuxDriver(options => options.RunningConfigCommand = value));
		});
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Act
		string? command = provider.GetRequiredService<DeviceDriverRegistry>().Resolve(KEY).GetConfigCommand(ConfigSource.Running);

		// Assert
		Assert.NotNull(thrown);
		Assert.Equal("value", thrown.ParamName);
		Assert.DoesNotContain("hostname", thrown.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("rm -rf", thrown.Message, StringComparison.Ordinal);
		Assert.Null(command);
		Assert.DoesNotContain(catalog.History, static record => record.Action == FeatureAction.Updated);
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that every verb checks its argument first and names it, and that the update verb names the callback when that one is missing.
	/// </summary>
	[Fact]
	public void TheVerbs_OnAMissingArgument_ThrowAndNameTheArgument()
	{
		// Arrange
		ServiceCollection services = new();
		IDriversBuilder? scope = null;
		_ = services.AddNetTiller().ConfigureDrivers(drivers => scope = drivers);

		// Act
		string?[] builderNames =
		[
			Assert.Throws<ArgumentNullException>(static () => LinuxDriverExtensions.AddLinuxDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => LinuxDriverExtensions.RemoveLinuxDriver(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => LinuxDriverExtensions.UpdateLinuxDriver(null!, static _ => { })).ParamName,
		];
		string? configureName = Assert.Throws<ArgumentNullException>(() => scope!.UpdateLinuxDriver(null!)).ParamName;

		// Assert
		Assert.Equal(3, builderNames.Length);
		Assert.All(builderNames, static name => Assert.Equal("drivers", name));
		Assert.Equal("configure", configureName);
	}

	private static PlatformDescriptor OtherPlatform(string name) =>
		LinuxPlatform.Descriptor with { Name = name, Detection = [], Extensions = LinuxPlatform.Descriptor.Extensions.Where(static pair => pair.Key != "port-state").ToDictionary(static pair => pair.Key, static pair => pair.Value) };

	private static PortStateProfile ProfileOf()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddLinuxDriver());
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
		string[] detectionHolders = [.. registry.DeviceTypes.Where(type => registry.TryGetPlatform(type, out PlatformDescriptor? described) && described.Detection.Any(static signature => string.Equals(signature.Command, "uname -a", StringComparison.Ordinal))).Order(StringComparer.Ordinal)];
		bool has = registry.TryGetPlatform(KEY, out PlatformDescriptor? platform);
		DeviceDriver? driver = has ? registry.Resolve(KEY) : null;
		KeyView view = new(has, platform?.Name, driver?.GetType().Assembly.GetName().Name, driver?.GetType().Name);
		bool hasSet = registry.TryGetFileTransferCommandSet("linux", out FileTransferCommandSet? set);
		CommandSetView? setView = hasSet ? new CommandSetView(set!.Name, set.GetType().Assembly.GetName().Name, set.GetType().Name, set.DefaultFileSystem) : null;

		return new HostView(
			[.. registry.DeviceTypes.Order(StringComparer.Ordinal)],
			view,
			setView,
			has && platform!.Extensions.ContainsKey("port-state"),
			[.. catalog.History],
			[.. catalog.Effective],
			[.. catalog.Findings],
			detectionHolders);
	}

	private sealed record KeyView(bool HasPlatform, string? PlatformName, string? DriverAssembly, string? DriverTypeName);

	private sealed record CommandSetView(string Name, string? Assembly, string TypeName, string? DefaultFileSystem);

	private sealed record HostView(
		IReadOnlyList<string> DeviceTypes,
		KeyView Linux,
		CommandSetView? CommandSet,
		bool HasPortStateProfile,
		IReadOnlyList<FeatureRecord> History,
		IReadOnlyList<FeatureRecord> Effective,
		IReadOnlyList<FeatureFinding> Findings,
		IReadOnlyList<string> DetectionHolders)
	{
		public bool HasCommandSet => CommandSet is not null;
	}

	// A driver of another owner that serves another platform name but names the file-transfer platform of the Linux driver.
	private sealed class LinuxLikeDriver : DeviceDriver
	{
		public LinuxLikeDriver()
			: base(OtherPlatform("linux_edge"))
		{
		}
	}

	// A command set of the same name as the one of the package but of another type, as a host would add to replace it.
	private sealed class ForeignCommandSet : FileTransferCommandSet
	{
		public override string Name => "linux";

		public override FileHashAlgorithm HashAlgorithm => FileHashAlgorithm.Sha256;

		public override string? DefaultFileSystem => null;

		public override void ValidateFileSystem(string fileSystem) => throw new NotSupportedException();

		public override void ValidateRemotePath(string remotePath) => throw new NotSupportedException();

		public override RemoteLocation Split(string remotePath) => throw new NotSupportedException();

		public override string Join(string fileSystem, string path) => throw new NotSupportedException();

		public override Task<string> DetectFileSystemAsync(DeviceSession session, CancellationToken cancellationToken) => throw new NotSupportedException();

		public override Task<bool> FileExistsAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken) => throw new NotSupportedException();

		public override Task<long> GetFileSizeAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken) => throw new NotSupportedException();

		public override Task<long> GetFreeSpaceAsync(DeviceSession session, string fileSystem, string fullPath, CancellationToken cancellationToken) => throw new NotSupportedException();

		public override Task<string> GetRemoteHashAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken) => throw new NotSupportedException();
	}
}
