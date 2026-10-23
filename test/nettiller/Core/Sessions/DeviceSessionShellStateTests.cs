// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the shell-state rule of <see cref="DeviceSession.DisposeAsync"/>: after a cancelled or failed operation the state of the shell is unknown, so the
/// graceful driver cleanup is skipped and the transport is closed at once; after normal completion, or a failure the engine declares harmless, the cleanup runs.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionShellStateTests
{
	private const string ERROR_PATTERN = "% Invalid input.*$";

	private const string BAD_LINE = "bad line";

	private readonly ManualTimeProvider _time = new();

	private readonly CapturingLogger _logger = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, CiscoIosScript Device)> OpenIosAsync()
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_ios", _time, logger: _logger));
		return (session, transport, device);
	}

	/// <summary>Makes the device answer everything normally until <paramref name="trigger"/> is written, answer that write normally too, and then answer nothing at all.</summary>
	private static void GoSilentAfter(ScriptedDeviceTransport transport, string trigger) => GoSilent(transport, trigger, answerTrigger: true);

	/// <summary>Makes a command hang like one that is still running: the device echoes it and then answers nothing at all, not even a later Enter key.</summary>
	private static void Hang(ScriptedDeviceTransport transport, string command) => GoSilent(transport, command, answerTrigger: false);

	private static void GoSilent(ScriptedDeviceTransport transport, string trigger, bool answerTrigger)
	{
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		bool silent = false;
		transport.Responder = write =>
		{
			if (silent)
			{
				return [];
			}

			if (write.StartsWith(trigger, StringComparison.Ordinal))
			{
				silent = true;
				return answerTrigger ? inner(write) : [new ScriptChunk(write.TrimEnd('\r', '\n') + "\r\n")];
			}

			return inner(write);
		};
	}

	/// <summary>
	/// Verifies that the failure report and the flag are public: code outside the assembly, such as an activity that returns instead of raising, must be able
	/// to tell the session that an operation was interrupted, and to read what the session concluded.
	/// </summary>
	[Fact]
	public void NoteOperationFailure_AndTheFlag_ArePublic()
	{
		// Act
		MethodInfo? note = typeof(DeviceSession).GetMethod(nameof(DeviceSession.NoteOperationFailure), BindingFlags.Public | BindingFlags.Instance);
		PropertyInfo? flag = typeof(DeviceSession).GetProperty(nameof(DeviceSession.IsShellStateKnown), BindingFlags.Public | BindingFlags.Instance);

		// Assert
		Assert.NotNull(note);
		Assert.NotNull(flag);
		Assert.Equal(typeof(void), note.ReturnType);
		Assert.Equal(typeof(Exception), Assert.Single(note.GetParameters()).ParameterType);
	}

	/// <summary>
	/// Verifies that an unsupported configuration source, refused before anything was written, leaves the state known.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithASourceTheDriverCannotDisplay_LeavesTheStateKnown()
	{
		// Arrange
		ManualTimeProvider time = new();
		LinuxShellScript shell = new();
		ScriptedDeviceTransport transport = shell.Attach(time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, time);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.GetConfigAsync(ConfigSource.Running, TestSessions.Token));
		session.NoteOperationFailure(failure);

		// Assert
		Assert.True(session.IsShellStateKnown);
	}

	#region The flag

	/// <summary>
	/// Verifies that a session that has just been opened knows its shell state.
	/// </summary>
	[Fact]
	public async Task IsShellStateKnown_OnAFreshSession_IsTrue()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync();
		await using DeviceSession scope = session;

		// Act
		bool known = session.IsShellStateKnown;

		// Assert
		Assert.True(known);
	}

	/// <summary>
	/// Verifies that an ordinary failure, or a cancellation, makes the state unknown for good.
	/// </summary>
	[Fact]
	public async Task NoteOperationFailure_WithAnOrdinaryFailure_MakesTheStateUnknown()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync();
		await using DeviceSession scope = session;

		// Act
		session.NoteOperationFailure(new OperationCanceledException());
		bool knownAfterCancel = session.IsShellStateKnown;
		session.NoteOperationFailure(new DeviceUnsupportedException("harmless"));

		// Assert
		Assert.False(knownAfterCancel);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the report needs an exception, and that it can be repeated (an operation may note several failures).
	/// </summary>
	[Fact]
	public async Task NoteOperationFailure_WithNullOrRepeatedCalls_ThrowsForNullAndStaysUnknown()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync();
		await using DeviceSession scope = session;

		// Act
		session.NoteOperationFailure(new DeviceReadTimeoutException("first"));
		session.NoteOperationFailure(new DeviceReadTimeoutException("second"));

		// Assert
		Assert.Throws<ArgumentNullException>(() => session.NoteOperationFailure(null!));
		Assert.False(session.IsShellStateKnown);
	}

	#endregion

	#region Engine declarations

	/// <summary>
	/// Verifies that a rejected configuration line whose aftermath the engine cleaned up (it left configuration mode) leaves the state known.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithARejectedLine_LeavesTheStateKnownWhenConfigurationModeWasLeft()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add(BAD_LINE);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync([BAD_LINE], new ConfigOptions { ErrorPattern = ERROR_PATTERN }, Ct));
		session.NoteOperationFailure(failure);

		// Assert
		Assert.False(device.InConfig);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a rejected line with <see cref="ConfigOptions.ExitConfigMode"/> off (the caller stays in configuration mode) also leaves the state known: the device answered.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithARejectedLineAndNoExit_LeavesTheStateKnown()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add(BAD_LINE);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync([BAD_LINE], new ConfigOptions { ErrorPattern = ERROR_PATTERN, ExitConfigMode = false }, Ct));
		session.NoteOperationFailure(failure);

		// Assert
		Assert.True(device.InConfig);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that when leaving configuration mode after the rejected line fails (the device stopped answering), the configuration error is still thrown but the state is unknown.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithARejectedLineWhenLeavingConfigurationModeFails_LeavesTheStateUnknown()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add(BAD_LINE);
		GoSilentAfter(transport, BAD_LINE);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync([BAD_LINE], new ConfigOptions { ErrorPattern = ERROR_PATTERN }, Ct));
		session.NoteOperationFailure(failure);

		// Assert
		Assert.Equal(BAD_LINE, failure.Command);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a parse error raised on request, after the whole output was read, leaves the state known.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithARaisedParsingError_LeavesTheStateKnown()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.Command("show version", "Cisco IOS Software");

		// Act
		DeviceReadException failure = await Assert.ThrowsAsync<DeviceReadException>(
			() => session.SendCommandAsync("show version", new CommandOptions { ParseOutput = true, ThrowOnParseError = true }, Ct));
		session.NoteOperationFailure(failure);

		// Assert
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that an unsupported operation refused before anything was written leaves the state known.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithACommitOnAPlatformWithoutOne_LeavesTheStateKnown()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writes = transport.Writes.Count;

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => session.SendConfigAsync(["interface Gi0/1"], new ConfigOptions { CommitAfter = true }, Ct));
		session.NoteOperationFailure(failure);

		// Assert
		Assert.Equal(writes, transport.Writes.Count);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a command that never finishes (a read timeout) leaves the state unknown.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheCommandNeverFinishes_LeavesTheStateUnknown()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		Hang(transport, "show slow");

		// Act
		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.SendCommandAsync("show slow", new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(3) }, Ct));
		session.NoteOperationFailure(failure);

		// Assert
		Assert.False(session.IsShellStateKnown);
	}

	#endregion

	#region DisposeAsync

	/// <summary>
	/// Verifies that a session whose state is known logs out gracefully when it is disposed, as before.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheStateIsKnown_RunsTheDriverCleanup()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal("exit\n", transport.Writes[^1]);
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
		Assert.DoesNotContain(_logger.Entries, static entry => entry.Message.Contains("cleanup was skipped", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a session whose state is unknown writes nothing at all when it is disposed (no Enter key, no logout), closes the transport, and says so at Debug level.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheStateIsUnknown_SkipsTheDriverCleanupAndClosesTheTransport()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		int writes = transport.Writes.Count;
		session.NoteOperationFailure(new IOException("the command was interrupted"));

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(writes, transport.Writes.Count);
		Assert.False(device.LoggedOut);
		Assert.True(transport.Disposed);
		CapturedLog skipped = Assert.Single(_logger.Entries, static entry => entry.Message.Contains("cleanup was skipped", StringComparison.Ordinal));
		Assert.Equal(LogLevel.Debug, skipped.Level);
	}

	/// <summary>
	/// Verifies that skipping the cleanup does not advance the clock: a busy shell that would not answer a logout costs no read timeout.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheShellIsBusyAndTheStateIsUnknown_DoesNotWaitForTheDevice()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		Hang(transport, "show slow");
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.SendCommandAsync("show slow", new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(3) }, Ct));
		session.NoteOperationFailure(new DeviceReadTimeoutException("busy"));
		TimeSpan before = _time.Elapsed;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(before, _time.Elapsed);
		Assert.DoesNotContain("exit\n", transport.Writes);
		Assert.True(transport.Disposed);
	}

	#endregion

	#region A driver whose cleanup restores a device setting

	/// <summary>
	/// Verifies that FortiOS, whose cleanup restores the console output mode (a setting of the device, not of the session), still runs it when the state is unknown.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheStateIsUnknownAndTheDriverRestoresADeviceSetting_StillRunsTheCleanup()
	{
		// Arrange
		ManualTimeProvider time = new();
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, time);
		Assert.Equal("standard", device.OutputMode);
		Assert.True(session.Driver.CleanupRestoresDeviceSettings);
		session.NoteOperationFailure(new OperationCanceledException());
		int writes = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["config system console\n", "set output more\n", "end\n", "exit\n"], transport.Writes.Skip(writes));
		Assert.Equal("more", device.OutputMode);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that this cleanup is bounded by the close timeout: when the device stopped answering, disposal ends when the limit is reached, not after the read timeout of every step.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheRestoringCleanupHangs_EndsAtTheCloseTimeout()
	{
		// Arrange
		ManualTimeProvider time = new();
		TimeSpan closeTimeout = TimeSpan.FromSeconds(3);
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(time);
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = "fortinet",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = time,
			SessionCloseTimeout = closeTimeout,
		};
		DeviceSession session = await TestSessions.OpenAsync(transport, options);
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		bool silent = false;
		transport.Responder = write =>
		{
			if (silent)
			{
				return [];
			}

			silent = write.StartsWith("config system console", StringComparison.Ordinal);
			return inner(write);
		};
		session.NoteOperationFailure(new OperationCanceledException());
		TimeSpan before = time.Elapsed;

		// Act
		await session.DisposeAsync();

		// Assert
		TimeSpan spent = time.Elapsed - before;
		Assert.True(spent >= closeTimeout, $"The cleanup ended after {spent}, before the limit.");
		Assert.True(spent < closeTimeout + TimeSpan.FromSeconds(2), $"The cleanup took {spent}: it was not bounded by the close timeout.");
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that a driver that has nothing of the device to restore does not keep its cleanup: only the FortiOS driver, and only once it changed the output mode, does.
	/// </summary>
	[Fact]
	public async Task CleanupRestoresDeviceSettings_ForEveryOtherDriver_IsFalse()
	{
		// Arrange
		FortinetScript standard = new(outputMode: "standard");
		await using DeviceSession alreadyStandard = await TestSessions.OpenAsync("fortinet", standard.Attach(_time), _time);
		(DeviceSession ios, _, _) = await OpenIosAsync();
		await using DeviceSession iosScope = ios;

		// Act
		bool fortinetThatChangedNothing = alreadyStandard.Driver.CleanupRestoresDeviceSettings;
		bool cisco = ios.Driver.CleanupRestoresDeviceSettings;
		bool linux = AllDrivers.Registry.Resolve("linux").CleanupRestoresDeviceSettings;

		// Assert
		Assert.False(fortinetThatChangedNothing);
		Assert.False(cisco);
		Assert.False(linux);
	}

	#endregion
}
