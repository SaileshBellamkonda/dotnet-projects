// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Scripted-transcript tests of the <c>linux</c> driver (a shell on a Linux host) that read the internals of the session: the base prompt it found, the escape-code state, and the privileged, configuration-mode and save entry points.
/// </summary>
/// <remarks>
/// Expected write sequences are the writes of a Linux shell session: preparation, enable,
/// exit-enable-mode, and configuration steps. The sudo lecture used by the elevation tests is the transcript of a first sudo captured
/// live from <c>linuxserver/openssh-server</c> (Alpine, sudo 1.9.17p2); see <see cref="LinuxShellScript"/>.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LinuxDriverTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies the writes of Linux session preparation and the detected base prompt.
	/// </summary>
	[Fact]
	public async Task OpenAsync_Linux_WritesThePreparationSequence()
	{
		// Arrange
		LinuxShellScript shell = new();
		ScriptedDeviceTransport transport = shell.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);

		// Assert
		Assert.Equal(["\n", "\n"], transport.Writes);
		Assert.Equal("nettiller@linux01:~", session.BasePrompt);
		Assert.True(session.StripEscapeSequences);
	}

	/// <summary>
	/// Verifies that ANSI noise around prompts (bracketed paste mode) does not disturb detection, and pins the reference
	/// pipeline order: line feeds are normalized before escape sequences are stripped, so the carriage return that follows
	/// the "bracketed paste off" sequence survives as a blank line.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithAnsiNoise_ReturnsCleanOutput()
	{
		// Arrange
		LinuxShellScript shell = new(ansiNoise: true);
		shell.Outputs["uname -r"] = ["6.8.0-generic"];
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync("uname -r", null, Ct);

		// Assert
		Assert.Equal("nettiller@linux01:~", session.BasePrompt);
		Assert.Equal("\n6.8.0-generic", result.Output);
		Assert.DoesNotContain('\u001b', result.Output);
	}

	/// <summary>
	/// Verifies that there is no paging to disable, and no config retrieval or saving.
	/// </summary>
	[Fact]
	public async Task LinuxSession_HasNoPagingConfigRetrievalOrSave()
	{
		// Arrange
		LinuxShellScript shell = new();
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		int writes = transport.Writes.Count;

		// Act
		Task<string> save = session.SaveConfigAsync(cancellationToken: Ct);
		Task<string> config = session.GetConfigAsync(ConfigSource.Running, Ct);

		// Assert
		Assert.Equal(writes, transport.Writes.Count);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => save);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => config);
	}

	#endregion

	#region Privilege escalation

	/// <summary>
	/// Verifies the sudo exchange and that the base prompt follows the privilege change.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WithCorrectPassword_BecomesRootAndUpdatesTheBasePrompt()
	{
		// Arrange
		LinuxShellScript shell = new();
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.EnableAsync(Ct);

		// Assert
		Assert.Equal(["\n", "sudo -s\n", "s3cret\n", "\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(shell.IsRoot);
		Assert.Equal("root@linux01:~", session.BasePrompt);
		Assert.True(await session.IsEnabledAsync(Ct));
	}

	/// <summary>
	/// Verifies that a wrong sudo password fails with a mode exception and leaves the shell unprivileged.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WithWrongPassword_ThrowsDeviceModeException()
	{
		// Arrange
		LinuxShellScript shell = new(sudoPassword: "different");
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnableAsync(Ct));

		// Assert
		Assert.Contains("elevate privileges", exception.Message, StringComparison.Ordinal);
		Assert.Equal(DeviceModeKind.Enable, exception.Kind);
		Assert.False(shell.IsRoot);
	}

	/// <summary>
	/// Verifies that enabling as root only checks the state.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WhenAlreadyRoot_OnlyChecksTheState()
	{
		// Arrange
		LinuxShellScript shell = new("root");
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.EnableAsync(Ct);

		// Assert
		Assert.Equal(string.Empty, output);
		Assert.Equal(["\n"], transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that leaving the root shell restores the user prompt and base prompt.
	/// </summary>
	[Fact]
	public async Task ExitEnableModeAsync_FromRoot_RestoresTheUserShell()
	{
		// Arrange
		LinuxShellScript shell = new();
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		await session.EnableAsync(Ct);

		// Act
		await session.ExitEnableModeAsync(Ct);

		// Assert
		Assert.False(shell.IsRoot);
		Assert.Equal("nettiller@linux01:~", session.BasePrompt);
		Assert.False(await session.IsEnabledAsync(Ct));
	}

	/// <summary>
	/// Verifies that a first sudo, which prints the sudo lecture before the password request, elevates like any other. The lecture
	/// arrives in separate pieces that are cut right after each indented <c>#</c>, so at some moment the text read so far ends in a
	/// <c>#</c>; that must not be taken for the root prompt (the password request would then never be answered, and the Enter key of
	/// the prompt probe would answer it with an empty password).
	/// </summary>
	[Fact]
	public async Task EnableAsync_WithSudoLectureSplitAfterEachHash_AnswersThePasswordRequest()
	{
		// Arrange
		LinuxShellScript shell = new(sudoLecture: true, splitLecture: true);
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.EnableAsync(Ct);

		// Assert
		Assert.Equal(["\n", "sudo -s\n", "s3cret\n", "\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Empty(shell.TypedAhead);
		Assert.True(shell.IsRoot);
		Assert.Equal("root@linux01:~", session.BasePrompt);
		Assert.True(await session.IsEnabledAsync(Ct));
	}

	/// <summary>
	/// Verifies that a sudo lecture that arrives in one piece elevates as well.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WithSudoLectureInOnePiece_AnswersThePasswordRequest()
	{
		// Arrange
		LinuxShellScript shell = new(sudoLecture: true);
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.EnableAsync(Ct);

		// Assert
		Assert.Equal(["\n", "sudo -s\n", "s3cret\n", "\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(shell.IsRoot);
	}

	/// <summary>
	/// Verifies that a prompt the shell writes in two pieces is not mistaken for a shell that is not root. The root prompt of a real shell can arrive as
	/// <c>root@host:~</c> and, a moment later, <c># </c>; the check of the prompt reads the whole line and must wait for the second piece instead of looking for
	/// the <c>#</c> in the first one. Without that wait, about one elevation in a hundred under load ended intermittently with the mode failure although the shell had become root.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WhenTheRootPromptArrivesInTwoPieces_ElevatesInsteadOfFailing()
	{
		// Arrange
		LinuxShellScript shell = new(splitPrompt: true);
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);

		// Act
		await session.EnableAsync(Ct);

		// Assert
		Assert.True(shell.IsRoot);
		Assert.Equal("root@linux01:~", session.BasePrompt);
		Assert.True(await session.IsEnabledAsync(Ct));
		Assert.True(await session.IsInConfigModeAsync(Ct));
	}

	/// <summary>
	/// Verifies that the lecture is shown once (like sudo's default) and that a second elevation in the same session still works.
	/// </summary>
	[Fact]
	public async Task EnableAsync_SecondElevationAfterTheLecture_Works()
	{
		// Arrange
		LinuxShellScript shell = new(sudoLecture: true, splitLecture: true);
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		await session.EnableAsync(Ct);
		await session.ExitEnableModeAsync(Ct);

		// Act
		await session.EnableAsync(Ct);

		// Assert
		Assert.True(shell.IsRoot);
		Assert.Equal("root@linux01:~", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a wrong sudo password after the lecture still fails with a mode exception and never reaches root.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WithSudoLectureAndWrongPassword_ThrowsDeviceModeException()
	{
		// Arrange
		LinuxShellScript shell = new(sudoPassword: "different", sudoLecture: true, splitLecture: true);
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnableAsync(Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Enable, exception.Kind);
		Assert.False(shell.IsRoot);
		Assert.Contains("s3cret\n", transport.Writes);
	}

	#endregion

	#region Configuration mode (root shell)

	/// <summary>
	/// Verifies that configuration mode means a root shell: sending commands elevates and then drops back.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AsAUser_ElevatesRunsAndDropsBack()
	{
		// Arrange
		LinuxShellScript shell = new();
		shell.Outputs["systemctl restart sshd"] = ["restarted"];
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["systemctl restart sshd"], new ConfigOptions { ErrorPattern = string.Empty }, Ct);

		// Assert
		Assert.Contains("restarted", result.Output, StringComparison.Ordinal);
		Assert.Contains("sudo -s\n", transport.Writes);
		Assert.False(shell.IsRoot);
		Assert.Equal("nettiller@linux01:~", session.BasePrompt);
	}

	#endregion

	#region Cleanup

	/// <summary>
	/// Verifies that disposing an elevated session leaves the root shell first, then logs out.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhileElevated_LeavesTheRootShellThenLogsOut()
	{
		// Arrange
		LinuxShellScript shell = new();
		ScriptedDeviceTransport transport = shell.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		await session.EnableAsync(Ct);

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.True(shell.LoggedOut);
		Assert.Equal(2, transport.Writes.Count(static write => write == "exit\n"));
		Assert.True(transport.Disposed);
	}

	#endregion
}
