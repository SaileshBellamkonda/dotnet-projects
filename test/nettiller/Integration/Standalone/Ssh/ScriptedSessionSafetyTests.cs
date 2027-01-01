// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T1: what the client does to its per-device session slot and to the connection when things go wrong, over real SSH: a server that closes the channel
/// at once (the dispose hang), cancellation and timeouts in the middle of a command, a busy device, refused credentials and host keys, and a Telnet device type.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptedSessionSafetyTests
{
	private const string DEVICE_TYPE = "cisco_ios";

	private const string SHOW_EXPECTED = "15.2(4)M";

	private const string STALL_PREFIX = "stall";

	private const int TIMEOUT_MILLISECONDS = 240_000;

	private const int ABANDON_ITERATIONS = 30;

	private static readonly TimeSpan _iterationLimit = TimeSpan.FromSeconds(20);

	private static readonly ScriptedServerOptions _stallingServer = new() { Stall = static line => line.StartsWith(STALL_PREFIX, StringComparison.Ordinal) };

	#region Dispose deadlock: the server closes the channel as the client disposes

	/// <summary>
	/// Verifies that a close racing the close of the server never hangs and never leaks a slot. The server closes the channel at the very instant it echoes <c>exit</c> (zero delay), so the client's
	/// stream dispose and the channel close race, thirty times in a row. Whatever the race does (a clean close or an abandoned one after
	/// <c>SessionCloseTimeout</c>), the per-device slot must be released every time: the next operation on the same device runs, and no server connection stays open.
	/// The number of abandoned closes is written to the test output; it may be zero.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WhenTheServerClosesAtZeroDelay_AlwaysReleasesTheDeviceSlot()
	{
		// Arrange
		await using ScriptedRig rig = await ScriptedRig.StartAsync(
			DEVICE_TYPE,
			new ScriptedServerOptions { CloseDelay = TimeSpan.Zero },
			configure: options =>
			{
				options.SessionCloseTimeout = TimeSpan.FromSeconds(1);
				options.SessionAcquireTimeout = TimeSpan.FromSeconds(5);
			}, cancellationToken: TestContext.Current.CancellationToken);
		CancellationToken testToken = TestContext.Current.CancellationToken;
		Stopwatch stopwatch = Stopwatch.StartNew();

		// Act
		for (int iteration = 1; iteration <= ABANDON_ITERATIONS; iteration++)
		{
			CommandResult result = await rig.Client
				.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: testToken)
				.WaitAsync(_iterationLimit, testToken);
			Assert.Contains(SHOW_EXPECTED, result.Output, StringComparison.Ordinal);
		}

		bool idle = await rig.Server.WaitUntilIdleAsync(TimeSpan.FromSeconds(15), testToken);

		// Assert
		TestContext.Current.TestOutputHelper?.WriteLine($"{ABANDON_ITERATIONS} operations at zero close delay in {stopwatch.Elapsed.TotalSeconds:F1} s; abandoned closes: {rig.Host.AbandonedCloses}; server connections still open: {rig.Server.ActiveSessions}.");
		Assert.Equal(ABANDON_ITERATIONS, rig.Server.AcceptedSessions);
		Assert.True(idle, $"{rig.Server.ActiveSessions} server connections were still open 15 s after the last operation.");
	}

	/// <summary>
	/// Verifies the same guarantee under concurrency: four devices, each with its own client, run ten operations at once against servers that close at zero
	/// delay, so several closes race at the same time. Every operation completes and every slot is released.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_OnSeveralDevicesAtOnceWhenServersCloseAtZeroDelay_CompletesEveryOperation()
	{
		// Arrange
		const int DEVICES = 4;
		const int OPERATIONS = 10;
		List<ScriptedRig> rigs = [];
		try
		{
			for (int index = 0; index < DEVICES; index++)
			{
				rigs.Add(await ScriptedRig.StartAsync(
					DEVICE_TYPE,
					new ScriptedServerOptions { CloseDelay = TimeSpan.Zero },
					configure: options =>
					{
						options.SessionCloseTimeout = TimeSpan.FromSeconds(1);
						options.SessionAcquireTimeout = TimeSpan.FromSeconds(5);
					}, cancellationToken: TestContext.Current.CancellationToken));
			}

			CancellationToken testToken = TestContext.Current.CancellationToken;

			// Act
			async Task RunAsync(ScriptedRig rig)
			{
				for (int operation = 0; operation < OPERATIONS; operation++)
				{
					CommandResult result = await rig.Client
						.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: testToken)
						.WaitAsync(_iterationLimit, testToken);
					Assert.Contains(SHOW_EXPECTED, result.Output, StringComparison.Ordinal);
				}
			}

			await Task.WhenAll(rigs.Select(RunAsync)).WaitAsync(TimeSpan.FromSeconds(150), testToken);

			// Assert
			TestContext.Current.TestOutputHelper?.WriteLine($"{DEVICES * OPERATIONS} concurrent operations; abandoned closes: {rigs.Sum(static rig => rig.Host.AbandonedCloses)}.");
			Assert.All(rigs, rig => Assert.Equal(OPERATIONS, rig.Server.AcceptedSessions));
		}
		finally
		{
			foreach (ScriptedRig rig in rigs)
			{
				await rig.DisposeAsync();
			}
		}
	}

	#endregion

	#region Cancellation, timeout and a busy device

	/// <summary>
	/// Verifies that cancelling the caller's token in the middle of a command that never finishes ends the call promptly with a cancellation, and that the per-device
	/// slot is released: the next operation on the same device runs.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WhenCancelledInTheMiddleOfACommand_ReleasesTheDeviceSlot()
	{
		// Arrange
		await using ScriptedRig rig = await ScriptedRig.StartAsync(DEVICE_TYPE, _stallingServer, configure: options => options.SessionAcquireTimeout = TimeSpan.FromSeconds(5), cancellationToken: TestContext.Current.CancellationToken);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		cancellation.CancelAfter(TimeSpan.FromSeconds(1));
		Stopwatch stopwatch = Stopwatch.StartNew();

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Client.SendCommandAsync(
			rig.Target,
			STALL_PREFIX + " forever",
			new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(60) },
			cancellation.Token));
		TimeSpan cancelled = stopwatch.Elapsed;
		CommandResult next = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: TestContext.Current.CancellationToken).WaitAsync(_iterationLimit, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(cancelled < TimeSpan.FromSeconds(15), $"The cancelled call took {cancelled}.");
		Assert.Contains(SHOW_EXPECTED, next.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the cancellation latency on a shell that is truly busy: the device swallows every line once the long command started (a hung command does not answer
	/// the Enter key of a graceful logout either), the caller cancels, and the call must return at once. The shell state is unknown after a cancellation, so the session
	/// must not spend the read timeout (40 s here) on a graceful logout that cannot succeed, and the device slot must be free afterwards. The latency is written to the
	/// test output; before the fix it was about the read timeout, after it is about the time to close the connection.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WhenCancelledWhileTheShellIsBusy_ReturnsWithoutWaitingForAGracefulLogout()
	{
		// Arrange
		int busy = 0;
		ScriptedServerOptions hungShell = new()
		{
			Stall = line =>
			{
				if (line.StartsWith(STALL_PREFIX, StringComparison.Ordinal))
				{
					Volatile.Write(ref busy, 1);
				}

				return Volatile.Read(ref busy) == 1;
			},
		};
		await using ScriptedRig rig = await ScriptedRig.StartAsync(
			DEVICE_TYPE,
			hungShell,
			configure: options =>
			{
				options.ReadTimeout = TimeSpan.FromSeconds(40);
				options.SessionAcquireTimeout = TimeSpan.FromSeconds(5);
			}, cancellationToken: TestContext.Current.CancellationToken);
		CancellationToken testToken = TestContext.Current.CancellationToken;
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(testToken);
		cancellation.CancelAfter(TimeSpan.FromSeconds(1));
		Stopwatch stopwatch = Stopwatch.StartNew();

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Client.SendCommandAsync(
			rig.Target,
			STALL_PREFIX + " forever",
			new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(120) },
			cancellation.Token));
		TimeSpan cancelled = stopwatch.Elapsed;

		// The next connection is a new shell of the same device: it answers again.
		Volatile.Write(ref busy, 0);
		CommandResult next = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: testToken).WaitAsync(_iterationLimit, testToken);
		bool idle = await rig.Server.WaitUntilIdleAsync(TestTime.Soon, testToken);

		// Assert
		TestContext.Current.TestOutputHelper?.WriteLine($"The cancelled call on a busy shell returned after {cancelled.TotalSeconds:F1} s (cancelled after 1 s; ReadTimeout 40 s).");
		Assert.True(cancelled < TimeSpan.FromSeconds(15), $"The cancelled call took {cancelled}: it waited for a graceful logout of a busy shell.");
		Assert.Contains(SHOW_EXPECTED, next.Output, StringComparison.Ordinal);
		Assert.Equal(2, rig.Server.AcceptedSessions);
		Assert.True(idle, $"{rig.Server.ActiveSessions} server connections were still open after the last operation.");
	}

	/// <summary>
	/// Verifies that a command that is echoed but never finishes ends with a <see cref="DeviceReadTimeoutException"/> after the read timeout, and that the slot is released.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WhenTheCommandNeverFinishes_ThrowsDeviceReadTimeoutExceptionAndReleasesTheSlot()
	{
		// Arrange
		await using ScriptedRig rig = await ScriptedRig.StartAsync(DEVICE_TYPE, _stallingServer, configure: options => options.SessionAcquireTimeout = TimeSpan.FromSeconds(5), cancellationToken: TestContext.Current.CancellationToken);
		CancellationToken testToken = TestContext.Current.CancellationToken;

		Stopwatch stopwatch = Stopwatch.StartNew();

		// Act
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => rig.Client.SendCommandAsync(
			rig.Target,
			STALL_PREFIX + " forever",
			new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(1) },
			testToken));
		TimeSpan timedOut = stopwatch.Elapsed;
		CommandResult next = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: testToken).WaitAsync(_iterationLimit, testToken);

		// Assert
		TestContext.Current.TestOutputHelper?.WriteLine($"The stalled command failed after {timedOut.TotalSeconds:F1} s (CommandOptions.ReadTimeout was 1 s).");
		Assert.Contains(SHOW_EXPECTED, next.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a device that does not even echo the command ends the call with a <see cref="DeviceReadTimeoutException"/> about the command echo, in time
	/// bounded by the read timeout of the call (1 s here, not the fixed ten seconds of the echo wait), and that the slot is released. The timing itself is proven on the
	/// fake clock (<c>DeviceSessionEchoWaitTests</c>); the wall-clock time is only written to the test output, because a bound tight enough to tell one second from ten
	/// would fail on a loaded machine.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WhenTheDeviceDoesNotEvenEchoTheCommand_FailsWithinTheReadTimeoutAndReleasesTheSlot()
	{
		// Arrange
		await using ScriptedRig rig = await ScriptedRig.StartAsync(
			DEVICE_TYPE,
			new ScriptedServerOptions { Stall = _stallingServer.Stall, EchoStalledLines = false },
			configure: options => options.SessionAcquireTimeout = TimeSpan.FromSeconds(5), cancellationToken: TestContext.Current.CancellationToken);
		CancellationToken testToken = TestContext.Current.CancellationToken;
		Stopwatch stopwatch = Stopwatch.StartNew();

		// Act
		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => rig.Client.SendCommandAsync(
			rig.Target,
			STALL_PREFIX + " silently",
			new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(1) },
			testToken));
		TimeSpan failed = stopwatch.Elapsed;
		CommandResult next = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: testToken).WaitAsync(_iterationLimit, testToken);

		// Assert
		TestContext.Current.TestOutputHelper?.WriteLine($"{failure.GetType().Name} after {failed.TotalSeconds:F1} s (CommandOptions.ReadTimeout was 1 s).");
		Assert.Contains("echo", failure.Message, StringComparison.Ordinal);
		Assert.True(failed < TimeSpan.FromSeconds(30), $"The call took {failed}.");
		Assert.Contains(SHOW_EXPECTED, next.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the per-device limit of one session: while one operation holds the session, a second one waits for its slot and fails with a
	/// <see cref="DeviceBusyException"/> after <c>SessionAcquireTimeout</c>, without opening a second connection; once the first operation ends, the device is usable again.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WhileAnotherOperationHoldsTheSession_ThrowsDeviceBusyExceptionAfterTheAcquireTimeout()
	{
		// Arrange
		await using ScriptedRig rig = await ScriptedRig.StartAsync(DEVICE_TYPE, configure: options => options.SessionAcquireTimeout = TimeSpan.FromSeconds(1), cancellationToken: TestContext.Current.CancellationToken);
		CancellationToken testToken = TestContext.Current.CancellationToken;
		TaskCompletionSource holding = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<int> holder = rig.Client.ExecuteAsync(
			rig.Target,
			async (session, token) =>
			{
				_ = holding.TrySetResult();
				await release.Task.WaitAsync(token);
				return 42;
			},
			testToken);
		await holding.Task.WaitAsync(_iterationLimit, testToken);

		// Act
		await Assert.ThrowsAsync<DeviceBusyException>(() => rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: testToken));
		int connectionsWhileBusy = rig.Server.AcceptedSessions;
		_ = release.TrySetResult();
		int held = await holder.WaitAsync(_iterationLimit, testToken);
		CommandResult next = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: testToken).WaitAsync(_iterationLimit, testToken);

		// Assert
		Assert.Equal(1, connectionsWhileBusy);
		Assert.Equal(42, held);
		Assert.Contains(SHOW_EXPECTED, next.Output, StringComparison.Ordinal);
	}

	#endregion

	#region Refused connections

	/// <summary>
	/// Verifies that refused credentials surface as a <see cref="DeviceAuthenticationException"/> whose message carries neither password.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WithAWrongPassword_ThrowsDeviceAuthenticationException()
	{
		// Arrange
		const string WRONG = "definitely-not-the-password";
		await using ScriptedRig rig = await ScriptedRig.StartAsync(DEVICE_TYPE, configure: options => options.Password = WRONG, cancellationToken: TestContext.Current.CancellationToken);

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			() => rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: TestContext.Current.CancellationToken));

		// Assert
		Assert.DoesNotContain(WRONG, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(ScriptedCredentials.PASSWORD, failure.Message, StringComparison.Ordinal);
		Assert.Empty(rig.Server.Logins);
	}

	/// <summary>
	/// Verifies Strict host-key verification against a real server: a pin that is not the server's key is refused with a <see cref="DeviceHostKeyException"/> that
	/// reports the key the server presented, the probe reports the same as a failed connection, and a host without any pin is refused too.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task StrictHostKeyVerification_WithAWrongOrMissingPin_RefusesTheServer()
	{
		// Arrange
		string wrongPin = new('A', 43);
		await using ScriptedRig mismatched = await ScriptedRig.StartAsync(DEVICE_TYPE, cancellationToken: TestContext.Current.CancellationToken);
		using ScriptedClient wrongPinned = ScriptedClient.Create(mismatched.Server, DEVICE_TYPE, configureSsh: ssh =>
		{
			ssh.HostKeyFingerprints.Clear();
			ssh.HostKeyFingerprints[mismatched.Server.Endpoint] = wrongPin;
		});
		using ScriptedClient unpinned = ScriptedClient.Create(mismatched.Server, DEVICE_TYPE, configureSsh: ssh => ssh.HostKeyFingerprints.Clear());
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		DeviceHostKeyException wrongFailure = await Assert.ThrowsAsync<DeviceHostKeyException>(
			() => wrongPinned.Client.SendCommandAsync(wrongPinned.Target, "show version", cancellationToken: testToken));
		DeviceProbeResult wrongProbe = await wrongPinned.Client.TestConnectionAsync(wrongPinned.Target, testToken);
		await Assert.ThrowsAsync<DeviceHostKeyException>(() => unpinned.Client.SendCommandAsync(unpinned.Target, "show version", cancellationToken: testToken));

		// Assert
		Assert.Equal(ScriptedSshServer.HostKeyFingerprintSha256, wrongFailure.PresentedFingerprintSha256);
		Assert.Equal("ecdsa-sha2-nistp256", wrongFailure.HostKeyName);
		Assert.False(wrongProbe.Connected);
		Assert.Equal(nameof(DeviceHostKeyException), wrongProbe.ErrorKind);
		Assert.Equal(ScriptedSshServer.HostKeyFingerprintSha256, wrongProbe.HostKeyFingerprintSha256);
		Assert.Empty(mismatched.Server.Logins);
	}

	/// <summary>
	/// Verifies that a device type whose platform accepts a login dialog only is refused with a <see cref="DeviceUnsupportedException"/> (the probe throws it like any configuration error) in a credential domain that selected SSH, before any
	/// connection is made: the server listens, and it never sees a connection.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WithADeviceTypeThatAcceptsALoginDialogOnly_IsRefusedBeforeConnecting()
	{
		// Arrange
		DeviceScenario scenario = DeviceScenarios.For(DEVICE_TYPE);
		await using ScriptedSshServer server = await scenario.StartServerAsync(null, null, cancellationToken: TestContext.Current.CancellationToken);
		using ScriptedClient host = ScriptedClient.Create(
			server,
			"lab_os",
			configureServices: static services => services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddTelnetGenericDriver("lab_os")));
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		DeviceUnsupportedException sendFailure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => host.Client.SendCommandAsync(host.Target, "show version", cancellationToken: testToken));
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => host.Client.TestConnectionAsync(host.Target, testToken));
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => host.Client.ExecuteAsync(host.Target, static (_, _) => Task.FromResult(1), testToken));

		// Assert
		Assert.Contains("does not support the session protocol of this credential domain", sendFailure.Message, StringComparison.Ordinal);
		Assert.Equal(0, server.AcceptedSessions);
	}

	#endregion
}
