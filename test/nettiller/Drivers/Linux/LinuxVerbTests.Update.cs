// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

public sealed partial class LinuxVerbTests
{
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
}
