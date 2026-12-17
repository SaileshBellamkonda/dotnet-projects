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
public sealed partial class LinuxVerbTests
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
}
