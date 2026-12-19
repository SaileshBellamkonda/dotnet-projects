// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what <see cref="NetTillerClient"/> does when an operation is cancelled or fails in the middle of a command: the state of the shell is unknown, so
/// the session skips the graceful logout (a busy shell would not answer it, and the caller would wait for the read timeout) and closes the connection at once,
/// still bounded, still releasing the device slot; normal completion and failures that leave the shell at a prompt keep the graceful logout. All durations are
/// fake time.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientCancellationTests : IDisposable
{
	private const string HOST = "device.example.com";

	private const string BAD_LINE = "bad line";

	private const string ERROR_PATTERN = "% Invalid input.*$";

	private static readonly DeviceTarget _target = new(HOST, DeviceType: "cisco_ios");

	private static readonly DeviceTarget _linuxTarget = new(HOST, DeviceType: "linux");

	private static readonly TimeSpan _readTimeout = TimeSpan.FromSeconds(60);

	private static readonly TimeSpan _closeTimeout = TimeSpan.FromSeconds(10);

	// Opening the session and preparing it costs a few hundred milliseconds of fake time; a graceful logout of a busy shell costs at least the configuration-mode check timeout (ten seconds).
	private static readonly TimeSpan _graceful = TimeSpan.FromSeconds(5);

	private readonly ManualTimeProvider _time = new();

	private readonly TestMeterFactory _meters = new();

	private readonly List<IDisposable> _disposables = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (IDisposable disposable in _disposables)
		{
			disposable.Dispose();
		}

		_meters.Dispose();
	}

	private sealed record Harness(
		NetTillerClient Client,
		InProcessDeviceLeaseCoordinator Leases,
		CapturingLogger Logger,
		List<(CiscoIosScript Device, ScriptedDeviceTransport Transport)> Devices);

	/// <summary>Builds a client over scripted IOS devices; <paramref name="customize"/> may change each device and its transport before it serves its session.</summary>
	private Harness CreateHarness(Action<CiscoIosScript, ScriptedDeviceTransport>? customize = null)
	{
		List<(CiscoIosScript Device, ScriptedDeviceTransport Transport)> devices = [];
		FakeDeviceSessionFactory factory = new(_ =>
		{
			CiscoIosScript device = new("router", startPrivileged: true);
			ScriptedDeviceTransport transport = device.Attach(_time);
			customize?.Invoke(device, transport);
			devices.Add((device, transport));
			return transport;
		});
		return CreateHarness(factory, devices);
	}

	private Harness CreateHarness(IDeviceSessionFactory factory, List<(CiscoIosScript Device, ScriptedDeviceTransport Transport)>? devices = null)
	{
		NetTillerOptions options = new()
		{
			DeviceType = "cisco_ios",
			Username = "netops",
			Password = TestSessions.PASSWORD,
			Port = 22,

			// A leaked slot must fail the next operation at once instead of waiting on the fake clock.
			SessionAcquireTimeout = TimeSpan.Zero,
			SessionCloseTimeout = _closeTimeout,
			ReadTimeout = _readTimeout,
		};
		InProcessDeviceLeaseCoordinator leases = new(_time);
		NetTillerTelemetry telemetry = new(_meters, _time);
		CapturingLogger logger = new();
		NetTillerClient client = new(options, serviceKey: null, AllDrivers.Registry, factory, leases, new IdleSessionRegistry(), telemetry, _time, new SignatureDeviceTypeDetector(AllDrivers.Registry, _time), HostNormalizer.Instance, SingleAttemptConnectRetryPolicy.Instance, filters: null, logger, outputParser: null, credentialProvider: null, transport: TransportDescriptor.ForSshLike());
		_disposables.Add(client);
		return new Harness(client, leases, logger, devices ?? []);
	}

	/// <summary>
	/// Makes the device hang on <paramref name="command"/> like a shell that is busy: it echoes the command and from then on answers nothing at all, not even
	/// the Enter key of a logout. <paramref name="onHang"/> runs at that moment (the tests cancel from it, so the cancellation lands in the middle of the command).
	/// </summary>
	private static void Hang(ScriptedDeviceTransport transport, string command, Action? onHang = null)
	{
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		bool busy = false;
		transport.Responder = write =>
		{
			if (busy)
			{
				return [];
			}

			if (write.StartsWith(command, StringComparison.Ordinal))
			{
				busy = true;
				onHang?.Invoke();
				return [new ScriptChunk(write.TrimEnd('\r', '\n') + "\r\n")];
			}

			return inner(write);
		};
	}

	/// <summary>Makes the device answer everything normally until <paramref name="trigger"/> is written, answer that write normally too, and then answer nothing at all.</summary>
	private static void GoSilentAfter(ScriptedDeviceTransport transport, string trigger)
	{
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		bool silent = false;
		transport.Responder = write =>
		{
			if (silent)
			{
				return [];
			}

			silent = write.StartsWith(trigger, StringComparison.Ordinal);
			return inner(write);
		};
	}

	#region Cancellation in the middle of a command

	/// <summary>
	/// Verifies the whole guarantee for a busy shell: the caller cancels while a command runs, the call ends with the cancellation without the clock moving (a graceful
	/// logout would have waited for the whole read timeout for a prompt that never comes), the connection is closed without the logout, and the slot is free again.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenCancelledWhileTheShellIsBusy_ReturnsAtOnceWithoutALogoutAndReleasesTheSlot()
	{
		// Arrange
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Harness h = CreateHarness((_, transport) => Hang(transport, "show tech-support", cancellation.Cancel));
		TimeSpan before = _time.Elapsed;

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => h.Client.SendCommandAsync(_target, "show tech-support", new CommandOptions { ReadTimeout = TimeSpan.FromMinutes(5) }, cancellation.Token));
		TimeSpan spent = _time.Elapsed - before;
		int trackedAfterCancel = h.Leases.TrackedKeyCount;
		CommandResult next = await h.Client.SendCommandAsync(_target, "show clock", cancellationToken: Ct);

		// Assert
		(CiscoIosScript busyDevice, ScriptedDeviceTransport busyTransport) = h.Devices[0];
		Assert.True(spent < _graceful, $"The cancelled call moved the clock by {spent}: it waited for the device.");
		Assert.DoesNotContain("exit\n", busyTransport.Writes);
		Assert.False(busyDevice.LoggedOut);
		Assert.True(busyTransport.Disposed);
		Assert.Equal(0, trackedAfterCancel);
		Assert.Equal(2, h.Devices.Count);
		Assert.Contains("show clock", next.Command, StringComparison.Ordinal);
		Assert.Contains(h.Logger.Entries, static entry => entry.Level == LogLevel.Debug && entry.Message.Contains("cleanup was skipped", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the guarantee holds for every session operation, not only for a command: a batch of commands, cancelled in the middle of the second.
	/// </summary>
	[Fact]
	public async Task SendCommandsAsync_WhenCancelledInTheMiddleOfTheSecondCommand_ReturnsAtOnceWithoutALogout()
	{
		// Arrange
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Harness h = CreateHarness((_, transport) => Hang(transport, "show tech-support", cancellation.Cancel));
		TimeSpan before = _time.Elapsed;

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => h.Client.SendCommandsAsync(_target, ["show clock", "show tech-support", "show version"], cancellationToken: cancellation.Token));
		TimeSpan spent = _time.Elapsed - before;

		// Assert
		ScriptedDeviceTransport transport = h.Devices[0].Transport;
		Assert.True(spent < _graceful, $"The cancelled call moved the clock by {spent}.");
		Assert.DoesNotContain("exit\n", transport.Writes);
		Assert.DoesNotContain("show version\n", transport.Writes);
		Assert.True(transport.Disposed);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that a command that times out (the device stopped answering) is treated the same way: the call fails once, after the read timeout, and the
	/// session is not then made to wait for the device a second time by a logout.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheCommandTimesOut_DoesNotWaitAgainForALogout()
	{
		// Arrange
		Harness h = CreateHarness((_, transport) => Hang(transport, "show tech-support"));
		TimeSpan readTimeout = TimeSpan.FromSeconds(20);
		TimeSpan before = _time.Elapsed;

		// Act
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => h.Client.SendCommandAsync(_target, "show tech-support", new CommandOptions { ReadTimeout = readTimeout }, Ct));
		TimeSpan spent = _time.Elapsed - before;

		// Assert
		ScriptedDeviceTransport transport = h.Devices[0].Transport;
		Assert.InRange(spent, readTimeout, readTimeout + _graceful);
		Assert.DoesNotContain("exit\n", transport.Writes);
		Assert.True(transport.Disposed);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that a failure the caller's own code raises makes the state unknown too (the engine cannot tell what the last exchange left behind), and the original
	/// failure is what reaches the caller.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WhenTheOperationThrows_ClosesWithoutALogoutAndRethrows()
	{
		// Arrange
		Harness h = CreateHarness();

		// Act
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
			() => h.Client.ExecuteAsync<int>(_target, static (_, _) => throw new InvalidOperationException("the operation failed"), Ct));

		// Assert
		Assert.Equal("the operation failed", failure.Message);
		ScriptedDeviceTransport transport = h.Devices[0].Transport;
		Assert.DoesNotContain("exit\n", transport.Writes);
		Assert.True(transport.Disposed);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies the contract for an operation that <em>returns</em> instead of raising: it catches the command that timed out, tells the session with
	/// <see cref="DeviceSession.NoteOperationFailure"/>, and returns a result (an activity that reports an interrupted rollback in its result does this). The client then
	/// closes the connection at once: no logout, and no second wait for a busy shell.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WhenTheOperationReturnsAfterNotingAnInterruptedCommand_ClosesWithoutALogout()
	{
		// Arrange
		Harness h = CreateHarness((_, transport) => Hang(transport, "show tech-support"));
		TimeSpan readTimeout = TimeSpan.FromSeconds(20);
		TimeSpan before = _time.Elapsed;

		// Act
		string outcome = await h.Client.ExecuteAsync(
			_target,
			async (session, token) =>
			{
				try
				{
					await session.SendCommandAsync("show tech-support", new CommandOptions { ReadTimeout = readTimeout }, token);
					return "completed";
				}
				catch (DeviceReadTimeoutException ex)
				{
					session.NoteOperationFailure(ex);
					return "interrupted";
				}
			},
			Ct);
		TimeSpan spent = _time.Elapsed - before;

		// Assert
		ScriptedDeviceTransport transport = h.Devices[0].Transport;
		Assert.Equal("interrupted", outcome);
		Assert.InRange(spent, readTimeout, readTimeout + _graceful);
		Assert.DoesNotContain("exit\n", transport.Writes);
		Assert.True(transport.Disposed);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that the session knows by itself: the same operation without the call ends normally as far as the client can see, but the read that timed out already marked the session, so the
	/// client closes at once, without a logout and without a second wait for a shell that is still busy.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WhenTheOperationSwallowsAnInterruptedCommandWithoutNotingIt_WaitsAgainForTheBusyShell()
	{
		// Arrange
		Harness h = CreateHarness((_, transport) => Hang(transport, "show tech-support"));
		TimeSpan readTimeout = TimeSpan.FromSeconds(20);
		TimeSpan before = _time.Elapsed;

		// Act
		await h.Client.ExecuteAsync(
			_target,
			async (session, token) =>
			{
				try
				{
					await session.SendCommandAsync("show tech-support", new CommandOptions { ReadTimeout = readTimeout }, token);
					return "completed";
				}
				catch (DeviceReadTimeoutException)
				{
					return "interrupted";
				}
			},
			Ct);
		TimeSpan spent = _time.Elapsed - before;

		// Assert
		Assert.InRange(spent, readTimeout, readTimeout + _graceful);
		Assert.DoesNotContain("exit\n", h.Devices[0].Transport.Writes);
	}

	#endregion

	#region The graceful logout is kept

	/// <summary>
	/// Verifies that the normal path is unchanged: a command that succeeds is followed by the graceful logout.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheCommandSucceeds_LogsOutGracefully()
	{
		// Arrange
		Harness h = CreateHarness((device, _) => device.ShowOutputs["show clock"] = ["12:00:00 UTC"]);

		// Act
		CommandResult result = await h.Client.SendCommandAsync(_target, "show clock", cancellationToken: Ct);

		// Assert
		(CiscoIosScript device, ScriptedDeviceTransport transport) = h.Devices[0];
		Assert.Equal("12:00:00 UTC", result.Output);
		Assert.Equal("exit\n", transport.Writes[^1]);
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
		Assert.DoesNotContain(h.Logger.Entries, static entry => entry.Message.Contains("cleanup was skipped", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a configuration line the device rejects, after the session left configuration mode again, keeps the graceful logout: the shell is at a prompt.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheDeviceRejectsALine_LogsOutGracefullyAfterLeavingConfigurationMode()
	{
		// Arrange
		Harness h = CreateHarness((device, _) => device.RejectedConfig.Add(BAD_LINE));

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => h.Client.SendConfigAsync(_target, [BAD_LINE], new ConfigOptions { ErrorPattern = ERROR_PATTERN }, Ct));

		// Assert
		(CiscoIosScript device, ScriptedDeviceTransport transport) = h.Devices[0];
		Assert.Equal(BAD_LINE, failure.Command);
		Assert.False(device.InConfig);
		Assert.Equal("exit\n", transport.Writes[^1]);
		Assert.True(device.LoggedOut);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies the other side of the same rule: when leaving configuration mode after the rejected line fails, the configuration error still reaches the caller, but
	/// the shell state is unknown, so there is no logout.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheDeviceRejectsALineAndStopsAnswering_ThrowsTheConfigurationErrorWithoutALogout()
	{
		// Arrange
		Harness h = CreateHarness((device, transport) =>
		{
			device.RejectedConfig.Add(BAD_LINE);
			GoSilentAfter(transport, BAD_LINE);
		});

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => h.Client.SendConfigAsync(_target, [BAD_LINE], new ConfigOptions { ErrorPattern = ERROR_PATTERN }, Ct));

		// Assert
		(CiscoIosScript device, ScriptedDeviceTransport transport) = h.Devices[0];
		Assert.Equal(BAD_LINE, failure.Command);
		Assert.DoesNotContain("exit\n", transport.Writes);
		Assert.False(device.LoggedOut);
		Assert.True(transport.Disposed);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that an operation refused before anything was written (a commit on a platform without one) keeps the graceful logout.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheOperationIsUnsupportedBeforeAnythingIsWritten_LogsOutGracefully()
	{
		// Arrange
		Harness h = CreateHarness();

		// Act
		await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => h.Client.ExecuteAsync(_target, (session, token) => session.SendConfigAsync(["interface Gi0/1"], new ConfigOptions { CommitAfter = true }, token), Ct));

		// Assert
		(CiscoIosScript device, ScriptedDeviceTransport transport) = h.Devices[0];
		Assert.Equal("exit\n", transport.Writes[^1]);
		Assert.True(device.LoggedOut);
	}

	/// <summary>
	/// Verifies that a driver call made directly on the session inside <c>ExecuteAsync</c> that ends normally keeps the graceful logout as well.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WhenTheOperationUsesTheSessionDirectlyAndSucceeds_LogsOutGracefully()
	{
		// Arrange
		Harness h = CreateHarness();

		// Act
		bool inConfig = await h.Client.ExecuteAsync(
			_target,
			async (session, token) =>
			{
				_ = await session.EnterConfigModeAsync(cancellationToken: token);
				bool during = await session.IsInConfigModeAsync(token);
				_ = await session.ExitConfigModeAsync(token);
				return during;
			},
			Ct);

		// Assert
		(CiscoIosScript device, ScriptedDeviceTransport transport) = h.Devices[0];
		Assert.True(inConfig);
		Assert.Equal("exit\n", transport.Writes[^1]);
		Assert.True(device.LoggedOut);
	}

	#endregion

	#region The close stays bounded

	/// <summary>
	/// Verifies that skipping the logout does not make the close unbounded: a cancelled call whose transport close then never returns (the SSH.NET lock inversion) ends
	/// after <see cref="NetTillerOptions.SessionCloseTimeout"/>, force-closes the connection once, releases the slot, and still throws the cancellation.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WhenCancelledMidCommandAndTheCloseNeverReturns_ReturnsAfterTheCloseTimeoutAndForceClosesOnce()
	{
		// Arrange
		ControlledCloseSessionFactory factory = new(_time, static _ => CloseBehavior.Hang);
		Harness h = CreateHarness(factory);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		TimeSpan before = TimeSpan.Zero;

		// Act
		Task<int> call = h.Client.ExecuteAsync<int>(
			_linuxTarget,
			async (session, token) =>
			{
				// The shell goes busy the moment the command is written, and the caller cancels then.
				Hang(factory.Transports[0].Inner, "sleep 600", cancellation.Cancel);
				before = _time.Elapsed;
				_ = await session.SendCommandAsync("sleep 600", new CommandOptions { ReadTimeout = TimeSpan.FromMinutes(5) }, token);
				return 1;
			},
			cancellation.Token);
		Assert.True(SpinWait.SpinUntil(() => factory.Transports.Count > 0 && factory.Transports[0].DisposeCalls > 0, TimeSpan.FromSeconds(30)), "The session was not closed.");
		TimeSpan whenTheCloseStarted = _time.Elapsed;
		Assert.False(call.IsCompleted);
		await _time.AdvanceUntilCompletedAsync(call, _closeTimeout);

		// Assert
		ControlledCloseTransport transport = factory.Transports[0];
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
		Assert.True(whenTheCloseStarted - before < _graceful, "The close waited for the device before it started.");
		Assert.Equal(1, transport.DisposeCalls);
		Assert.Equal(1, transport.AbortCalls);
		Assert.DoesNotContain("exit\n", transport.Inner.Writes);
		Assert.Equal(0, h.Leases.TrackedKeyCount);

		transport.CompleteClose();
	}

	#endregion
}
