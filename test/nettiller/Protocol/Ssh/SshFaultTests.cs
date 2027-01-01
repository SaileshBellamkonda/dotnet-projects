// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Tests of the faults of the scripted SSH server, one for each fault, through the client a consumer builds: a real SSH connection over loopback, the Junos script of the test kit as the device, a server that drops the connection at a chosen stage, falls
/// silent, or accepts fewer channels than the client allows. Each test asserts the reaction that <c>docs/guide/nettiller/index.md</c> documents for the situation the fault stands for, and the statement it asserts is quoted in the summary of the test. The text a disconnect
/// carries is a marker that, when the connection fails before a channel opens, no exception, no <c>ToString()</c> and no log entry of the client may repeat. The server runs in real time, so every wait is bounded and no test asserts that anything was quick: the only time assertions are the two bounds on
/// the stalled shell (the read timeout is the lower bound, and a generous upper bound keeps a read timeout that is ignored from passing) and the window in which the keep-alive probes of the client are counted.
/// </summary>
/// <remarks>
/// The server drops a connection with an SSH disconnect message, which it can send at any stage, and answers a request it does not agree to with a failure; its limit of channels refuses the request and not the open, so the refusal arrives as a channel
/// that ends, not as the open failure of a device that is out of sessions (that path is covered against a real OpenSSH server in the Docker tier). The server sends no keep-alive probes of its own, so keep-alive starvation in the sense of server-side probes is not expressed here (the probes of a server are covered with the server of the carrier tests). The keep-alive of the client is counted by a <see cref="CountingRelay"/> in front of the server.
/// </remarks>
[Collection(SshExclusiveCollection.NAME)]
public sealed partial class SshFaultTests
{
	// The longest a test may take before it is failed instead of hung: a regression of a close or of a wait does not end by itself.
	private const int HANG_GUARD = 120_000;

	private const string DEVICE_TYPE = "juniper_junos";

	private const string SHOW = "show version";

	private const string SHOW_EXPECTED = "Junos: 21.4R3";

	// Text of the server's choosing in the place where a real device sends text of its own: the description of a disconnect message.
	private const string MARKER = "device-text-marker-7f3a";

	private const string CONFIG_LINE = "set interfaces ge-0/0/0 description uplink";

	private static readonly TimeSpan _idleBound = TimeSpan.FromSeconds(15);

	/// <summary>
	/// Verifies a server that drops the connection before the client can open a channel, during the key exchange and right after the login. Documented (the table of exceptions): a DeviceConnectionException is raised when "The connection cannot be opened or was lost", it is
	/// ConnectFailed and retriable with the impact Unknown, and "a throw site that knows that nothing was sent sets None". This test pins Unknown AGAINST that clause: the SSH transport sets no impact at its throw site (SshFailureMapper.MapConnectFailure), and the remark of
	/// NetTillerFailureTable says that the connect path of a transport refines it to None. The discrepancy is an owner question (implement None at the connect throw sites, or strike the clause and the remark); until it is answered this is a pin of the current behaviour.
	/// Documented ("Exception and log hygiene"): the libraries under NetTiller carry device text in their exceptions (the description of an SSH disconnect), "so NetTiller never attaches them", and "ToString() of a NetTiller exception carries no text the device sent". A positive
	/// control shows that the marker really was sent: a plain client of the SSH library, with no NetTiller code in between, connects to the same server first (the fault strikes its connection too) and is told the marker in its own exception, so an absent marker in the exceptions and
	/// the logs of NetTiller is the work of the carrier and not of a fault that sent nothing. The call of NetTiller is the second connection and fails once (the default policy makes a single attempt); the next call is the third connection and runs.
	/// </summary>
	/// <param name="stage">The stage at which the server drops the first two connections.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData("KeyExchange")]
	[InlineData("Login")]
	public async Task Disconnect_BeforeAChannelOpens_FailsAsARetriableConnectionFailureWithoutDeviceText_AndTheNextCallConnects(string stage)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Arrange
		ScriptedFault fault = new() { Text = MARKER, Stage = Enum.Parse<ScriptedFaultStage>(stage), Connections = static position => position <= 2 };
		await using ScriptedDeviceHost host = await ScriptedDeviceHost.StartAsync(DEVICE_TYPE, new ScriptedServerOptions { Fault = fault }, cancellationToken: cancellationToken);

		// Act
		string toldToTheLibrary = await ScriptedConnections.LibraryFailureTextAsync(host.Server, cancellationToken);
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => host.Client.SendCommandAsync(host.Target, SHOW, cancellationToken: cancellationToken));
		CommandResult next = await host.Client.SendCommandAsync(host.Target, SHOW, cancellationToken: cancellationToken);
		bool idle = await host.Server.WaitUntilIdleAsync(_idleBound, cancellationToken);

		// Assert
		// Windows may drop the disconnect message when the server closes the connection during the key exchange, so there
		// neither the text nor the reason of the server is certain to arrive.
		bool messageArrives = !OperatingSystem.IsWindows() || stage != nameof(ScriptedFaultStage.KeyExchange);
		if (messageArrives)
		{
			Assert.Contains(MARKER, toldToTheLibrary, StringComparison.Ordinal);
		}

		Assert.Equal((NetTillerFailureKind.ConnectFailed, true, DeviceStateImpact.Unknown), (failure.FailureKind, failure.IsRetriable, failure.DeviceStateImpact));
		if (messageArrives)
		{
			Assert.Equal($"The SSH connection to '{ScriptedSshServer.Host}:{host.Server.Port}' failed (ByApplication).", failure.Message);
		}

		Assert.DoesNotContain(MARKER, failure.ToString(), StringComparison.Ordinal);
		Assert.NotEmpty(host.Logs.Entries);
		Assert.All(host.Logs.Entries, static entry => Assert.DoesNotContain(MARKER, entry, StringComparison.Ordinal));
		Assert.Equal([$"{stage} on connection 1", $"{stage} on connection 2"], host.Server.Faults);
		Assert.Contains(SHOW_EXPECTED, next.Output, StringComparison.Ordinal);
		Assert.Equal(3, host.Server.AcceptedSessions);
		Assert.True(idle, "A connection of the server was still open after the calls ended.");
		Assert.Equal(0, host.AbandonedCloses);
	}

	/// <summary>
	/// Verifies a server that drops the connection as a command arrives, instead of answering it. Documented: "An operation that ends in a way that leaves the shell state unknown (a cancellation, a timeout, the output limit, a closed channel) poisons the session", and the
	/// table of exceptions: a channel that closes mid-read is a DeviceReadException (ReadFailed, impact Unknown), which is not retriable once the command was written. The next call connects afresh.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Disconnect_AsACommandArrives_FailsTheCommandAsAFinalLostChannel_AndThePoisonedSessionIsNotVouchedFor()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Arrange
		ScriptedFault fault = new() { Text = MARKER, Stage = ScriptedFaultStage.ShellLine, LinePrefix = SHOW, Connections = static position => position == 1 };
		await using ScriptedDeviceHost host = await ScriptedDeviceHost.StartAsync(DEVICE_TYPE, new ScriptedServerOptions { Fault = fault }, cancellationToken: cancellationToken);

		// Act
		(NetTillerException? failure, bool shellStateKnown) = await host.FailureOfAsync(async (session, token) => _ = await session.SendCommandAsync(SHOW, cancellationToken: token), cancellationToken);
		CommandResult next = await host.Client.SendCommandAsync(host.Target, SHOW, cancellationToken: cancellationToken);
		bool idle = await host.Server.WaitUntilIdleAsync(_idleBound, cancellationToken);

		// Assert
		DeviceReadException lost = Assert.IsType<DeviceReadException>(failure);
		Assert.Equal((NetTillerFailureKind.ReadFailed, false, DeviceStateImpact.Unknown), (lost.FailureKind, lost.IsRetriable, lost.DeviceStateImpact));
		Assert.False(shellStateKnown);
		Assert.Equal(["ShellLine on connection 1"], host.Server.Faults);
		Assert.Contains(SHOW_EXPECTED, next.Output, StringComparison.Ordinal);
		Assert.True(idle, "A connection of the server was still open after the calls ended.");
		Assert.Equal(0, host.AbandonedCloses);
	}

	/// <summary>
	/// Verifies a server that drops the connection as the commit line arrives. Documented: "When the connection drops, or the device goes silent or floods, after the commit command was written, the commit may or may not have landed: the call fails with a
	/// DeviceCommitOutcomeUnknownException, which is not retriable and has the impact Unknown ... and never with a plain connection error that a retry would repeat". The device never saw the commit line: its candidate holds the staged line and nothing is in force,
	/// which is exactly what the session could not know.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Disconnect_AsTheCommitLineArrives_FailsAsAnUnknownCommitOutcome_AndTheDeviceNeverSawTheCommit()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Arrange
		ScriptedFault fault = new() { Text = MARKER, Stage = ScriptedFaultStage.ShellLine, LinePrefix = "commit", Connections = static position => position == 1 };
		await using ScriptedDeviceHost host = await ScriptedDeviceHost.StartAsync(DEVICE_TYPE, new ScriptedServerOptions { Fault = fault }, cancellationToken: cancellationToken);

		// Act
		DeviceCommitOutcomeUnknownException unknown = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => host.Client.SendConfigAsync(host.Target, [CONFIG_LINE], new ConfigOptions { CommitAfter = true }, cancellationToken));
		bool idle = await host.Server.WaitUntilIdleAsync(_idleBound, cancellationToken);

		// Assert
		Assert.Equal((NetTillerFailureKind.CommitOutcomeUnknown, false, DeviceStateImpact.Unknown, false), (unknown.FailureKind, unknown.IsRetriable, unknown.DeviceStateImpact, unknown.CommitConfirmed));
		Assert.Equal(["ShellLine on connection 1"], host.Server.Faults);
		ScriptedDevice device = Assert.Single(host.Server.Devices);
		Assert.Empty(device.Commits);
		Assert.Empty(device.Running);
		Assert.Equal([CONFIG_LINE], device.Applied);
		Assert.True(idle, "A connection of the server was still open after the call ended.");
		Assert.Equal(0, host.AbandonedCloses);
	}

	/// <summary>
	/// Verifies a shell that stalls on a live connection: the device swallows a command without echoing it and never answers, while the SSH layer of the server goes on answering. Documented (section 17.4, "A command waits for its echo, but not for ever"): "The wait for
	/// the echo is the read timeout capped at 10 s, so a device that never echoes fails at the read timeout, or after ten seconds, and not after the longest timeout a caller can set". The read timeout of the call here is 2 s, below the cap, so the call fails at 2 s: with the read
	/// timeout (ReadTimeout, impact Unknown, not retriable because the command was written) and not with a connection failure; the session is poisoned; the next call connects afresh. The wait is bounded from below by the read timeout (a quarter of a second of tolerance for a timer that fires early on a loaded host)
	/// and, generously, from above by 8 s: a read timeout of the call that the engine ignored would wait for the 10 s cap of the echo wait (the default of the options is 15 s) and fail the bound. This test makes no claim about the keep-alive of the client
	/// (the keep-alive tests of this class count it), and the server-side probes of keep-alive starvation are not expressed by the scripted server.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Silence_OfAStalledShellOnALiveConnection_IsDetectedByTheReadTimeout_AndTheNextCallConnects()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Arrange
		const string silent = "show silently";
		TimeSpan readTimeout = TimeSpan.FromSeconds(2);
		ScriptedServerOptions options = new() { Stall = static line => line.StartsWith(silent, StringComparison.Ordinal), EchoStalledLines = false };
		await using ScriptedDeviceHost host = await ScriptedDeviceHost.StartAsync(DEVICE_TYPE, options, cancellationToken: cancellationToken);
		TimeSpan waited = TimeSpan.Zero;

		// Act
		(NetTillerException? failure, bool shellStateKnown) = await host.FailureOfAsync(async (session, token) =>
		{
			Stopwatch watch = Stopwatch.StartNew();
			try
			{
				_ = await session.SendCommandAsync(silent, new CommandOptions { ReadTimeout = readTimeout }, token);
			}
			finally
			{
				waited = watch.Elapsed;
			}
		}, cancellationToken);
		CommandResult next = await host.Client.SendCommandAsync(host.Target, SHOW, cancellationToken: cancellationToken);
		bool idle = await host.Server.WaitUntilIdleAsync(_idleBound, cancellationToken);

		// Assert
		DeviceReadTimeoutException timeout = Assert.IsType<DeviceReadTimeoutException>(failure);
		Assert.Equal((NetTillerFailureKind.ReadTimeout, false, DeviceStateImpact.Unknown), (timeout.FailureKind, timeout.IsRetriable, timeout.DeviceStateImpact));
		Assert.False(shellStateKnown);
		Assert.True(waited >= TimeSpan.FromSeconds(1.75), $"The call ended after {waited}, before the read timeout of {readTimeout} could run out.");
		Assert.True(waited < TimeSpan.FromSeconds(8), $"The call ended after {waited}: the read timeout of {readTimeout} was not what ended it.");
		Assert.Equal([silent], host.Server.StalledLines);
		Assert.Contains(SHOW_EXPECTED, next.Output, StringComparison.Ordinal);
		Assert.Equal(2, host.Server.AcceptedSessions);
		Assert.True(idle, "A connection of the server was still open after the calls ended.");
		Assert.Equal(0, host.AbandonedCloses);
	}

	/// <summary>
	/// Verifies a channel beyond the budget of the client on a device that would take one more. Documented: "A connection may have SshOptions.MaxConcurrentChannels channels open at once (4 by default, 1 to 100), the shell included. The library blocks without a timeout on
	/// the first channel beyond its own session limit, so the carrier reserves a channel before it calls the library and refuses the channel beyond the budget at once with a DeviceBusyException" (DeviceBusy, retriable, impact None). The server is set to refuse a second
	/// channel as well, so a request that reached it would be counted: none did, and the shell goes on answering.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task ExecChannel_BeyondTheBudgetOfTheClient_IsRefusedAsBusyAtOnce_AndTheServerIsNeverAsked()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Arrange
		await using ScriptedSshServer server = await DeviceScenarios.For(DEVICE_TYPE).StartServerAsync(new ScriptedServerOptions { MaxChannelsPerConnection = 1 }, cancellationToken: cancellationToken);
		ScriptedSshServer.ReceivedLog received = server.StartRecording();
		await using SshShellTransport transport = await ScriptedConnections.ConnectAsync(server, cancellationToken, static options => options.MaxConcurrentChannels = 1);

		// Act
		DeviceBusyException busy = await Assert.ThrowsAsync<DeviceBusyException>(async () => await transport.Channels.OpenExecAsync("cat", cancellationToken: cancellationToken));
		await transport.WriteAsync(SHOW + "\n", cancellationToken);
		string answer = await SshHarness.ReadUntilAsync(transport, SHOW_EXPECTED, TimeSpan.FromSeconds(20), cancellationToken);

		// Assert
		Assert.Equal("All 1 channels of the connection are in use (the interactive shell counts as one). Close a channel first, or raise SshOptions.MaxConcurrentChannels.", busy.Message);
		Assert.Equal((NetTillerFailureKind.DeviceBusy, true, DeviceStateImpact.None), (busy.FailureKind, busy.IsRetriable, busy.DeviceStateImpact));
		Assert.Empty(server.RefusedChannels);
		Assert.DoesNotContain(received.Snapshot().Channels.SelectMany(static channel => channel.Requests), static request => request.StartsWith("exec", StringComparison.Ordinal));
		Assert.Contains(SHOW_EXPECTED, answer, StringComparison.Ordinal);
		Assert.Equal(1, transport.Connection.OpenChannels);
	}

	/// <summary>
	/// Verifies a device that accepts fewer channels than the client allows (one, as the IOS family does): the request of the file channel on the connection that carries the shell is refused by the server. Documented: "it also lets the library try a channel open once, so a
	/// channel that the server refuses is reported the same way and the connection survives". The server agrees to the open and answers the request with a failure, so the refusal arrives as a channel that ends before anything was said, which the SCP transfer reports as its
	/// own fixed failure (FileTransferFailed, retriable, impact Unknown); the connection survives, the reserved channel is given back, and the shell goes on answering.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task ExecChannel_BeyondTheLimitOfTheServer_EndsBeforeTheTransferStarts_AndTheConnectionSurvives()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Arrange
		await using ScriptedSshServer server = await DeviceScenarios.For(DEVICE_TYPE).StartServerAsync(new ScriptedServerOptions { MaxChannelsPerConnection = 1 }, cancellationToken: cancellationToken);
		await using SshShellTransport transport = await ScriptedConnections.ConnectAsync(server, cancellationToken);
		using MemoryStream content = new(Encoding.ASCII.GetBytes("archive bytes"));

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => new ScpFileTransferProvider(transport.Channels, TimeProvider.System).TransferAsync(FileTransferDirection.Put, "/var/tmp/backup.tgz", content, null, cancellationToken));
		bool given = await StreamReading.PollAsync(() => transport.Connection.OpenChannels == 1, TimeSpan.FromSeconds(10), cancellationToken);
		await transport.WriteAsync(SHOW + "\n", cancellationToken);
		string answer = await SshHarness.ReadUntilAsync(transport, SHOW_EXPECTED, TimeSpan.FromSeconds(20), cancellationToken);

		// Assert
		Assert.Equal("The SCP upload failed. The device ended the channel before the transfer started.", failure.Message);
		Assert.Equal((NetTillerFailureKind.FileTransferFailed, true, DeviceStateImpact.Unknown), (failure.FailureKind, failure.IsRetriable, failure.DeviceStateImpact));
		Assert.Equal(["exec on connection 1"], server.RefusedChannels);
		Assert.True(given, "The channel that the server refused was never given back to the budget.");
		Assert.Contains(SHOW_EXPECTED, answer, StringComparison.Ordinal);
		Assert.True(transport.IsAlive);
	}

	/// <summary>
	/// Verifies the open of an exec channel alone against the same limited server (one channel per connection, held by the shell). Documented: "it also lets the library try a channel open once, so a channel that the server refuses is reported the same way". The server agrees to the
	/// open and refuses the exec request, so nothing is reported at the open: the call returns a channel whose stream ends empty, which is the shape that the SCP transfer above reports as its own failure. The server counted the refusal, the reserved channel returns to the budget when
	/// the channel is disposed, and the shell goes on answering. The open failure of a device that is out of sessions (a DeviceBusyException) is covered against a real OpenSSH server in the Docker tier.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task ExecChannel_OpenedAgainstTheLimitOfTheServer_IsAcceptedAndEndsEmpty_AndTheBudgetIsGivenBack()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Arrange
		await using ScriptedSshServer server = await DeviceScenarios.For(DEVICE_TYPE).StartServerAsync(new ScriptedServerOptions { MaxChannelsPerConnection = 1 }, cancellationToken: cancellationToken);
		await using SshShellTransport transport = await ScriptedConnections.ConnectAsync(server, cancellationToken);

		// Act
		ISshChannel channel = await transport.Channels.OpenExecAsync("cat", cancellationToken: cancellationToken);
		byte[] output;
		try
		{
			output = await StreamReading.ReadToEndAsync(channel.Stream, TimeSpan.FromSeconds(20), cancellationToken);
		}
		finally
		{
			await channel.DisposeAsync();
		}

		bool given = await StreamReading.PollAsync(() => transport.Connection.OpenChannels == 1, TimeSpan.FromSeconds(10), cancellationToken);
		await transport.WriteAsync(SHOW + "\n", cancellationToken);
		string answer = await SshHarness.ReadUntilAsync(transport, SHOW_EXPECTED, TimeSpan.FromSeconds(20), cancellationToken);

		// Assert
		Assert.Empty(output);
		Assert.Equal(["exec on connection 1"], server.RefusedChannels);
		Assert.True(given, "The channel that the server refused was never given back to the budget.");
		Assert.Contains(SHOW_EXPECTED, answer, StringComparison.Ordinal);
		Assert.True(transport.IsAlive);
	}
}
