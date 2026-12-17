// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// Scripted-transcript tests of the <c>linux</c> driver (a shell on a Linux host) that read nothing of the internals of the core: the session preparation, the elevation with <c>sudo -s</c> that a configuration set makes, the shell state a configuration set leaves, the
/// cleanup and the retrieval of a configuration.
/// </summary>
/// <remarks>
/// <para>
/// The expected write sequences are the writes of a Linux shell session. The sudo lecture used by the elevation tests is the transcript of a first <c>sudo</c> captured live from <c>linuxserver/openssh-server</c> (Alpine, sudo 1.9.17p2); see <see cref="LinuxShellScript"/>. The tests that
/// read the base prompt that the session found, the state of its escape sequences, or the privileged, configuration-mode and save entry points of the session are in the test project of the core; the elevation is exercised here through the public entry point that uses it, the sending of a
/// configuration set.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LinuxSessionTests
{
	private const string SSHD_CONFIG_COMMAND = "cat /etc/ssh/sshd_config";

	private const string ELEVATION_FAILED = "The session could not elevate privileges to root through the privileged-mode command of this driver, because the credentials supplied were not accepted. No further attempt was made.";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	// These tests are about the elevation, not about rejected lines: the scripted shell prints no error text to match, so the explicit empty pattern is the opt-out that Linux asks for.
	private static readonly ConfigOptions _withoutDetection = new() { ErrorPattern = string.Empty };

	#region Session preparation

	/// <summary>
	/// Verifies the writes of Linux session preparation: two line feeds that find the prompt, and nothing else (no paging command, no terminal setup).
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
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
		Assert.False(shell.IsRoot);
		Assert.False(shell.LoggedOut);
	}

	/// <summary>
	/// Verifies that command output comes back without the trailing prompt, and that ANSI noise around the prompts (bracketed paste mode) does not disturb it: line feeds are normalized before escape sequences are stripped, so the carriage return that follows the "bracketed paste off"
	/// sequence survives as a blank line, and no escape character is left.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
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
		Assert.Equal("\n6.8.0-generic", result.Output);
		Assert.DoesNotContain('\u001b', result.Output);
		Assert.Equal("nettiller@linux01:~$", result.Prompt);
	}

	/// <summary>
	/// Verifies the writes of one command and that the output comes back without the trailing prompt when there is no noise.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendCommandAsync_Command_WritesItAndReturnsTheOutputWithoutThePrompt()
	{
		// Arrange
		LinuxShellScript shell = new();
		shell.Outputs["uname -r"] = ["6.8.0-generic"];
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("uname -r", null, Ct);

		// Assert
		Assert.Equal(["\n", "uname -r\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal("nettiller@linux01:~$", result.Prompt);
	}

	#endregion

	#region Configuration retrieval

	/// <summary>
	/// Verifies that without a configured command no configuration source can be read, and that the refusal is made before anything is written.
	/// </summary>
	/// <param name="source">The configuration source.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(ConfigSource.Running)]
	[InlineData(ConfigSource.Startup)]
	public async Task GetConfigAsync_WithoutAConfiguredCommand_IsUnsupportedAndWritesNothing(ConfigSource source)
	{
		// Arrange
		LinuxShellScript shell = new();
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		int writes = transport.Writes.Count;

		// Act
		Task<string> config = session.GetConfigAsync(source, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => config);
		Assert.Equal(writes, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that a session of a driver that the update verb gave a command runs the command and returns its output as the running configuration, and that the startup configuration stays unsupported.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task GetConfigAsync_WithAConfiguredDriver_ReturnsTheCommandOutputForTheRunningConfigurationOnly()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.UpdateLinuxDriver(static options => options.RunningConfigCommand = SSHD_CONFIG_COMMAND));
		LinuxShellScript shell = new();
		shell.Outputs[SSHD_CONFIG_COMMAND] = ["Port 22", "PermitRootLogin no"];
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("linux", _time, driverRegistry: registry));
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string config = await session.GetConfigAsync(ConfigSource.Running, Ct);
		Task<string> startup = session.GetConfigAsync(ConfigSource.Startup, Ct);

		// Assert
		Assert.Equal("Port 22\nPermitRootLogin no", config);
		Assert.Equal(["\n", SSHD_CONFIG_COMMAND + "\n"], transport.Writes.Skip(writesAfterOpen));
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => startup);
	}

	#endregion

	#region Privilege elevation through a configuration set

	/// <summary>
	/// Verifies the writes of a configuration set sent as a user: the shell is elevated with <c>sudo -s</c>, the password answers the request once, the lines run in the root shell, and the root shell is left with <c>exit</c> afterwards, so the session ends as a user again.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_AsAUser_ElevatesRunsAndDropsBack()
	{
		// Arrange
		LinuxShellScript shell = new();
		shell.Outputs["systemctl restart sshd"] = ["restarted"];
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["systemctl restart sshd"], _withoutDetection, Ct);

		// Assert
		Assert.Equal(["\n", "sudo -s\n", "s3cret\n", "\n", "\n", "systemctl restart sshd\n", "\n", "exit\n", "\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Contains("restarted", result.Output, StringComparison.Ordinal);
		Assert.False(shell.IsRoot);
		Assert.False(shell.LoggedOut);
		Assert.Empty(shell.TypedAhead);
	}

	/// <summary>
	/// Verifies that a session that logged in as root never leaves its shell after a configuration set and never sends <c>sudo</c>.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_AsRoot_DoesNotExitTheShell()
	{
		// Arrange
		LinuxShellScript shell = new("root");
		shell.Outputs["echo hi"] = ["hi"];
		ScriptedDeviceTransport transport = shell.Attach(_time);
		DeviceConnectionOptions options = TestSessions.Options("linux", _time, username: "root");
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Act
		await session.SendConfigAsync(["echo hi"], _withoutDetection, Ct);

		// Assert
		Assert.False(shell.LoggedOut);
		Assert.True(shell.IsRoot);
		Assert.DoesNotContain("exit\n", transport.Writes);
		Assert.DoesNotContain("sudo -s\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a first <c>sudo</c>, which prints the sudo lecture before the password request, elevates like any other, whether the lecture arrives in one piece or in pieces that are cut right after each indented <c>#</c>: at some moment the text read so far ends in a <c>#</c>,
	/// and that must not be taken for the root prompt (the password request would then never be answered, and the Enter key of the prompt probe would answer it with an empty password). The password is written once, nothing typed ahead is lost, and the shell is a user shell afterwards.
	/// </summary>
	/// <param name="splitLecture">Whether the lecture arrives in pieces.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendConfigAsync_WithASudoLecture_AnswersThePasswordRequestOnce(bool splitLecture)
	{
		// Arrange
		LinuxShellScript shell = new(sudoLecture: true, splitLecture: splitLecture);
		shell.Outputs["id -u"] = ["0"];
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["id -u"], _withoutDetection, Ct);

		// Assert
		Assert.Equal(["\n", "sudo -s\n", "s3cret\n", "\n", "\n", "id -u\n", "\n", "exit\n", "\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Contains("0", result.Output, StringComparison.Ordinal);
		Assert.Empty(shell.TypedAhead);
		Assert.False(shell.IsRoot);
	}

	/// <summary>
	/// Verifies that the lecture is shown once, like the default of <c>sudo</c>, and that a second configuration set in the same session elevates again without it.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_TwiceAfterTheLecture_ElevatesBothTimes()
	{
		// Arrange
		LinuxShellScript shell = new(sudoLecture: true, splitLecture: true);
		shell.Outputs["id -u"] = ["0"];
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		_ = await session.SendConfigAsync(["id -u"], _withoutDetection, Ct);
		int writesAfterFirst = transport.Writes.Count;

		// Act
		ConfigResult second = await session.SendConfigAsync(["id -u"], _withoutDetection, Ct);

		// Assert
		Assert.Equal(["\n", "sudo -s\n", "s3cret\n", "\n", "\n", "id -u\n", "\n", "exit\n", "\n", "\n"], transport.Writes.Skip(writesAfterFirst));
		Assert.Contains("0", second.Output, StringComparison.Ordinal);
		Assert.False(shell.IsRoot);
	}

	/// <summary>
	/// Verifies that a prompt the shell writes in two pieces is not mistaken for a shell that is not root: the root prompt of a real shell can arrive as <c>root@host:~</c> and, a moment later, <c># </c>; the check of the prompt must wait for the second piece instead of looking for the
	/// <c>#</c> in the first one. The configuration set elevates and runs its line.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheRootPromptArrivesInTwoPieces_ElevatesInsteadOfFailing()
	{
		// Arrange
		LinuxShellScript shell = new(splitPrompt: true);
		shell.Outputs["id -u"] = ["0"];
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["id -u"], _withoutDetection, Ct);

		// Assert
		Assert.Contains("0", result.Output, StringComparison.Ordinal);
		Assert.Contains("sudo -s\n", transport.Writes);
		Assert.False(shell.IsRoot);
	}

	/// <summary>
	/// Verifies that the user prompt, which is not root, is still reported as not root when it arrives in two pieces: the wait for the second piece must not turn "not root" into "root". A root shell is reported as root.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task IsEnabledAsync_WhenThePromptArrivesInTwoPieces_ReportsTheShellItIs()
	{
		// Arrange
		LinuxShellScript user = new(splitPrompt: true);
		ScriptedDeviceTransport userTransport = user.Attach(_time);
		await using DeviceSession userSession = await TestSessions.OpenAsync("linux", userTransport, _time);
		LinuxShellScript root = new("root", splitPrompt: true);
		ScriptedDeviceTransport rootTransport = root.Attach(_time);
		DeviceConnectionOptions rootOptions = TestSessions.Options("linux", _time, username: "root");
		await using DeviceSession rootSession = await TestSessions.OpenAsync(rootTransport, rootOptions);

		// Act
		bool userEnabled = await userSession.IsEnabledAsync(Ct);
		bool rootEnabled = await rootSession.IsEnabledAsync(Ct);

		// Assert
		Assert.False(userEnabled);
		Assert.False(user.IsRoot);
		Assert.True(rootEnabled);
		Assert.True(root.IsRoot);
	}

	/// <summary>
	/// Verifies that a wrong <c>sudo</c> password fails with a mode exception that carries the message of the driver and the enable kind, writes the password once and no second attempt, and leaves the shell a user shell, with and without the lecture.
	/// </summary>
	/// <param name="lecture">Whether the first <c>sudo</c> prints the lecture before the request.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendConfigAsync_WithAWrongPassword_ThrowsDeviceModeExceptionAndNeverReachesRoot(bool lecture)
	{
		// Arrange
		LinuxShellScript shell = new(sudoPassword: "different", sudoLecture: lecture, splitLecture: lecture);
		ScriptedDeviceTransport transport = shell.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.SendConfigAsync(["id -u"], _withoutDetection, Ct));

		// Assert
		Assert.Contains(ELEVATION_FAILED, exception.Message, StringComparison.Ordinal);
		Assert.Equal(DeviceModeKind.Enable, exception.Kind);
		Assert.False(shell.IsRoot);
		Assert.Equal(1, transport.Writes.Count(static write => write == "s3cret\n"));
		Assert.DoesNotContain("id -u\n", transport.Writes);
	}

	#endregion

	#region Cleanup

	/// <summary>
	/// Verifies that disposing right after the open, whose last prompt still shows the user shell, logs out with <c>exit</c> at once: the mode is known, so no Enter asks for it first.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task DisposeAsync_AsAUser_WritesExitAtOnce()
	{
		// Arrange
		LinuxShellScript shell = new();
		ScriptedDeviceTransport transport = shell.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["exit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(shell.LoggedOut);
	}

	/// <summary>
	/// Verifies that disposing a session after a configuration set that was sent as a user writes one <c>exit</c> only: the set dropped back to the user shell, so there is no root shell to leave first. Disposing a session that is still elevated is tested in the test project
	/// of the core, which reaches the privileged entry point of the session.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task DisposeAsync_AfterAConfigurationSetAsAUser_OnlyLogsOut()
	{
		// Arrange
		LinuxShellScript shell = new();
		ScriptedDeviceTransport transport = shell.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		_ = await session.SendConfigAsync(["id -u"], _withoutDetection, Ct);
		int writesAfterConfig = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.True(shell.LoggedOut);
		Assert.Equal(["exit\n"], transport.Writes.Skip(writesAfterConfig));
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that a root login skips the root-shell exit and only logs out.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task DisposeAsync_AsRoot_OnlyLogsOut()
	{
		// Arrange
		LinuxShellScript shell = new("root");
		ScriptedDeviceTransport transport = shell.Attach(_time);
		DeviceConnectionOptions options = TestSessions.Options("linux", _time, username: "root");
		DeviceSession session = await TestSessions.OpenAsync(transport, options);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["exit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(shell.LoggedOut);
	}

	#endregion

	#region Protocols

	/// <summary>
	/// Verifies that the Linux driver serves SSH only: a session over a protocol that logs in with a dialog in the session (Telnet) is refused as unsupported and the transport is disposed.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_LinuxOverTelnet_IsUnsupported()
	{
		// Arrange
		LinuxShellScript shell = new();
		ScriptedDeviceTransport transport = shell.Attach(_time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("linux", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => open);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that the registry of a host that did not add the driver cannot open a session for the device type <c>linux</c>: the type is unknown there, and the transport is disposed.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_LinuxOnAHostWithoutTheDriver_IsUnsupported()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.RemoveLinuxDriver());
		LinuxShellScript shell = new();
		ScriptedDeviceTransport transport = shell.Attach(_time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync(transport, TestSessions.Options("linux", _time, driverRegistry: registry));

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => open);
		Assert.True(transport.Disposed);
	}

	#endregion
}
