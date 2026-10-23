// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Scripted-transcript tests of the <c>vyos</c> driver that read the internals of the session: the base prompt it found, the driver of the session, the privileged-mode and configuration-mode entry points and the save entry point.
/// </summary>
/// <remarks>
/// The driver and its platform belong to the Vyos package, whose own test project holds every test that needs the public surface only (the commands, the configuration sets, the commit, the cleanup, the retrieval and the registration). The tests here take the driver
/// from the public registry of the default drivers and never build it by hand. Expected write sequences are the writes of the documented VyOS dialogue: session preparation, the search for the base prompt, the check of the configuration mode, entering and leaving the
/// mode, commit and save.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VyosDriverTests
{
	private const string BASE_PROMPT = "vyos@vyos";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies the exact writes of VyOS session preparation: Enter, prompt detection, terminal width, then terminal length.
	/// </summary>
	[Fact]
	public async Task OpenAsync_Vyos_WritesThePreparationSequence()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Assert
		Assert.Equal("vyos", session.Driver.Platform.Name);
		Assert.Equal(["\n", "\n", "set terminal width 512\n", "set terminal length 0\n"], transport.Writes);
		Assert.Equal(BASE_PROMPT, session.BasePrompt);
	}

	/// <summary>
	/// Verifies that every device type of the family (including the Vyatta and Brocade names) runs the VyOS driver.
	/// </summary>
	[Theory]
	[InlineData("vyos")]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public async Task OpenAsync_VyosDeviceTypes_UseTheVyosDriver(string deviceType)
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);

		// Assert
		Assert.Equal("vyos", session.Driver.Platform.Name);
		Assert.Equal(BASE_PROMPT, session.BasePrompt);
	}

	/// <summary>
	/// Verifies that the base prompt is <c>user@hostname</c>: the terminator and the two characters before it are removed.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithOtherUserAndHostname_SetsUserAtHostnameAsTheBasePrompt()
	{
		// Arrange
		VyosScript device = new("edge-router-01", "admin");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Assert
		Assert.Equal("admin@edge-router-01", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that neither preparation step depends on the echo of its command: the open succeeds when both echoes arrive broken, and a repaint of the paging line that has no prompt behind it and comes 250 ms late is taken in by the 300 ms of quiet of the paging step.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_WithBrokenEchoesAndALateRepaint_PreparesTheSessionAndKeepsTheNextReplyWhole()
	{
		// Arrange
		VyosScript device = new();
		device.ShowOutputs["show version"] = ["Version:          VyOS 2026.03"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On("set terminal width 512\n", "set terminal wid\rth 512\r\nvyos@vyos:~$ ");
		transport.On("set terminal length 0\n", [new ScriptChunk("s\ret terminal length 0\r\n"), new ScriptChunk("vyos@vyos:~$ set terminal length 0", TimeSpan.FromMilliseconds(250))]);
		TimeSpan start = _time.Elapsed;

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		TimeSpan opened = _time.Elapsed - start;
		CommandResult result = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal(TimeSpan.FromMilliseconds(1150), opened);
		Assert.Equal("Version:          VyOS 2026.03", result.Output);
		Assert.Equal("vyos@vyos:~$", result.Prompt);
	}

	/// <summary>
	/// Verifies that the base prompt is <c>user@host</c> whatever working directory the operational prompt shows.
	/// </summary>
	/// <param name="prompt">The operational prompt of the device.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("vyos@vyos:~$ ")]
	[InlineData("vyos@vyos:/config/auth$ ")]
	[InlineData("vyos@vyos:/tmp/a:b$ ")]
	public async Task OpenAsync_InAnyWorkingDirectory_SetsUserAtHostnameAsTheBasePrompt(string prompt)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(prompt);
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On("\n", "\r\n" + prompt);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Assert
		Assert.Equal(BASE_PROMPT, session.BasePrompt);
	}

	#endregion

	#region Enable mode (none)

	/// <summary>
	/// Verifies that VyOS has no enable mode: the session is always privileged and enable never touches the device.
	/// </summary>
	[Fact]
	public async Task EnableModeMethods_OnVyos_NeverTouchTheDevice()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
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
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string enterOutput = await session.EnterConfigModeAsync(null, Ct);
		bool inConfig = await session.IsInConfigModeAsync(Ct);
		await session.ExitConfigModeAsync(Ct);
		bool stillInConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.True(inConfig);
		Assert.False(stillInConfig);
		Assert.Contains("[edit]", enterOutput, StringComparison.Ordinal);
		Assert.Equal(
			["\n", "configure\n", "\n", "\n", "\n", "exit\n", "\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
	}

	#endregion

	#region Commit

	/// <summary>
	/// Verifies that prompt-like text (<c>#</c>, the base prompt) inside the comment does not end the read at the command echo.
	/// </summary>
	[Theory]
	[InlineData("CHG #123")]
	[InlineData("moved to vyos@vyos")]
	public async Task CommitAsync_WithPromptLikeTextInComment_ReadsThroughToThePrompt(string comment)
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		string output = await session.CommitAsync(comment, Ct);

		// Assert
		Assert.Equal([$"commit comment \"{comment}\""], device.Commits);
		Assert.EndsWith("vyos@vyos# ", output, StringComparison.Ordinal);
		Assert.True(await session.IsInConfigModeAsync(Ct));
	}

	#endregion

	#region Save

	/// <summary>
	/// Verifies that saving with uncommitted changes is refused, because the save would not hold them, and that once leaving configuration mode has discarded them the save goes through.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithUncommittedChanges_IsRefusedUntilLeavingDiscardsThem()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		await session.SendConfigAsync(["set system host-name edge"], null, Ct);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SaveConfigAsync(cancellationToken: Ct));
		int savesAfterTheRefusal = device.SaveCount;
		await session.ExitConfigModeAsync(Ct);
		await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Contains("not committed", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(0, savesAfterTheRefusal);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Running);
		Assert.Equal(1, device.SaveCount);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a save the device answers with error text (the line a real VyOS printed when it could not write <c>config.boot</c>) raises a configuration exception (after leaving
	/// configuration mode) that carries the device output but not in its message.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WhenTheDeviceAnswersWithErrorText_ThrowsDeviceConfigException()
	{
		// Arrange
		VyosScript device = new() { FailSave = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SaveConfigAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal("save", exception.Command);
		Assert.Contains("failed to write config file", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("failed to write config file", exception.Message, StringComparison.Ordinal);
		Assert.False(device.InConfig);
		Assert.Equal(0, device.SaveCount);
	}

	/// <summary>
	/// Verifies that a save asked in the operational mode enters the configuration mode, refreshes the prompt, saves once and ends in the operational mode, with the silent reply and with the <c>Done</c> of older releases.
	/// </summary>
	/// <param name="verbose">Whether the device prints the reply of older releases.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SaveConfigAsync_FromOperationalMode_SavesOnceInConfigModeAndLeavesIt(bool verbose)
	{
		// Arrange
		VyosScript device = new() { SaveStyle = verbose ? VyosScript.SaveReplyStyle.Verbose : VyosScript.SaveReplyStyle.Silent };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		List<string> writes = [.. transport.Writes.Skip(writesAfterOpen)];
		Assert.Equal(["configure\n", "save\n", "exit\n"], writes.Where(static write => write != "\n"));
		Assert.Equal("\n", writes[writes.IndexOf("save\n") - 1]);
		Assert.Equal(1, device.SaveCount);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that only a <c>Done</c> on a line of its own at the end of the reply counts as a success: any other text is a failed save.
	/// </summary>
	/// <param name="text">What the device prints in reply to the save.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("Not Done")]
	[InlineData("Done\r\nfailed to write config file")]
	[InlineData("Saving configuration to '/config/config.boot'...")]
	public async Task SaveConfigAsync_WhenTheReplyDoesNotEndInADoneLine_ThrowsDeviceConfigException(string text)
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		transport.On("save\n", $"save\r\n{text}\r\n[edit]\r\nvyos@vyos# ");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SaveConfigAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal("save", exception.Command);
		Assert.False(device.InConfig);
	}

	#endregion

	#region The mode check

	/// <summary>
	/// Verifies that a prompt left over from an earlier command cannot answer the mode check: the buffer is cleared before the Enter key is written, so a configuration prompt that is still
	/// buffered does not make an operational session look like a configuration session (leaving "configuration mode" would then log the session out), even when the device answers the Enter key
	/// later than the short silence the check watches for (400 ms here). Fails on a read that does not clear the buffer first.
	/// </summary>
	[Fact]
	public async Task IsInConfigModeAsync_WhenAStaleConfigurationPromptIsBuffered_AnswersFromTheNewPrompt()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		transport.Emit("[edit]\r\nvyos@vyos# ");
		transport.On("\n", [new ScriptChunk("\r\nvyos@vyos:~$ ", TimeSpan.FromMilliseconds(400))]);

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.False(inConfig);
	}

	/// <summary>
	/// Verifies that the last prompt of the reply decides the mode when VyOS prints a configuration prompt before the operational one in the same answer (it reprints the prompt it was showing).
	/// </summary>
	[Fact]
	public async Task IsInConfigModeAsync_WhenTheReplyHoldsAConfigurationPromptThenTheOperationalOne_UsesTheLastOne()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		transport.On("\n", "\r\n[edit]\r\r\nvyos@vyos# \r\nvyos@vyos:~$ ");

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.False(inConfig);
	}

	/// <summary>
	/// Verifies that a prompt repainted a moment after the answer is part of it: the operational prompt, repainted 150 ms later behind a stale configuration prompt, is the last one and wins.
	/// </summary>
	[Fact]
	public async Task IsInConfigModeAsync_WhenTheLastPromptArrivesAfterAShortGap_UsesTheLastOne()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		transport.On("\n", [new ScriptChunk("\r\n[edit]\r\r\nvyos@vyos# "), new ScriptChunk("\r\nvyos@vyos:~$ ", TimeSpan.FromMilliseconds(150))]);

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.False(inConfig);
	}

	#endregion
}
