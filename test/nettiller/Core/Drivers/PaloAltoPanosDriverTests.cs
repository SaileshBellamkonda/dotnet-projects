// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Scripted-transcript tests of the <c>paloalto_panos</c> driver and its commit job.
/// </summary>
/// <remarks>
/// The expected write sequences are the commands of the PAN-OS CLI for session preparation, finding the prompt, the check of the configuration mode, entering and leaving the mode, commit,
/// cleaning the output, sending a configuration set, and the cleanup that logs out.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PaloAltoPanosDriverTests
{
	private const string BASE_PROMPT = "admin@PA-VM";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies the session preparation: the three setup commands (scripting mode, pager, terminal width) are written between the first Enter and the Enter that finds the base prompt, and no operational command asks
	/// whether the firewall is ready.
	/// </summary>
	[Fact]
	public async Task OpenAsync_PaloAltoPanos_WritesTheSetupSequence()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Assert
		Assert.Equal("PaloAltoPanosDriver", session.Driver.GetType().Name);
		Assert.Equal(["\n", "set cli scripting-mode on\n", "set cli pager off\n", "set cli terminal width 500\n", "\n"], transport.Writes);
		Assert.Equal(BASE_PROMPT, session.BasePrompt);
		Assert.True(session.StripEscapeSequences);
		Assert.True(device.ScriptingMode);
	}

	/// <summary>
	/// Verifies that the device type runs the PAN-OS driver.
	/// </summary>
	[Theory]
	[InlineData("paloalto_panos")]
	public async Task OpenAsync_PanosDeviceTypes_UseThePanosDriver(string deviceType)
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);

		// Assert
		Assert.Equal("PaloAltoPanosDriver", session.Driver.GetType().Name);
		Assert.Equal(BASE_PROMPT, session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a session over Telnet ends every Enter and every setup command with a line feed, the same as the SSH form; the Telnet transport turns each line feed
	/// into a carriage return and a line feed on the wire.
	/// </summary>
	[Fact]
	public async Task OpenAsync_PaloAltoPanosTelnet_WritesTheEnterOfThePlatformForTheSetup()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		string[] setup = ["set cli pager off\n", "set cli scripting-mode on\n", "set cli terminal width 500\n"];
		Assert.Equal(setup, transport.Writes.Where(static write => write.StartsWith("set cli", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
		Assert.All(transport.Writes.Where(static write => !write.StartsWith("set cli", StringComparison.Ordinal)), static write => Assert.Equal("\n", write));
	}

	/// <summary>
	/// Verifies that command output comes back without the trailing prompt.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ShowCommand_ReturnsOutputWithoutPrompt()
	{
		// Arrange
		PanosScript device = new();
		device.ShowOutputs["show clock"] = ["Mon Jan  1 00:00:00 UTC 2025"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", null, Ct);

		// Assert
		Assert.Equal(["\n", "show clock\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("Mon Jan  1 00:00:00 UTC 2025", result.Output);
		Assert.Equal("admin@PA-VM>", result.Prompt);
	}

	#endregion

	#region Enable mode (none)

	/// <summary>
	/// Verifies that PAN-OS has no enable mode: the session is always privileged and enable never touches the device.
	/// </summary>
	[Fact]
	public async Task EnableModeMethods_OnPanos_NeverTouchTheDevice()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		bool enabled = await session.IsEnabledAsync(Ct);
		string enableOutput = await session.EnableAsync(Ct);
		string exitOutput = await session.ExitEnableModeAsync(Ct);

		// Assert
		Assert.True(enabled);
		Assert.Equal(string.Empty, enableOutput);
		Assert.Equal(string.Empty, exitOutput);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	#endregion

	#region Configuration mode

	/// <summary>
	/// Verifies the configuration-mode round trip and the exact commands sent.
	/// </summary>
	[Fact]
	public async Task EnterAndExitConfigModeAsync_RoundTrip_UsesConfigureAndExit()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string enterOutput = await session.EnterConfigModeAsync(null, Ct);
		bool inConfig = await session.IsInConfigModeAsync(Ct);
		string exitOutput = await session.ExitConfigModeAsync(Ct);
		bool stillInConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.True(inConfig);
		Assert.False(stillInConfig);
		Assert.Contains("Entering configuration mode", enterOutput, StringComparison.Ordinal);
		Assert.Contains("Exiting configuration mode", exitOutput, StringComparison.Ordinal);
		Assert.Equal(
			["\n", "configure\n", "\n", "\n", "\n", "exit\n", "\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that the operational prompt is not configuration mode.
	/// </summary>
	[Fact]
	public async Task IsInConfigModeAsync_InOperationalMode_ReturnsFalse()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.False(inConfig);
	}

	#endregion

	#region Sending configuration lines

	/// <summary>
	/// Verifies the exact writes of a configuration set without commit: enter, lines, then leave configuration mode. The
	/// candidate configuration stays uncommitted (and inactive).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithoutCommit_LeavesTheCandidateUncommitted()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["set deviceconfig system hostname fw1", "set deviceconfig system timezone UTC"], null, Ct);

		// Assert
		Assert.Equal(
			["\n", "configure\n", "\n", "set deviceconfig system hostname fw1\n", "set deviceconfig system timezone UTC\n", "\n", "exit\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.False(result.Committed);
		Assert.Equal(["set deviceconfig system hostname fw1", "set deviceconfig system timezone UTC"], device.Candidate);
		Assert.Empty(device.Running);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies the exact writes of a configuration set with commit: enter, the read of the candidate that the automatic rollback needs, lines, commit (which leaves configuration
	/// mode), then the check of the configuration set's own exit.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfter_CommitsThenLeavesConfigMode()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["set deviceconfig system hostname fw1", "set deviceconfig system timezone UTC"], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.Equal(
			["\n", "configure\n", "\n", "\n", "run show config diff\n", "set deviceconfig system hostname fw1\n", "set deviceconfig system timezone UTC\n", "\n", "commit\n", "\n", "exit\n", "\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.True(result.Committed);
		Assert.Equal(["commit"], device.Commits);
		Assert.Equal(["set deviceconfig system hostname fw1", "set deviceconfig system timezone UTC"], device.Running);
		Assert.Empty(device.Candidate);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that the commit comment of the configuration options becomes <c>commit description "..."</c>.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithCommitComment_SendsQuotedDescription()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		await session.SendConfigAsync(["set deviceconfig system hostname fw1"], new ConfigOptions { CommitAfter = true, CommitComment = "Nightly change" }, Ct);

		// Assert
		Assert.Contains("commit description \"Nightly change\"\n", transport.Writes);
		Assert.Equal(["commit description \"Nightly change\""], device.Commits);
	}

	/// <summary>
	/// Verifies that a rejected line stops the send, leaves configuration mode, and reports the line without echoing it
	/// in the message.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenErrorPatternMatches_ThrowsAndLeavesConfigMode()
	{
		// Arrange
		PanosScript device = new();
		device.RejectedConfig.Add("set bogus statement");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		ConfigOptions options = new() { ErrorPattern = "Invalid syntax" };

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["set deviceconfig system hostname fw1", "set bogus statement", "set never sent"], options, Ct));

		// Assert
		Assert.Equal("set bogus statement", exception.Command);
		Assert.Equal("Invalid syntax", exception.MatchedError);
		Assert.DoesNotContain("bogus", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("set never sent\n", transport.Writes);
		Assert.False(device.InConfig);
		Assert.Equal(["set deviceconfig system hostname fw1"], device.Candidate);
	}

	#endregion

	#region Commit

	/// <summary>
	/// Verifies that committing from operational mode enters configuration mode, waits for the job to reach <c>100%</c>
	/// and for the success message, and leaves configuration mode.
	/// </summary>
	[Fact]
	public async Task CommitAsync_FromOperationalMode_RunsTheCommitJobAndLeavesConfigMode()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;
		TimeSpan before = _time.Elapsed;

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Equal(["\n", "configure\n", "\n", "commit\n", "\n", "exit\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Contains("Commit job 42 is in progress", output, StringComparison.Ordinal);
		Assert.Contains("100%", output, StringComparison.Ordinal);
		Assert.Contains("Configuration committed successfully", output, StringComparison.Ordinal);
		Assert.Equal(["commit"], device.Commits);
		Assert.False(device.InConfig);
		Assert.True(_time.Elapsed - before >= TimeSpan.FromSeconds(30));
	}

	/// <summary>
	/// Verifies that the comment of <see cref="DeviceSession.CommitAsync"/> becomes the quoted commit description.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithComment_SendsQuotedDescription()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		await session.CommitAsync("Nightly change", Ct);

		// Assert
		Assert.Equal(["commit description \"Nightly change\""], device.Commits);
	}

	/// <summary>
	/// Verifies that the driver waits for the success message even when it arrives well after the <c>100%</c> progress.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheSuccessMessageArrivesAfterTheProgressBar_StillSucceeds()
	{
		// Arrange
		PanosScript device = new() { MessageDelay = TimeSpan.FromSeconds(8) };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Contains("Configuration committed successfully", output, StringComparison.Ordinal);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that <c>100%</c> inside the description does not end the read at the command echo: the driver still waits
	/// for the job.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithProgressLikeTextInDescription_WaitsForTheJob()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		TimeSpan before = _time.Elapsed;

		// Act
		string output = await session.CommitAsync("coverage 100%", Ct);

		// Assert
		Assert.Equal(["commit description \"coverage 100%\""], device.Commits);
		Assert.Contains("Configuration committed successfully", output, StringComparison.Ordinal);
		Assert.True(_time.Elapsed - before >= TimeSpan.FromSeconds(30));
	}

	/// <summary>
	/// Verifies that a failed commit leaves configuration mode and raises a configuration exception that carries the
	/// device output but not in its message.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDeviceReportsFailure_ThrowsDeviceConfigException()
	{
		// Arrange
		PanosScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("commit", exception.Command);
		Assert.Contains("Validation Error", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("Validation", exception.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a description with a line break cannot inject a second command through the standard commit API.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithLineBreakInComment_ThrowsArgumentException()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		Task<string> commit = session.CommitAsync("ok\nrevert config", Ct);

		// Assert
		await Assert.ThrowsAsync<ArgumentException>(() => commit);
		Assert.DoesNotContain(transport.Writes, write => write.Contains("revert", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the commit model is advertised, so the engine and callers can guard against uncommitted candidates.
	/// </summary>
	[Fact]
	public void Driver_CommitModel_RequiresCommitToPersist()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("paloalto_panos");

		// Act & Assert
		Assert.True(driver.RequiresCommitToPersist);
		Assert.True(driver.SupportsCommit);
		Assert.False(driver.SupportsEnableMode);
	}

	#endregion

	#region Save and retrieval

	/// <summary>
	/// Verifies that PAN-OS has no save command, whatever arguments are supplied.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_OnPanos_ThrowsDeviceUnsupportedException()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		Task<string> plain = session.SaveConfigAsync(cancellationToken: Ct);
		Task<string> withCommand = session.SaveConfigAsync("save config", cancellationToken: Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => plain);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => withCommand);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that only the running configuration can be retrieved.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithRunningAndStartup_SupportsOnlyRunning()
	{
		// Arrange
		PanosScript device = new();
		device.ShowOutputs["show config running"] = ["<config version=\"10.1.0\">", "  <devices/>", "</config>"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		string running = await session.GetConfigAsync(ConfigSource.Running, Ct);
		Task<string> startup = session.GetConfigAsync(ConfigSource.Startup, Ct);

		// Assert
		Assert.Equal("<config version=\"10.1.0\">\n  <devices/>\n</config>", running);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => startup);
	}

	#endregion

	#region Prompt stripping

	/// <summary>
	/// Verifies that only the prompt at the end and the <c>[edit]</c> line above it are removed: the device prints each prompt once, so a line inside an output that looks like one is data.
	/// </summary>
	[Theory]
	[InlineData("a\nb\nadmin@PA-VM>", "a\nb")]
	[InlineData("a\nadmin@PA-VM> set x\nc\nadmin@PA-VM>", "a\nadmin@PA-VM> set x\nc")]
	[InlineData("a\nb\n[edit]\nadmin@PA-VM#", "a\nb")]
	[InlineData("[edit]\na\nadmin@PA-VM#", "[edit]\na")]
	[InlineData("a\n[edit network]\nadmin@PA-VM#", "a")]
	[InlineData("a\nb", "a\nb")]
	[InlineData("a\n[EDIT]\nadmin@PA-VM#", "a\n[EDIT]")]
	[InlineData("a\n[edit   ]\nadmin@PA-VM#", "a")]
	[InlineData("a\n{master:0}\nadmin@PA-VM>", "a\n{master:0}")]
	[InlineData("a\nsee admin@PA-VM> here\nc\nadmin@PA-VM>", "a\nsee admin@PA-VM> here\nc")]
	[InlineData("a\nadmin@PA-VM is the login\nadmin@PA-VM# set x\nc\nadmin@PA-VM>", "a\nadmin@PA-VM is the login\nadmin@PA-VM# set x\nc")]
	[InlineData("a\nadmin@other>\nb\nadmin@PA-VM>", "a\nadmin@other>\nb")]
	public async Task StripPrompt_RemovesThePromptAndTheContextLineAboveIt(string text, string expected)
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		string stripped = session.StripPrompt(text);

		// Assert
		Assert.Equal(expected, stripped);
	}

	#endregion

	#region Cleanup

	/// <summary>
	/// Verifies that disposing right after the open, whose last prompt still shows the operational mode, logs out with <c>exit</c> at once: the mode is known, so no Enter
	/// asks for it first.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_InOperationalMode_WritesExitAtOnce()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["exit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that disposing in configuration mode leaves configuration mode and logs out; the uncommitted candidate is
	/// not committed.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_InConfigMode_LeavesConfigModeAndLogsOut()
	{
		// Arrange
		PanosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);
		await session.SendConfigAsync(["set deviceconfig system hostname fw1"], new ConfigOptions { ExitConfigMode = false }, Ct);
		int writesBeforeDispose = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "\n", "exit\n", "\n", "exit\n"], transport.Writes.Skip(writesBeforeDispose));
		Assert.Empty(device.Commits);
		Assert.True(device.LoggedOut);
	}

	#endregion

	#region Template platform

	/// <summary>
	/// Verifies that the parser platform of every PAN-OS device type is <c>paloalto_panos</c>.
	/// </summary>
	[Theory]
	[InlineData("paloalto_panos")]
	public void GetTemplatePlatform_WithPanosDeviceType_ReturnsPaloaltoPanos(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		string platform = driver.GetTemplatePlatform(deviceType);

		// Assert
		Assert.Equal("paloalto_panos", platform);
	}

	#endregion
}
