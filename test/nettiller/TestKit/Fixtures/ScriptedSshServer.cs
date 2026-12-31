// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Threading.Channels;

using LibraryChannel = GoldBull.Ssh.Channels.ISshChannel;

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// A real SSH server (GoldBull.Ssh.Server, in process, loopback only) whose shell channel is played by one of the transcript simulators of
/// <c>NetTiller.Core.Tests</c> (<c>CiscoIosScript</c>, <c>JunosScript</c>, ...). Every accepted shell gets its own <see cref="ScriptedDevice"/>
/// from the factory, so connections never share state and a test can inspect what each device received afterwards.
/// </summary>
/// <remarks>
/// <para>
/// The server authenticates with a password only, offers one ECDSA nistp256 host key that all servers of the test process share (generated once), and answers the <c>shell</c> request; an <c>exec</c> request (SCP) is refused, unless
/// <see cref="ScriptedServerOptions.Fault"/> makes the server play an SCP server that fails. The session channel is the server's own handler, not the shell handler of the library, so that it can refuse, end and drop what a device would.
/// Each shell runs a pump: the bytes the client typed are split into lines, each line goes to the simulator, and whatever the simulator
/// printed is sent back. The simulators run on a fake clock that the pump advances, so delayed transcript chunks cost no real time.
/// </para>
/// <para>
/// The server keeps every byte a client sent before it disconnected. A NetTiller client ends its session right after it wrote the logout; the library keeps what has arrived readable after the connection ended, and a reader of its own, apart from the pump, takes it off the channel and records it. A session that is
/// still open when the server is disposed gets <see cref="Dispose"/> to read what is left of it before the server stops, and the pump knows when its client is gone, so the answer to the
/// last line is not a failure.
/// </para>
/// <para>
/// <see cref="Errors"/> holds what the server itself got wrong, and it may not be empty when a client leaves: a client that closes its TCP stream without the SSH disconnect ends its connection with the reason <see cref="SshDisconnectReason.ConnectionLost"/>. That is the client going away, so it is counted in <see cref="LostConnections"/> and is not an error; every error the server logs, every other failure of a connection, and every failure of a pump while its client is still connected, stays in <see cref="Errors"/>.
/// </para>
/// <para>
/// Nothing here can hang the test run: the pump stops when the server is disposed, and <see cref="Dispose"/> bounds the wait for the sessions, the server shutdown and the wait for the pumps.
/// </para>
/// <para>
/// The pump drives an <see cref="IDeviceTransport"/>, so a shell can be played by something other than a transcript simulator: <see cref="Over"/> starts a server whose shells are played by the transports a factory makes (the replay SSH server plays a recorded transcript this way). A transport that
/// refuses a write with a <see cref="ReplayMismatchException"/> ends its channel (the end of the file and a close) and its message, which the replay masks, is kept in <see cref="Mismatches"/>; it is not sent to the client and it is not an error of the server.
/// </para>
/// <para>
/// The port comes from a throwaway listener: the server asks the operating system for a free loopback port, releases it and listens on it. Between the release
/// and the start another socket can take the port. A holder that does not use address reuse makes the start fail with a <see cref="SocketException"/>; the server then discards that instance, probes a new port and tries again, up to five
/// attempts in all, and the start throws the exception of the fifth. Test projects run side by side and the system may choose among only a few thousand ports, so two processes did meet on one port, without an error when the holder allowed it.
/// That is closed by a claim: a process-wide set holds the ports of the servers that run (and of the starts under way), and each of those ports also has a file in the temporary folder (<see cref="PortClaimPath"/>) that the server keeps locked, which other processes of the same user respect. A probed port that is claimed is probed again,
/// and <see cref="Dispose"/> gives the port back.
/// </para>
/// </remarks>
internal sealed partial class ScriptedSshServer : IAsyncDisposable
{
	private const int PORT_ATTEMPTS = 5;

	// A probe that keeps offering ports that servers hold is given up after this many offers (the operating system does not hand out a port that a listener holds, so this takes a probe that is not the system's).
	private const int MAX_PROBES = 20;

	private static readonly TimeSpan _disconnectWait = TimeSpan.FromSeconds(2);

	// A client that finished has sent its last bytes and its disconnect; Dispose lets the server take them before it stops. A session whose client is still connected delays the stop by this long.
	private static readonly TimeSpan _sessionDrainTimeout = TimeSpan.FromSeconds(3);

	// A pump can fail on a connection that is going down before the server has said that the connection ended. It is judged after that, up to this long.
	private static readonly TimeSpan _sessionEndGrace = TimeSpan.FromSeconds(2);

	// A pump that is blocked in a callback of a test (a stalled line) cannot be cancelled; Dispose waits this long for the pumps to end before it gives up on them.
	private static readonly TimeSpan _pumpJoinTimeout = TimeSpan.FromSeconds(1);

	// NETTILLER_IT_TRACE=<file> appends every line the client typed and every chunk the device printed, with a time stamp, to that file (test output capture hides the console).
	private static readonly Lock _traceLock = new();

	private static readonly string? _tracePath = Environment.GetEnvironmentVariable("NETTILLER_IT_TRACE");

	// The ports that servers of this process listen on or are being started on, each with the locked file that keeps other processes off it. Two sockets that allow address reuse can share a port without an error.
	private static readonly ConcurrentDictionary<int, FileStream?> _claimedPorts = new();

	private static readonly Lazy<ECParameters> _hostKeyParameters = new(static () =>
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		return key.ExportParameters(includePrivateParameters: true);
	});

	private static readonly Lazy<string> _fingerprint = new(static () =>
	{
		using SshEcdsaPrivateKey key = InProcessSshHost.CreateHostKey(_hostKeyParameters.Value);
		return InProcessSshHost.Fingerprint(key);
	});

	private readonly Func<ScriptedDevice>? _deviceFactory;

	private readonly Func<ManualTimeProvider, IDeviceTransport>? _transportFactory;

	private readonly ScriptedServerOptions _options;

	private readonly CancellationTokenSource _shutdown = new();

	// Read once: a request that arrives after the server was disposed must not touch the disposed source.
	private readonly CancellationToken _stopping;

	private readonly ConcurrentQueue<ScriptedDevice> _devices = new();

	private readonly ConcurrentQueue<string> _logins = new();

	private readonly ConcurrentQueue<string> _loginNames = new();

	private readonly ConcurrentQueue<string> _ptyRequests = new();

	private readonly ConcurrentQueue<string> _errors = new();

	private readonly ConcurrentQueue<string> _stalledLines = new();

	private readonly ConcurrentQueue<string> _faults = new();

	private readonly ConcurrentQueue<string> _refusedChannels = new();

	private readonly ConcurrentQueue<string> _mismatches = new();

	private readonly ConcurrentQueue<Task> _pumps = new();

	// The tasks that read what the clients send, apart from the pumps: what they have not read yet is lost when the server stops.
	private readonly ConcurrentQueue<Task> _readers = new();

	// The position of each open connection, by the address of its client.
	private readonly ConcurrentDictionary<EndPoint, Connection> _connections = new();

	// Which connection a connection of the protocol is: told by the policy that is asked before a channel opens.
	private readonly ConditionalWeakTable<ISshConnection, Connection> _opened = new();

	// The connections that have logged in, in order, until the server says that the protocol runs on them.
	private readonly ConcurrentQueue<Connection> _loggedIn = new();

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "DisposeAsync stops it, within its time limit.")]
	private InProcessSshHost _server = null!;

	private int _activeSessions;

	private int _acceptedSessions;

	private int _lostConnections;

	private long _channelOrder;

	private int _disposed;

	private volatile ReceivedLog? _received;

	private ScriptedSshServer(Func<ScriptedDevice>? deviceFactory, Func<ManualTimeProvider, IDeviceTransport>? transportFactory, ScriptedServerOptions? options)
	{
		_deviceFactory = deviceFactory;
		_transportFactory = transportFactory;
		_options = options ?? new ScriptedServerOptions();
		_stopping = _shutdown.Token;
	}

	/// <summary>Starts a server on a free loopback port whose shells are played by simulated devices.</summary>
	/// <param name="deviceFactory">Creates the simulated device of each new shell.</param>
	/// <param name="options">The behaviour switches; <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the running server.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="deviceFactory"/> is <see langword="null"/>.</exception>
	/// <exception cref="SocketException">The server could not bind a port in five attempts (see the remarks of the class).</exception>
	public static Task<ScriptedSshServer> StartAsync(Func<ScriptedDevice> deviceFactory, ScriptedServerOptions? options = null, CancellationToken cancellationToken = default) =>
		StartAsync(deviceFactory, options, ProbeLoopbackPort, cancellationToken);

	internal static Task<ScriptedSshServer> StartAsync(Func<ScriptedDevice> deviceFactory, ScriptedServerOptions? options, Func<int> portProbe, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(deviceFactory);
		ArgumentNullException.ThrowIfNull(portProbe);

		return StartCoreAsync(new ScriptedSshServer(deviceFactory, null, options), portProbe, cancellationToken);
	}

	/// <summary>Starts a server whose shells are played by the transports a factory makes, in place of the simulated devices, and listens on a free loopback port.</summary>
	/// <param name="transportFactory">Makes the transport of each new shell, on the fake clock that the pump of the shell advances. <see cref="Devices"/> stays empty.</param>
	/// <param name="options">The behaviour switches; <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the running server.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="transportFactory"/> is <see langword="null"/>.</exception>
	/// <exception cref="SocketException">The server could not bind a port in five attempts (see the remarks of the class).</exception>
	public static Task<ScriptedSshServer> OverAsync(Func<ManualTimeProvider, IDeviceTransport> transportFactory, ScriptedServerOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(transportFactory);

		return StartCoreAsync(new ScriptedSshServer(null, transportFactory, options), ProbeLoopbackPort, cancellationToken);
	}

	private static async Task<ScriptedSshServer> StartCoreAsync(ScriptedSshServer server, Func<int> portProbe, CancellationToken cancellationToken)
	{
		(server._server, server.Port) = await StartOnAFreePortAsync(portProbe, server.CreateServerAsync, cancellationToken).ConfigureAwait(false);
		Created?.Invoke(server);
		return server;
	}

	/// <summary>
	/// Gets or sets a callback that observes every instance when its start ends (the server already listens, but nobody knows its port yet); it is <see langword="null"/> (a no-op)
	/// unless a test project installs one.
	/// </summary>
	/// <remarks>
	/// The SSH golden recorder of <c>NetTiller.Integration.Standalone.Tests</c> uses it to find the servers each test created and to call <see cref="StartRecording"/>. This type is shared with other
	/// test projects through <c>NetTiller.TestKit</c>, so the hook is a plain delegate and refers to no other type.
	/// </remarks>
	public static Action<ScriptedSshServer>? Created { get; set; }

	/// <summary>
	/// Gets or sets a callback that receives every interactive shell the server accepts, right after the shell started; it is <see langword="null"/> (a no-op) unless a test installs one.
	/// </summary>
	/// <remarks>
	/// For a test that must hold the server at a known point: a subscriber of <see cref="ShellChannel.DataReceived"/> runs on the reader of the shell, after the bytes were recorded and before the simulated device is given them.
	/// </remarks>
	public Action<ShellChannel>? ShellOpened { get; set; }

	/// <summary>Gets the loopback address the server listens on.</summary>
	public static string Host => "127.0.0.1";

	/// <summary>Gets the SHA-256 fingerprint of the host key in the unpadded base64 form OpenSSH and NetTiller print (43 characters, no prefix).</summary>
	public static string HostKeyFingerprintSha256 => _fingerprint.Value;

	/// <summary>Gets the TCP port the server listens on.</summary>
	public int Port { get; private set; }

	/// <summary>Gets a <c>host:port</c> key for host-key pins and log messages.</summary>
	public string Endpoint => string.Create(CultureInfo.InvariantCulture, $"{Host}:{Port}");

	/// <summary>Gets the simulated devices created so far, one per accepted shell, in the order the shells opened.</summary>
	public IReadOnlyList<ScriptedDevice> Devices => [.. _devices];

	/// <summary>Gets the accounts that logged in successfully, one entry per authenticated connection: the name of the account, without the login options after a plus sign when the server reads them.</summary>
	public IReadOnlyList<string> Logins => [.. _logins];

	/// <summary>Gets the login names exactly as the clients sent them, one entry per authenticated connection (<c>admin+ct512w1000h</c> where <see cref="Logins"/> holds <c>admin</c>).</summary>
	public IReadOnlyList<string> LoginNames => [.. _loginNames];

	/// <summary>Gets the pseudo-terminal requests received (<c>terminal widthxheight</c>).</summary>
	public IReadOnlyList<string> PtyRequests => [.. _ptyRequests];

	/// <summary>Gets what the clients sent, or <see langword="null"/> when <see cref="StartRecording"/> was never called (nothing is recorded then).</summary>
	public ReceivedLog? Received => _received;

	/// <summary>Gets the unexpected server-side errors (an error the server logs, a connection that failed, a pump), not counting the connections that a client dropped (<see cref="LostConnections"/>). A test that does not provoke a fault may assert it is empty.</summary>
	public IReadOnlyList<string> Errors => [.. _errors];

	/// <summary>Gets how many times a client closed its TCP stream without the SSH disconnect, so that its connection ended with the reason <see cref="SshDisconnectReason.ConnectionLost"/>; that is a client that left, not an error of the server.</summary>
	public int LostConnections => Volatile.Read(ref _lostConnections);

	/// <summary>Gets the lines the server swallowed because <see cref="ScriptedServerOptions.Stall"/> selected them (without their line terminator).</summary>
	public IReadOnlyList<string> StalledLines => [.. _stalledLines];

	/// <summary>
	/// Gets the faults the server attempted to inject, one entry per fault (<c>stage on connection n</c>), so a test can prove that the scenario it studies actually engaged during
	/// the call.
	/// </summary>
	/// <remarks>
	/// An entry is recorded when the server begins the injection (this is an attempt, not a confirmed outcome): for a disconnect stage
	/// (<see cref="ScriptedFaultStage.KeyExchange"/>, <see cref="ScriptedFaultStage.Login"/>, <see cref="ScriptedFaultStage.ShellLine"/>,
	/// <see cref="ScriptedFaultStage.ScpDisconnect"/>) the entry is added before the disconnect is started and stays even if that fails (best
	/// effort: the client may already be gone), so it does not prove the client actually received or processed a disconnect message; for
	/// <see cref="ScriptedFaultStage.ScpErrorLine"/> there is no disconnect at all, only the SCP error line the server sent on the channel. A test that needs to
	/// know a session actually closed reads <see cref="ActiveSessions"/> or the client-side failure, not this property.
	/// </remarks>
	public IReadOnlyList<string> Faults => [.. _faults];

	/// <summary>
	/// Gets the channel requests the server refused because the connection already carried <see cref="ScriptedServerOptions.MaxChannelsPerConnection"/> channels, one entry per request
	/// (<c>exec on connection n</c>).
	/// </summary>
	public IReadOnlyList<string> RefusedChannels => [.. _refusedChannels];

	/// <summary>
	/// Gets the messages of the <see cref="ReplayMismatchException"/> that the transport of a shell raised for a line the client wrote, one entry for each; the shell ended its channel. A replayed transport masks the text in the message, so an entry holds no secret
	/// that the replay was told about.
	/// </summary>
	public IReadOnlyList<string> Mismatches => [.. _mismatches];

	/// <summary>Gets how many SSH connections the server accepted so far.</summary>
	public int AcceptedSessions => Volatile.Read(ref _acceptedSessions);

	/// <summary>Gets how many SSH connections are open right now.</summary>
	public int ActiveSessions => Volatile.Read(ref _activeSessions);

	/// <summary>Waits until no connection is open and what the clients sent on them has been read, up to <paramref name="timeout"/>.</summary>
	/// <param name="timeout">The longest wait.</param>
	/// <param name="cancellationToken">A token that aborts the wait.</param>
	/// <returns><see langword="true"/> when every connection is closed; <see langword="false"/> when some were still open at the deadline.</returns>
	public async Task<bool> WaitUntilIdleAsync(TimeSpan timeout, CancellationToken cancellationToken)
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		deadline.CancelAfter(timeout);
		try
		{
			while (!IsIdle)
			{
				await Task.Delay(TimeSpan.FromMilliseconds(50), deadline.Token);
			}

			return true;
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return IsIdle;
		}
	}

	// A connection can end while its bytes are still being read, and what was read of them is what the log holds.
	private bool IsIdle => ActiveSessions == 0 && _readers.All(static reader => reader.IsCompleted);

	/// <summary>
	/// Sends an <c>SSH_MSG_DISCONNECT</c> with the given description on every connection that is open right now, the way a device that drops its management sessions does.
	/// </summary>
	/// <param name="description">The description of the disconnect message.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns how many connections were disconnected.</returns>
	public async Task<int> DisconnectAllAsync(string description, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(description);

		List<Task<bool>> disconnects = [];
		foreach (SshServerConnectionInfo connection in _server.Connections.List())
		{
			_faults.Enqueue("on demand");
			disconnects.Add(_server.Connections.DisconnectAsync(connection.ConnectionId, SshDisconnectReason.ByApplication, description, CancellationToken.None).AsTask());
		}

		// The message is on its way when this completes, which the wait bounds.
		try
		{
			await Task.WhenAll(disconnects).WaitAsync(_disconnectWait, cancellationToken).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			// A connection that does not take the message in time is left to the stop of the server.
		}

		return disconnects.Count;
	}

	/// <summary>
	/// Starts recording what the clients send (connections, channel requests and the bytes of each channel). It records nothing that happened before the call, so call it right after
	/// the server started, before the first client connects; a second call returns the same log.
	/// </summary>
	/// <returns>The log.</returns>
	public ReceivedLog StartRecording()
	{
		ReceivedLog log = _received ??= new ReceivedLog();
		return log;
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		// A NetTiller client closes its connection and returns; the server may not have read the last bytes of it yet (the logout), and stopping the server discards
		// what is still unread. Wait for the sessions to end and to be read first: the wait costs nothing when the clients are gone and ends as soon as the last session has ended.
		_ = await WaitUntilIdleAsync(_sessionDrainTimeout, CancellationToken.None).ConfigureAwait(false);
		await _shutdown.CancelAsync().ConfigureAwait(false);

		// Bounded so that a stuck session can never hang the test run.
		if (await _server.StopAsync(CancellationToken.None).ConfigureAwait(false))
		{
			// The listener is closed, so the port can be handed out again. A stop that timed out keeps the port claimed: the listener may still be open.
			ReleasePort(Port);
		}

		// The pumps end on the cancellation; after this the errors of the server are final. A pump never faults (it records what fails), so the wait only ends early or times out.
		try
		{
			await Task.WhenAll(_pumps).WaitAsync(_pumpJoinTimeout, CancellationToken.None).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			// A stuck pump must not hang the test run.
		}

		_shutdown.Dispose();
	}
}
