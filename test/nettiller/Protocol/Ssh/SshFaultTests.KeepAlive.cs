// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Protocol.Ssh;

public sealed partial class SshFaultTests
{
	// The keep-alive of the client. The SSH server library raises no event for the probe of a client (a global request that asks for no reply), so the traffic is counted by a relay in front of the server: a connection that nobody uses sends its probes and nothing
	// else. Ten probes are bounded from both sides, with margins for a loaded host. A probe every 200 ms gives ten of them in about two seconds, so an interval of a second or more, the default of ten seconds included, cannot give ten in eight. Ten
	// probes at 200 ms span at least nine intervals (1.8 s), so ten that arrive within 1.4 s were sent at a shorter interval; a loaded host delays timers and joins reads, which makes the span longer and never that much shorter.
	private const int PROBES = 10;

	private static readonly TimeSpan _interval = TimeSpan.FromMilliseconds(200);

	private static readonly TimeSpan _probeBound = TimeSpan.FromSeconds(8);

	private static readonly TimeSpan _leastSpan = TimeSpan.FromMilliseconds(1400);

	private static readonly TimeSpan _silence = TimeSpan.FromSeconds(3);

	/// <summary>Verifies that a connection nobody uses sends keep-alive probes at the configured interval.</summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task KeepAliveInterval_OnAnIdleConnection_SendsProbesAtThatInterval()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Arrange
		await using ScriptedSshServer server = await DeviceScenarios.For(DEVICE_TYPE).StartServerAsync(cancellationToken: cancellationToken);
		using CountingRelay relay = new(server.Port);
		await using SshShellTransport transport = await ConnectThroughAsync(relay, _interval, cancellationToken);
		Stopwatch watch = Stopwatch.StartNew();
		int before = relay.ClientReads;

		// Act
		bool probed = await StreamReading.PollAsync(() => relay.ClientReads - before >= PROBES, _probeBound, cancellationToken);
		TimeSpan span = watch.Elapsed;

		// Assert
		Assert.True(probed, $"The idle connection sent {relay.ClientReads - before} packets in 8 s with a keep-alive interval of 200 ms; at least {PROBES} were expected.");
		Assert.True(span >= _leastSpan, $"{PROBES} packets arrived within {span}; a keep-alive interval of 200 ms cannot send them in less than {_leastSpan}.");
	}

	/// <summary>
	/// Verifies that an interval of zero disables the probes: nothing is sent on a connection nobody uses. A fixed interval longer than the watched time (the default of ten seconds) would be silent too, so whether the connection sends keep-alive traffic at all
	/// is read as well.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task KeepAliveInterval_Zero_SendsNothingOnAnIdleConnection()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Arrange
		await using ScriptedSshServer server = await DeviceScenarios.For(DEVICE_TYPE).StartServerAsync(cancellationToken: cancellationToken);
		using CountingRelay relay = new(server.Port);
		await using SshShellTransport transport = await ConnectThroughAsync(relay, TimeSpan.Zero, cancellationToken);
		long before = relay.ClientBytes;

		// Act
		await Task.Delay(_silence, cancellationToken);

		// Assert
		Assert.Equal(before, relay.ClientBytes);
		Assert.False(transport.Connection.SendsKeepAlive);
		Assert.True(transport.IsAlive);
	}

	/// <summary>
	/// Verifies that the client of the jump host probes too. The device behind the jump host accepts the connection and never speaks, so the connection to the device waits for its first line and has no keep-alive of its own yet: what the jump host receives from then on
	/// is the probes of the client that is logged in to it. The connect is abandoned once they were counted.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task KeepAliveInterval_ThroughAJumpHost_SendsProbesToTheJumpHost()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Arrange
		using LoopbackTarget silent = new(echo: false);
		await using CarrierServer bastion = await CarrierServer.StartAsync(new CarrierServerOptions { ForwardAllowed = (host, port) => host == CarrierServer.HOST && port == silent.Port }, cancellationToken: cancellationToken);
		using CountingRelay relay = new(bastion.Port);
		SshOptions options = SshHarness.Pinned(CarrierServer.HOST, relay.Port, bastion.FingerprintSha256);

		// Strict verification asks for a pin of the device before anything is opened; the silent device never presents a key, so any fingerprint serves.
		options.HostKeyFingerprints[HostKeyPins.EndpointKey(CarrierServer.HOST, silent.Port)] = bastion.FingerprintSha256;
		options.JumpHost = new SshJumpHostOptions { Host = CarrierServer.HOST, Port = relay.Port, Username = CarrierServerOptions.DEFAULT_USER, Password = CarrierServerOptions.DEFAULT_PASSWORD };
		options.KeepAliveInterval = _interval;
		DeviceTransportRequest request = SshHarness.Request(CarrierServer.HOST, silent.Port, connectionTimeout: TimeSpan.FromSeconds(60));
		using CancellationTokenSource abandon = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		// Act
		Task<IDeviceTransport> connect = SshHarness.Factory(options).CreateAsync(request, abandon.Token).AsTask();
		bool reached = await StreamReading.PollAsync(() => silent.Accepted == 1, TimeSpan.FromSeconds(30), cancellationToken);
		Stopwatch watch = Stopwatch.StartNew();
		int before = relay.ClientReads;
		bool probed = await StreamReading.PollAsync(() => relay.ClientReads - before >= PROBES, _probeBound, cancellationToken);
		TimeSpan span = watch.Elapsed;
		int sent = relay.ClientReads - before;
		bool waiting = !connect.IsCompleted;
		await abandon.CancelAsync();

		// Assert
		Assert.True(reached, "The jump host never opened the connection to the device.");
		Assert.True(waiting, "The connect to the silent device ended before the probes were counted.");
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connect);
		Assert.True(probed, $"The jump host received {sent} packets in 8 s with a keep-alive interval of 200 ms; at least {PROBES} were expected.");
		Assert.True(span >= _leastSpan, $"{PROBES} packets arrived within {span}; a keep-alive interval of 200 ms cannot send them in less than {_leastSpan}.");
	}

	// Connects to the scripted server through the relay (the pin is the one of the endpoint of the relay), and runs one command to the end so that nothing of the connect is still on its way.
	private static async Task<SshShellTransport> ConnectThroughAsync(CountingRelay relay, TimeSpan keepAlive, CancellationToken cancellationToken)
	{
		SshOptions options = SshHarness.Pinned(ScriptedSshServer.Host, relay.Port, ScriptedSshServer.HostKeyFingerprintSha256);
		options.KeepAliveInterval = keepAlive;
		DeviceTransportRequest request = SshHarness.Request(ScriptedSshServer.Host, relay.Port, ScriptedCredentials.USER, ScriptedCredentials.PASSWORD);
		SshShellTransport transport = (SshShellTransport)await SshHarness.Factory(options).CreateAsync(request, cancellationToken);
		try
		{
			await transport.WriteAsync(SHOW + "\n", cancellationToken);
			_ = await SshHarness.ReadUntilAsync(transport, SHOW_EXPECTED, TimeSpan.FromSeconds(20), cancellationToken);
			return transport;
		}
		catch
		{
			await transport.DisposeAsync();
			throw;
		}
	}
}
