// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the retrieval part of a platform description: the commands that display a configuration and the time the device may take to print it, and how the driver, the registry and the session read them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigRetrievalSpecTests
{
	/// <summary>The command of every registered platform, by the name of its description.</summary>
	private static readonly Dictionary<string, (string? Running, string? Startup)> _expected = new(StringComparer.Ordinal)
	{
		["endpoint_only"] = (null, null),
		["generic"] = (null, null),
		["linux"] = (null, null),
		["vyos"] = ("show configuration", null),
		["nokia_srl"] = ("info from running /", null),
		["mikrotik_routeros"] = ("/export", null),
		["frr"] = ("show running-config", null),
		["juniper_junos"] = ("show configuration", null),
		["paloalto_panos"] = ("show config running", null),
		["fortinet"] = ("show full-configuration", null),
		["cisco_ios"] = ("show running-config", "show startup-config"),
		["cisco_nxos"] = ("show running-config", "show startup-config"),
		["arista_eos"] = ("show running-config", "show startup-config"),
		["cisco_asa"] = ("show running-config", "show startup-config"),
		["cisco_xr"] = ("show running-config", null),
		["huawei"] = ("display current-configuration", "display saved-configuration"),
		["huawei_vrpv8"] = ("display current-configuration", "display saved-configuration"),
	};

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Gets every registered device type of the built-in registry, transport keys included.</summary>
	public static TheoryData<string> RegisteredKeys => [.. AllDrivers.Registry.DeviceTypes];

	#region The commands

	/// <summary>
	/// Verifies that each source has its own command and that a source that does not exist has none.
	/// </summary>
	[Fact]
	public void CommandFor_WithEachSource_ReturnsItsOwnCommand()
	{
		// Arrange
		ConfigRetrievalSpec spec = new() { RunningCommand = "show running-config", StartupCommand = "show startup-config" };

		// Act
		string? running = spec.CommandFor(ConfigSource.Running);
		string? startup = spec.CommandFor(ConfigSource.Startup);
		string? unknown = spec.CommandFor((ConfigSource)99);

		// Assert
		Assert.Equal("show running-config", running);
		Assert.Equal("show startup-config", startup);
		Assert.Null(unknown);
	}

	/// <summary>
	/// Verifies that a description with no retrieval part displays nothing (the caller must name the command), and that a <see langword="null"/> assignment becomes that default.
	/// </summary>
	[Fact]
	public void Retrieval_WhenNotGivenOrNull_NamesNoCommand()
	{
		// Arrange
		PlatformDescriptor descriptor = new() { Name = "acme_os", Retrieval = null! };

		// Act
		ConfigRetrievalSpec spec = descriptor.Retrieval;

		// Assert
		Assert.Null(spec.RunningCommand);
		Assert.Null(spec.StartupCommand);
		Assert.Null(VendorDescriptors.Linux().Retrieval.CommandFor(ConfigSource.Running));
	}

	/// <summary>
	/// Verifies, for every registered key, that the driver names the commands the platform had before they became data: a platform with a command for a source displays it, and the others refuse it.
	/// A platform that is added without a row in the table of this test fails it.
	/// </summary>
	/// <param name="deviceType">The registered key.</param>
	[Theory]
	[MemberData(nameof(RegisteredKeys))]
	public void GetConfigCommand_ForEveryRegisteredKey_IsTheCommandOfItsPlatform(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);
		string platform = driver.Platform.Name;

		// Act
		string? running = driver.GetConfigCommand(ConfigSource.Running);
		string? startup = driver.GetConfigCommand(ConfigSource.Startup);

		// Assert
		Assert.True(_expected.TryGetValue(platform, out (string? Running, string? Startup) row), $"The platform '{platform}' has no row in the table of this test.");
		Assert.Equal(row.Running, running);
		Assert.Equal(row.Startup, startup);
	}

	/// <summary>
	/// Verifies that the driver of a host (Linux) still overrides the data with the command the host was configured with, which the update verb of the Linux package hands to the driver the registry creates.
	/// </summary>
	[Fact]
	public void GetConfigCommand_OnALinuxDriverWithACommand_ReturnsTheCommandOfTheHost()
	{
		// Arrange
		DeviceDriver driver = TestRegistries.Build(static drivers => drivers.UpdateLinuxDriver(static options => options.RunningConfigCommand = "cat /etc/hostname")).Resolve("linux");

		// Act
		string? running = driver.GetConfigCommand(ConfigSource.Running);
		string? startup = driver.GetConfigCommand(ConfigSource.Startup);

		// Assert
		Assert.Equal("cat /etc/hostname", running);
		Assert.Null(startup);
	}

	#endregion

	#region Validation

	/// <summary>
	/// Verifies that a command with a control character, and a blank command, are reported with the path of the command and without quoting it.
	/// </summary>
	/// <param name="running">The running command.</param>
	/// <param name="startup">The startup command.</param>
	/// <param name="path">The member that must be reported.</param>
	[Theory]
	[InlineData("show running-config\nshow version", null, "Retrieval.RunningCommand")]
	[InlineData("   ", null, "Retrieval.RunningCommand")]
	[InlineData(null, "show startup-config\r", "Retrieval.StartupCommand")]
	[InlineData(null, "", "Retrieval.StartupCommand")]
	public void Validate_WithAnInvalidCommand_ReportsItsPathWithoutTheCommand(string? running, string? startup, string path)
	{
		// Arrange
		PlatformDescriptor descriptor = VendorDescriptors.Linux() with { Retrieval = new ConfigRetrievalSpec { RunningCommand = running, StartupCommand = startup } };

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.NotEmpty(violations);
		Assert.All(violations, violation => Assert.Equal(path, violation.Path));
		Assert.All(violations, violation => Assert.DoesNotContain("show", violation.Message, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a command with a tab inside it (a command may hold one) and a part with no command at all are valid.
	/// </summary>
	[Fact]
	public void Validate_WithCommandsOrWithNone_IsClean()
	{
		// Arrange
		PlatformDescriptor withTab = VendorDescriptors.Linux() with { Retrieval = new ConfigRetrievalSpec { RunningCommand = "show\trunning-config" } };
		PlatformDescriptor none = VendorDescriptors.Linux() with { Retrieval = new ConfigRetrievalSpec() };

		// Act
		IReadOnlyList<PlatformViolation> forTab = withTab.Validate();
		IReadOnlyList<PlatformViolation> forNone = none.Validate();

		// Assert
		Assert.Empty(forTab);
		Assert.Empty(forNone);
	}

	/// <summary>
	/// Verifies that the time the device may take to print its configuration is 100 seconds unless the platform says otherwise, and that a time that is not positive is reported.
	/// </summary>
	[Fact]
	public void Validate_WithTheRetrievalTimeout_ReportsOnlyATimeThatIsNotPositive()
	{
		// Arrange
		PlatformDescriptor valid = VendorDescriptors.Linux();
		PlatformDescriptor invalid = valid with { Timing = new TimingSpec { ConfigRetrievalTimeout = TimeSpan.Zero } };

		// Act
		IReadOnlyList<PlatformViolation> forValid = valid.Validate();
		IReadOnlyList<PlatformViolation> forInvalid = invalid.Validate();

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(100), new TimingSpec().ConfigRetrievalTimeout);
		Assert.Empty(forValid);
		Assert.Single(forInvalid, static violation => violation.Path == "Timing.ConfigRetrievalTimeout");
	}

	#endregion

	#region The time

	/// <summary>
	/// Verifies that the driver reads the time to wait for a configuration from the description.
	/// </summary>
	[Fact]
	public void ConfigRetrievalTimeout_OnADriverWithATiming_IsTheTimeOfTheDescription()
	{
		// Arrange
		DescriptorDriver custom = new(VendorDescriptors.Linux() with { Timing = new TimingSpec { ConfigRetrievalTimeout = TimeSpan.FromSeconds(7) } });
		DescriptorDriver standard = new(VendorDescriptors.Linux());

		// Act
		TimeSpan changed = custom.ConfigRetrievalTimeout;
		TimeSpan usual = standard.ConfigRetrievalTimeout;

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(7), changed);
		Assert.Equal(TimeSpan.FromSeconds(100), usual);
	}

	/// <summary>
	/// Verifies that a device that echoes the command and then prints nothing ends the retrieval at the time the description gives and not at a limit of the session: the read of the output is bounded by the platform.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_OnAPlatformWithAShortRetrievalTimeout_FailsAfterThatTime()
	{
		// Arrange
		ManualTimeProvider time = new();
		PlatformDescriptor descriptor = VendorDescriptors.CiscoIos() with { Timing = new TimingSpec { ConfigRetrievalTimeout = TimeSpan.FromSeconds(5) } };
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(descriptor, transport, time);
		transport.On("show mute\n", "show mute\r\n");
		TimeSpan before = time.Elapsed;

		// Act
		Task<string> get = session.GetConfigAsync(ConfigSource.Running, new ConfigRetrievalOptions { Command = "show mute" }, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => get);
		Assert.InRange(time.Elapsed - before, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15));
	}


	/// <summary>
	/// Verifies that the time the caller gives in the retrieval options wins over the time of the platform: a device that echoes the command and then prints nothing ends the retrieval at the time of the caller.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithAReadTimeoutInTheOptions_FailsAfterThatTimeAndNotAfterTheOneOfThePlatform()
	{
		// Arrange
		ManualTimeProvider time = new();
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), transport, time);
		transport.On("show mute\n", "show mute\r\n");
		TimeSpan before = time.Elapsed;

		// Act
		Task<string> get = session.GetConfigAsync(ConfigSource.Running, new ConfigRetrievalOptions { Command = "show mute", ReadTimeout = TimeSpan.FromSeconds(3) }, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => get);
		Assert.InRange(time.Elapsed - before, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(15));
	}

	#endregion

	#region The errors of a retrieval

	/// <summary>
	/// Verifies that a reply that matches an error pattern the platform declares for the retrieval is rejected as an error and not returned as a configuration, and that the same reply is a configuration on a platform
	/// that declares no such pattern.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WhenTheReplyMatchesARetrievalErrorOfThePlatform_IsRejectedWithoutTheReply()
	{
		// Arrange
		const string REPLY = "CONFIGURATION LOCKED BY ANOTHER USER";
		ConfigRetrievalOptions retrieval = new() { Command = "show running-config" };
		ManualTimeProvider time = new();
		PlatformDescriptor plain = VendorDescriptors.CiscoIos();
		PlatformDescriptor declaring = plain with { ErrorPatterns = [.. plain.ErrorPatterns, new ErrorPattern { Pattern = "LOCKED BY", Scope = ErrorScope.Retrieval, Origin = PatternOrigin.Documentation, Source = "a test platform that reports a locked configuration" }] };
		CiscoIosScript lockedDevice = new("router", startPrivileged: true);
		lockedDevice.ShowOutputs["show running-config"] = [REPLY];
		CiscoIosScript plainDevice = new("router", startPrivileged: true);
		plainDevice.ShowOutputs["show running-config"] = [REPLY];
		await using DeviceSession withPattern = await DescriptorDriver.OpenAsync(declaring, lockedDevice.Attach(time), time);
		await using DeviceSession withoutPattern = await DescriptorDriver.OpenAsync(plain, plainDevice.Attach(time), time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => withPattern.GetConfigAsync(ConfigSource.Running, retrieval, Ct));
		string text = await withoutPattern.GetConfigAsync(ConfigSource.Running, retrieval, Ct);

		// Assert
		Assert.DoesNotContain("LOCKED", failure.Message, StringComparison.Ordinal);
		Assert.Contains(REPLY, text, StringComparison.Ordinal);
	}

	#endregion
}
