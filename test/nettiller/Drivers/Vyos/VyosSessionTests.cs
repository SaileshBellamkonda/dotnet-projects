// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

/// <summary>
/// Scripted-transcript tests of the <c>vyos</c> driver that read nothing of the internals of the core: the registration of the three keys, the session preparation, the commands, the configuration sets and the rejections they meet, the commit with its comment, the save, the
/// retrieval of a configuration, the cleanup, the waiting of the session and the shell state a configuration set leaves.
/// </summary>
/// <remarks>
/// <para>
/// Expected write sequences are the writes of the documented VyOS dialogue, played by a small simulator (see <c>VyosScript</c>): session preparation, the check of the configuration mode, entering and leaving the mode, commit, sending a configuration set, save, and the cleanup
/// that logs out. The tests that read the base prompt that the session found, the driver of the session, or the privileged, configuration-mode and save entry points of the session are in the test project of the core; the configuration mode and the save are exercised here through
/// the public entry points that use them, the sending of a configuration set and the entering and leaving of the mode. The package declares no read of its own: every read of the session (login, prompt, paging, mode switches, commit, save) is a read of the descriptor-driven flows
/// of NetTiller.Core, and its limits are pinned there; what the data of this package decides about them (the settle of the paging step, the late prompt of a commit, the commit timeout that the description leaves at the default) is pinned here with exact elapsed values on the fake
/// clock.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class VyosSessionTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region The commands and the configuration sets

	/// <summary>
	/// Verifies that committing from operational mode enters configuration mode first and sends a plain <c>commit</c>
	/// after detecting the prompt.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task CommitAsync_FromOperationalMode_EntersConfigModeThenCommits()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Equal(["\n", "configure\n", "\n", "\n", "commit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.EndsWith("vyos@vyos# ", output, StringComparison.Ordinal);
		Assert.Equal(["commit"], device.Commits);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that the comment of <see cref="DeviceSession.CommitAsync"/> is quoted.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task CommitAsync_WithComment_SendsQuotedComment()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		await session.CommitAsync("Nightly change", Ct);

		// Assert
		Assert.Equal(["commit comment \"Nightly change\""], device.Commits);
	}

	/// <summary>
	/// Verifies that both failure texts of a rejected commit raise a configuration exception that carries the device output but
	/// not in its message.
	/// </summary>
	/// <param name="failureText">The failure text that the device prints.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("Commit failed")]
	[InlineData("Failed to generate committed config")]
	public async Task CommitAsync_WhenTheDeviceReportsFailure_ThrowsDeviceConfigException(string failureText)
	{
		// Arrange
		VyosScript device = new() { FailCommits = true, CommitFailureText = failureText };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("commit", exception.Command);
		Assert.Equal(failureText, exception.MatchedError);
		Assert.Contains(failureText, exception.Output, StringComparison.Ordinal);
		Assert.Contains("does not exist!", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain(failureText, exception.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a comment with a forbidden character is rejected before anything is sent: a double quote, a backslash, a
	/// control character, and (defensively, because the VyOS CLI is a shell) <c>$</c>, a backtick, and <c>!</c>.
	/// </summary>
	/// <param name="comment">The comment.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("say \"hi\"")]
	[InlineData("trailing backslash\\")]
	[InlineData("line one\nline two")]
	[InlineData("bad\rcomment")]
	[InlineData("run $(reboot)")]
	[InlineData("run `reboot`")]
	[InlineData("hello!")]
	public async Task CommitAsync_WithInvalidComment_ThrowsArgumentExceptionWithoutWriting(string comment)
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => session.CommitAsync(comment, Ct));

		// Assert
		Assert.Equal("comment", exception.ParamName);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that the commit model is advertised, so the engine and callers can guard against uncommitted candidates.
	/// </summary>
	[Fact]
	public void Driver_CommitModel_RequiresCommitToPersist()
	{
		// Arrange
		DeviceDriver driver = TestRegistries.Build(static drivers => drivers.AddVyosDriver()).Resolve("vyos");

		// Act & Assert
		Assert.True(driver.RequiresCommitToPersist);
		Assert.True(driver.SupportsCommit);
		Assert.False(driver.SupportsEnableMode);
	}

	/// <summary>
	/// Verifies that commit and save requested together commit first and then save, and both are reported.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfterAndSaveAfter_CommitsThenSaves()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["set system host-name edge"], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.True(result.Saved);
		Assert.Equal(["set system host-name edge"], device.Running);
		Assert.Equal(1, device.SaveCount);
		Assert.False(device.InConfig);
		Assert.True(transport.Writes.ToList().IndexOf("commit\n") < transport.Writes.ToList().IndexOf("save\n"));
	}

	/// <summary>
	/// Verifies that only the running configuration can be retrieved.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task GetConfigAsync_WithRunningAndStartup_SupportsOnlyRunning()
	{
		// Arrange
		VyosScript device = new();
		device.ShowOutputs["show configuration"] = ["system {", "    host-name vyos", "}"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		string running = await session.GetConfigAsync(ConfigSource.Running, Ct);
		Task<string> startup = session.GetConfigAsync(ConfigSource.Startup, Ct);

		// Assert
		Assert.Equal("system {\n    host-name vyos\n}", running);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => startup);
	}

	/// <summary>
	/// Verifies that disposing in operational mode checks configuration mode and then logs out with <c>exit</c>.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task DisposeAsync_InOperationalMode_WritesEnterThenExit()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "exit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that disposing in configuration mode with uncommitted changes discards them (<c>exit discard</c>) and logs out.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task DisposeAsync_InConfigModeWithUncommittedChanges_DiscardsThemAndLogsOut()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		await session.SendConfigAsync(["set system host-name edge"], null, Ct);
		int writesBeforeDispose = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "\n", "exit\n", "exit discard\n", "\n", "exit\n"], transport.Writes.Skip(writesBeforeDispose));
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Running);
		Assert.True(device.LoggedOut);
	}

	/// <summary>
	/// Verifies that opening and closing a session waits for no quiet period: a two-second quiet read would make a VyOS session spend most of its time waiting although the device answers in
	/// a fraction of a second, so the open takes exactly 900 ms and the close exactly 200 ms of fake time. Fails on the quiet-period reads.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAndDisposeAsync_Vyos_WaitForNoQuietPeriod()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		TimeSpan start = _time.Elapsed;

		// Act
		DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		TimeSpan opened = _time.Elapsed - start;
		await session.DisposeAsync();
		TimeSpan closed = _time.Elapsed - start - opened;

		// Assert
		Assert.Equal(TimeSpan.FromMilliseconds(900), opened);
		Assert.Equal(TimeSpan.FromMilliseconds(200), closed);
	}

	/// <summary>
	/// Verifies that a configuration push with commit (enter, lines, commit, leave, close) waits for no quiet period either: with the old reads it took more than ten seconds of fake time
	/// (five or six two-second waits), now it takes no fake time at all once the session is open.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfter_WaitsForNoQuietPeriod()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		TimeSpan start = _time.Elapsed;

		// Act
		await session.SendConfigAsync(["set system host-name edge"], new ConfigOptions { CommitAfter = true }, Ct);
		await session.DisposeAsync();
		TimeSpan elapsed = _time.Elapsed - start;

		// Assert
		Assert.Equal(["set system host-name edge"], device.Running);
		Assert.Equal(TimeSpan.Zero, elapsed);
	}

	/// <summary>
	/// Verifies that the refusal to exit is found when the stale configuration prompt VyOS prints first and the refusal text arrive in separate chunks: the first prompt does not end the read, so the
	/// driver still sends <c>exit discard</c> and ends in operational mode; the exit takes exactly 900 ms of fake time (the 300 ms of the gap and the waits of the descriptor-driven exit of the
	/// core). Fails on a read that stops at the first prompt.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheRefusalFollowsTheStalePromptByAGap_SendsExitDiscard()
	{
		// Arrange
		VyosScript device = new() { RefusalGap = TimeSpan.FromMilliseconds(300) };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		await session.SendConfigAsync(["set system host-name edge"], null, Ct);
		TimeSpan start = _time.Elapsed;

		// Act
		string output = await session.ExitConfigModeAsync(Ct);
		TimeSpan elapsed = _time.Elapsed - start;

		// Assert
		Assert.Contains("Cannot exit: configuration modified", output, StringComparison.Ordinal);
		Assert.Contains("exit discard\n", transport.Writes);
		Assert.Empty(device.Candidate);
		Assert.False(device.InConfig);
		Assert.Equal(TimeSpan.FromMilliseconds(900), elapsed);
	}

	/// <summary>
	/// Verifies that the parser platform of every VyOS device type is the device type without the transport suffix (the
	/// template index matches <c>.*vyos.*</c>).
	/// </summary>
	/// <param name="deviceType">The device type that is opened.</param>
	/// <param name="expected">The template platform that is expected.</param>
	[Theory]
	[InlineData("vyos", "vyos")]
	[InlineData("vyatta_vyos", "vyatta_vyos")]
	[InlineData("brocade_vyos", "brocade_vyos")]
	public void GetTemplatePlatform_WithVyosDeviceType_ReturnsTheDeviceTypeWithoutTransportSuffix(string deviceType, string expected)
	{
		// Arrange
		DeviceDriver driver = TestRegistries.Build(static drivers => drivers.AddVyosDriver()).Resolve(deviceType);

		// Act
		string platform = driver.GetTemplatePlatform(deviceType);

		// Assert
		Assert.Equal(expected, platform);
	}

	#endregion
}
