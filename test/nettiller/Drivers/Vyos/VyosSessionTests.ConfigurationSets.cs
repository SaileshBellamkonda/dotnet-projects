// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

public sealed partial class VyosSessionTests
{
	#region The commands and the configuration sets

	/// <summary>
	/// Verifies that command output comes back without the trailing prompt.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendCommandAsync_ShowCommand_ReturnsOutputWithoutPrompt()
	{
		// Arrange
		VyosScript device = new();
		device.ShowOutputs["show version"] = ["Version:          VyOS 1.3.3", "Release train:    equuleus"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal(["\n", "show version\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("Version:          VyOS 1.3.3\nRelease train:    equuleus", result.Output);
		Assert.Equal("vyos@vyos:~$", result.Prompt);
	}

	/// <summary>
	/// Verifies that when VyOS refuses to exit with uncommitted changes the driver sends <c>exit discard</c>, which
	/// discards them.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task ExitConfigModeAsync_WithUncommittedChanges_SendsExitDiscard()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		await session.SendConfigAsync(["set system host-name edge"], new ConfigOptions { ExitConfigMode = false }, Ct);
		int writesBeforeExit = transport.Writes.Count;

		// Act
		string output = await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.Equal(["\n", "exit\n", "exit discard\n", "\n"], transport.Writes.Skip(writesBeforeExit));
		Assert.Contains("Cannot exit: configuration modified", output, StringComparison.Ordinal);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Running);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that leaving configuration mode without changes does not discard anything.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task ExitConfigModeAsync_WithoutChanges_DoesNotSendExitDiscard()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);

		// Act
		await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.DoesNotContain("exit discard\n", transport.Writes);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a configuration set without commit
	/// does not leave configuration mode (leaving would discard the candidate).
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithoutCommit_StaysInConfigModeWithTheCandidate()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["set system host-name edge", "set system time-zone UTC"], null, Ct);

		// Assert
		Assert.Equal(
			["\n", "configure\n", "\n", "set system host-name edge\n", "set system time-zone UTC\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.InConfig);
		Assert.Equal(["set system host-name edge", "set system time-zone UTC"], device.Candidate);
		Assert.Empty(device.Running);
		Assert.False(result.Committed);
	}

	/// <summary>
	/// Verifies the exact writes of a configuration set with commit: enter, lines, commit, then leave configuration mode
	/// (nothing is left to discard).
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfter_CommitsThenLeavesConfigMode()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["set system host-name edge", "set system time-zone UTC"], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.Equal(
			["\n", "configure\n", "\n", "set system host-name edge\n", "set system time-zone UTC\n", "\n", "\n", "commit\n", "\n", "exit\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.True(result.Committed);
		Assert.Equal(["commit"], device.Commits);
		Assert.Equal(["set system host-name edge", "set system time-zone UTC"], device.Running);
		Assert.Empty(device.Candidate);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that the commit comment of the configuration options becomes <c>commit comment "..."</c>.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithCommitComment_SendsQuotedCommitComment()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		await session.SendConfigAsync(["set system host-name edge"], new ConfigOptions { CommitAfter = true, CommitComment = "Nightly change" }, Ct);

		// Assert
		Assert.Contains("commit comment \"Nightly change\"\n", transport.Writes);
		Assert.Equal(["commit comment \"Nightly change\""], device.Commits);
	}

	/// <summary>
	/// Verifies that a rejected line with commit requested leaves configuration mode, which discards the partial candidate
	/// (through <c>exit discard</c>). The rejection is found by the driver's own default error pattern, against the text a
	/// real VyOS prints (<c>Configuration path: [node] is not valid</c>, <c>Set failed</c>).
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenErrorPatternMatchesWithCommit_DiscardsThePartialCandidate()
	{
		// Arrange
		VyosScript device = new();
		device.RejectedConfig.Add("set bogus");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		ConfigOptions options = new() { CommitAfter = true };

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["set system host-name edge", "set bogus", "set never sent"], options, Ct));

		// Assert
		Assert.Equal("set bogus", exception.Command);
		Assert.Equal("Configuration path:", exception.MatchedError?.Trim());
		Assert.Contains("Set failed", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("bogus", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("set never sent\n", transport.Writes);
		Assert.Empty(device.Commits);
		Assert.Empty(device.Candidate);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that without commit a rejected line leaves the session in configuration mode, and that the
	/// driver's default error pattern finds the rejection.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenErrorPatternMatchesWithoutCommit_StaysInConfigMode()
	{
		// Arrange
		VyosScript device = new();
		device.RejectedConfig.Add("set bogus");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		ConfigOptions options = new();

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["set system host-name edge", "set bogus"], options, Ct));

		// Assert
		Assert.Equal("set bogus", exception.Command);
		Assert.True(device.InConfig);
		Assert.Equal(["set system host-name edge"], device.Candidate);
	}

	/// <summary>
	/// Verifies that the reply of the shell to a command it does not know, printed for an operational command run from the configuration mode, rejects the line.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithAnInvalidOperationalCommand_ThrowsDeviceConfigException()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		transport.On("run show interfaces ehternet\n", "run show interfaces ehternet\r\n\r\n  Invalid command: show interfaces [ehternet]\r\n\r\n[edit]\r\r\nvyos@vyos# ");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["run show interfaces ehternet"], new ConfigOptions(), Ct));

		// Assert
		Assert.Equal("run show interfaces ehternet", exception.Command);
		Assert.Equal("Invalid command:", exception.MatchedError?.Trim());
	}

	#endregion
}
