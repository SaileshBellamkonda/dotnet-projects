// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T1: text that a device sends and that an exception or a log entry of NetTiller must never carry, over real SSH. A peer chooses some of the text the SSH stack
/// sees (the description of an SSH disconnect message, the error line of an SCP server); NetTiller must not let that text reach the message or <c>ToString()</c> (inner exceptions
/// included) of what it throws, nor a log entry. The in-process server plays the device and sends a marker in those places. Every test carries two proofs: a plain client of the SSH library shows
/// that the marker really reaches the SSH stack (otherwise "the marker is absent" would prove nothing), and the server records that the fault it injected happened during the call.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ScriptedDeviceTextLeakTests
{
	private const string MARKER = "LEAK-MARKER-7f3a";

	private const string SHOW_COMMAND = "uname -sr";

	private const int TIMEOUT_MILLISECONDS = 120_000;

	// The device behind the bastion: nothing listens there, and the test fails before the bastion could open a tunnel to it.
	private const int INSIDE_PORT = 2222;

	private static readonly string InsideEndpoint = string.Create(CultureInfo.InvariantCulture, $"{ScriptedSshServer.Host}:{INSIDE_PORT}");

	private static ScriptedFault Fault(ScriptedFaultStage stage, Func<int, bool>? connections = null, string? linePrefix = null) =>
		new() { Text = MARKER, Stage = stage, Connections = connections, LinePrefix = linePrefix };

	#region Connect

	/// <summary>
	/// Verifies that a server which disconnects with a marker in the description right after the key exchange (before the client can log in) fails the connect with a
	/// <see cref="DeviceConnectionException"/> that carries the marker nowhere (message, <c>ToString()</c>, inner exceptions, log entries).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task SendCommandAsync_WhenTheServerDisconnectsAfterTheKeyExchange_TheFailureAndTheLogsCarryNoDeviceText() => AssertConnectFailureIsCleanAsync(ScriptedFaultStage.KeyExchange, TestContext.Current.CancellationToken);

	/// <summary>
	/// Verifies the same for a server that lets the client log in and disconnects right after (before a channel is opened).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task SendCommandAsync_WhenTheServerDisconnectsRightAfterTheLogin_TheFailureAndTheLogsCarryNoDeviceText() => AssertConnectFailureIsCleanAsync(ScriptedFaultStage.Login, TestContext.Current.CancellationToken);

	// Shows that there was a marker to leak. Windows may drop the server's disconnect message, which holds it, when the
	// server closes the connection during the key exchange.
	private static void AssertControlCarriesMarker(Exception raw, ScriptedFaultStage stage)
	{
		if (!OperatingSystem.IsWindows() || stage != ScriptedFaultStage.KeyExchange)
		{
			Assert.Contains(MARKER, raw.Message, StringComparison.Ordinal);
		}
	}

	private static async Task AssertConnectFailureIsCleanAsync(ScriptedFaultStage stage, CancellationToken testToken)
	{
		// Arrange
		await using LeakRig control = await LeakRig.StartAsync(Fault(stage), cancellationToken: testToken);
		Exception raw = await DeviceTextProbe.RawConnectFailureAsync(control.Server, testToken);
		await using LeakRig rig = await LeakRig.StartAsync(Fault(stage), cancellationToken: testToken);
		using CancellationTokenSource bound = TestTime.Bound(testToken);

		// Act
		Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => rig.Client.SendCommandAsync(rig.Target, SHOW_COMMAND, cancellationToken: bound.Token));

		// Assert
		AssertControlCarriesMarker(raw, stage);
		Assert.Single(rig.Server.Faults);
		Assert.IsType<DeviceConnectionException>(failure);
		Assert.NotEmpty(rig.Logs.Entries);
		DeviceTextProbe.AssertAbsent(MARKER, failure, rig.Logs);
	}

	#endregion

	#region Jump host

	/// <summary>
	/// Verifies that a bastion which disconnects with a marker in the description right after the key exchange fails the connect through the jump host with an exception and log
	/// entries that carry no marker. The bastion is the scripted server; the device behind it (an address nothing listens on) is never reached.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task SendCommandAsync_WhenTheBastionDisconnectsAfterTheKeyExchange_TheFailureAndTheLogsCarryNoDeviceText() => AssertBastionFailureIsCleanAsync(ScriptedFaultStage.KeyExchange, TestContext.Current.CancellationToken);

	/// <summary>
	/// Verifies the same for a bastion that lets the client log in and disconnects right after, before the tunnel to the device is opened.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public Task SendCommandAsync_WhenTheBastionDisconnectsRightAfterTheLogin_TheFailureAndTheLogsCarryNoDeviceText() => AssertBastionFailureIsCleanAsync(ScriptedFaultStage.Login, TestContext.Current.CancellationToken);

	private static async Task AssertBastionFailureIsCleanAsync(ScriptedFaultStage stage, CancellationToken testToken)
	{
		// Arrange
		await using LeakRig control = await LeakRig.StartAsync(Fault(stage), cancellationToken: testToken);
		Exception raw = await DeviceTextProbe.RawConnectFailureAsync(control.Server, testToken);
		await using LeakRig rig = await LeakRig.StartAsync(
			Fault(stage),
			configureSsh: (ssh, bastion) =>
			{
				ssh.JumpHost = new SshJumpHostOptions { Host = ScriptedSshServer.Host, Port = bastion.Port, Username = ScriptedCredentials.USER, Password = ScriptedCredentials.PASSWORD };
				ssh.HostKeyFingerprints[InsideEndpoint] = ScriptedSshServer.HostKeyFingerprintSha256;
			}, cancellationToken: testToken);
		DeviceTarget inside = new(ScriptedSshServer.Host, INSIDE_PORT, "linux");
		using CancellationTokenSource bound = TestTime.Bound(testToken);

		// Act
		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => rig.Client.SendCommandAsync(inside, SHOW_COMMAND, cancellationToken: bound.Token));

		// Assert
		AssertControlCarriesMarker(raw, stage);
		Assert.Single(rig.Server.Faults);
		Assert.IsAssignableFrom<DeviceConnectionException>(failure);
		Assert.NotEmpty(rig.Logs.Entries);
		DeviceTextProbe.AssertAbsent(MARKER, failure, rig.Logs);
	}

	#endregion

	#region Open shell

	/// <summary>
	/// Verifies that a server which disconnects with a marker in the description when a command arrives on an open shell (the client is reading the answer) fails the call with an
	/// exception and log entries that carry no marker. This is a regression guard, not a leak detector: the control (see
	/// <see cref="DeviceTextProbe.RawShellDropAsync"/>) proves that the server drops the connection, not that the description reaches an exception; the connect and SCP tests prove that.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WhenTheServerDisconnectsAsTheCommandArrives_TheFailureAndTheLogsCarryNoDeviceText()
	{
		// Arrange
		ScriptedFault fault = Fault(ScriptedFaultStage.ShellLine, linePrefix: SHOW_COMMAND);
		await using LeakRig control = await LeakRig.StartAsync(fault, cancellationToken: TestContext.Current.CancellationToken);
		await DeviceTextProbe.RawShellDropAsync(control.Server, SHOW_COMMAND);
		await using LeakRig rig = await LeakRig.StartAsync(fault, cancellationToken: TestContext.Current.CancellationToken);
		using CancellationTokenSource bound = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => rig.Client.SendCommandAsync(rig.Target, SHOW_COMMAND, cancellationToken: bound.Token));

		// Assert
		Assert.Single(control.Server.Faults);
		Assert.Single(rig.Server.Faults);
		Assert.NotEmpty(rig.Logs.Entries);
		DeviceTextProbe.AssertAbsent(MARKER, failure, rig.Logs);
	}

	/// <summary>
	/// Verifies the write path: the device drops the open session (a disconnect message with the marker) while the caller holds it, and the caller then writes to it and
	/// reads from it. The write and the read fail, the exceptions carry no marker, and neither do the log entries. Like the test above this is a regression guard.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task ExecuteAsync_WhenTheServerDisconnectsTheOpenSession_TheWriteAndReadFailuresAndTheLogsCarryNoDeviceText()
	{
		// Arrange
		await using LeakRig rig = await LeakRig.StartAsync(fault: null, cancellationToken: TestContext.Current.CancellationToken);
		using CancellationTokenSource bound = TestTime.Bound(TestContext.Current.CancellationToken);
		List<Exception> failures = [];
		int disconnected = 0;

		// Act
		NetTillerException? outcome = null;
		try
		{
			_ = await rig.Client.ExecuteAsync(
				rig.Target,
				async (session, token) =>
				{
					disconnected = await rig.Server.DisconnectAllAsync(MARKER, TestContext.Current.CancellationToken);
					failures.Add(await AwaitFailureAsync(() => session.WriteAsync("uname -sr\n", token), token));
					failures.Add(await AwaitFailureAsync(async () => _ = await session.ReadAsync(token), token));
					return 0;
				},
				bound.Token);
		}
		catch (NetTillerException ex)
		{
			outcome = ex;
		}

		// Assert
		Assert.Equal(1, disconnected);
		Assert.Single(rig.Server.Faults);
		Assert.Equal(2, failures.Count);
		Assert.NotEmpty(rig.Logs.Entries);
		Assert.IsAssignableFrom<DeviceConnectionException>(failures[0]);
		Assert.IsAssignableFrom<NetTillerException>(failures[1]);
		foreach (Exception failure in failures)
		{
			DeviceTextProbe.AssertAbsent(MARKER, failure, rig.Logs);
		}

		if (outcome is not null)
		{
			DeviceTextProbe.AssertAbsent(MARKER, outcome, rig.Logs);
		}
	}

	private static async Task<Exception> AwaitFailureAsync(Func<Task> operation, CancellationToken cancellationToken)
	{
		// The client learns of the disconnect a moment after the server sent it: the operation is repeated until it fails, and a call that keeps succeeding ends the test at the bound.
		while (true)
		{
			try
			{
				await operation();
			}
			catch (Exception ex) when (ex is not OperationCanceledException)
			{
				return ex;
			}

			await Task.Delay(TimeSpan.FromMilliseconds(25), cancellationToken);
		}
	}

	#endregion

	#region The probe itself

	/// <summary>
	/// Verifies that the probe would notice a leak: had NetTiller attached an exception that holds what the library was told (which carries the marker) as the inner exception of its own, the
	/// assertion of the tests above would fail. Without this the "marker absent" results could be a probe that finds nothing.
	/// </summary>
	[Fact]
	public async Task AssertAbsent_WhenTheExceptionOfTheLibraryIsTheInnerException_FindsTheMarker()
	{
		// Arrange
		await using LeakRig control = await LeakRig.StartAsync(Fault(ScriptedFaultStage.KeyExchange), cancellationToken: TestContext.Current.CancellationToken);
		// Windows may drop the server's disconnect message here, so there an exception that holds the marker stands in.
		Exception raw = OperatingSystem.IsWindows()
			? new InvalidOperationException(MARKER)
			: await DeviceTextProbe.RawConnectFailureAsync(control.Server, TestContext.Current.CancellationToken);
		DeviceConnectionException unsanitized = new("Unable to connect to the device.", raw);
		using CapturingLoggerProvider logs = new();
		logs.CreateLogger("Leak").Log(LogLevel.Warning, new EventId(1, "Leak"), "Connecting failed.", unsanitized, static (message, _) => message);

		// Act
		Exception exceptionCheck = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => DeviceTextProbe.AssertExceptionIsClean(MARKER, unsanitized));
		Exception logCheck = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => DeviceTextProbe.AssertLogsAreClean(MARKER, logs));

		// Assert
		Assert.Contains(MARKER, raw.Message, StringComparison.Ordinal);
		Assert.Contains(MARKER, exceptionCheck.Message, StringComparison.Ordinal);
		Assert.Contains(MARKER, logCheck.Message, StringComparison.Ordinal);
	}

	#endregion
}
