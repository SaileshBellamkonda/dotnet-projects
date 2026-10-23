// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading.Channels;

using FxSsh;
using FxSsh.Algorithms;
using FxSsh.Services;

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// A real SSH server (FxSsh, in process, loopback only) whose shell channel is played by one of the transcript simulators of
/// <c>NetTiller.Core.Tests</c> (<c>CiscoIosScript</c>, <c>JunosScript</c>, ...). Every accepted shell gets its own <see cref="ScriptedDevice"/>
/// from the factory, so connections never share state and a test can inspect what each device received afterwards.
/// </summary>
/// <remarks>
/// <para>
/// The server authenticates with a password only (FxSsh has no keyboard-interactive), offers one ECDSA nistp256 host key that
/// all servers of the test process share (generated once), and answers the <c>shell</c> request; an <c>exec</c> request (SCP) is refused, unless
/// <see cref="ScriptedServerOptions.Fault"/> makes the server play an SCP server that fails.
/// Each shell runs a pump: the bytes the client typed are split into lines, each line goes to the simulator, and whatever the simulator
/// printed is sent back. The simulators run on a fake clock that the pump advances, so delayed transcript chunks cost no real time.
/// </para>
/// <para>
/// The server keeps every byte a client sent before it disconnected. FxSsh would drop the messages it has queued but not yet delivered when a session ends, and a NetTiller client ends its
/// session right after it wrote the logout, so the channel data is taken off the queue by a <see cref="ChannelDataTap"/> when the session reads it from the socket. A session that is
/// still open when the server is disposed gets <see cref="Dispose"/> to read what is left of it before the server stops, and the pump knows when its client is gone, so the answer to the
/// last line is not a failure.
/// </para>
/// <para>
/// <see cref="Errors"/> holds what the server itself got wrong, and it may not be empty when a client leaves: when a client closes its TCP stream while the FxSsh message loop is busy with an earlier message (or the client never sent the SSH
/// disconnect), the loop can raise an <see cref="SshConnectionException"/> of the reason <see cref="DisconnectReason.ConnectionLost"/>. That is the client going away, so it is counted in <see cref="LostConnections"/> and is not an error (the
/// race itself was seen once in a lab run and is not reproduced on demand; the tests pin the signature of the exception and how the server classifies it); every other exception that FxSsh raises, and every failure of a pump while its client is still connected, stays in <see cref="Errors"/>.
/// </para>
/// <para>
/// Nothing here can hang the test run: the pump stops when the server is disposed, and <see cref="Dispose"/> bounds the wait for the sessions, the FxSsh shutdown and the wait for the pumps.
/// </para>
/// <para>
/// The pump drives an <see cref="IDeviceTransport"/>, so a shell can be played by something other than a transcript simulator: <see cref="Over"/> starts a server whose shells are played by the transports a factory makes (the replay SSH server plays a recorded transcript this way). A transport that
/// refuses a write with a <see cref="ReplayMismatchException"/> ends its channel (the end of the file and a close) and its message, which the replay masks, is kept in <see cref="Mismatches"/>; it is not sent to the client and it is not an error of the server.
/// </para>
/// <para>
/// The port comes from a throwaway listener: the server asks the operating system for a free loopback port, releases it and starts FxSsh on it, because FxSsh offers no public way to bind port 0 and read the port back. Between the release
/// and the start another socket can take the port. A holder that does not use address reuse makes the start fail with a <see cref="SocketException"/>; the server then discards that FxSsh instance, probes a new port and tries again, up to five
/// attempts in all, and the constructor throws the exception of the fifth. A holder that is another FxSsh server does not stop the start: measured on Linux, a second FxSsh server binds a port that an FxSsh server already listens on without an error, so that collision is silent and shows only as a client that
/// reaches the wrong server (a refused login, a host key or a device that is not the one expected), never as an exception. Test projects run side by side and the system may choose among only a few thousand ports, so two processes did meet on one port.
/// Both cases are closed by a claim: a process-wide set holds the ports of the servers that run (and of the starts under way), and each of those ports also has a file in the temporary folder (<see cref="PortClaimPath"/>) that the server keeps locked, which other processes of the same user respect. A probed port that is claimed is probed again,
/// and <see cref="Dispose"/> gives the port back.
/// </para>
/// </remarks>
internal sealed class ScriptedSshServer : IDisposable
{
	private const string SERVER_BANNER = "SSH-2.0-NetTillerScriptedDevice";

	private const string HOST_KEY_ALGORITHM = "ecdsa-sha2-nistp256";

	private const string HOST_KEY_CURVE = "nistp256";

	private const int PORT_ATTEMPTS = 5;

	// A probe that keeps offering ports that servers hold is given up after this many offers (the operating system does not hand out a port that a listener holds, so this takes a probe that is not the system's).
	private const int MAX_PROBES = 20;

	// FxSsh refuses one channel-data packet of more than about 32 KB (SendData throws ArgumentOutOfRangeException; 15 KB works, 34 KB fails), so a large output is sent in
	// several packets. The size stays well below the limit; SSH itself makes no difference between one packet and several.
	private const int MAX_DATA_PACKET_BYTES = 16 * 1024;

	private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(5);

	// A client that finished ends its session on the next read of the session thread; Dispose lets it do that before it stops the server. A session whose client is still connected delays the stop by this long.
	private static readonly TimeSpan _sessionDrainTimeout = TimeSpan.FromSeconds(3);

	// FxSsh ends a session in two steps (it drops its socket, then raises Disconnected). A pump that fails in between is judged after the second step, up to this long.
	private static readonly TimeSpan _sessionEndGrace = TimeSpan.FromSeconds(2);

	// A pump that is blocked in a callback of a test (a stalled line) cannot be cancelled; Dispose waits this long for the pumps to end before it gives up on them.
	private static readonly TimeSpan _pumpJoinTimeout = TimeSpan.FromSeconds(1);

	// NETTILLER_IT_TRACE=<file> appends every line the client typed and every chunk the device printed, with a time stamp, to that file (test output capture hides the console).
	private static readonly Lock _traceLock = new();

	private static readonly string? _tracePath = Environment.GetEnvironmentVariable("NETTILLER_IT_TRACE");

	// The ports that servers of this process listen on or are being started on, each with the locked file that keeps other processes off it. Two FxSsh servers offered the same port would both start and share it without an error (measured on Linux).
	private static readonly ConcurrentDictionary<int, FileStream?> _claimedPorts = new();

	private static readonly Lazy<string> _hostKeyPem = new(static () => KeyGenerator.GenerateECDsaKeyPem(HOST_KEY_CURVE));

	private static readonly Lazy<string> _fingerprint = new(static () =>
	{
		EcdsaKey key = new(HOST_KEY_CURVE, _hostKeyPem.Value);
		return Convert.ToBase64String(SHA256.HashData(key.CreateKeyAndCertificatesData())).TrimEnd('=');
	});

	private readonly Func<ScriptedDevice>? _deviceFactory;

	private readonly Func<ManualTimeProvider, IDeviceTransport>? _transportFactory;

	private readonly ScriptedServerOptions _options;

	private readonly CancellationTokenSource _shutdown = new();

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

	private readonly ConcurrentDictionary<Session, byte> _sessions = new();

	private readonly SshServer _server;

	private int _activeSessions;

	private int _acceptedSessions;

	private int _lostConnections;

	private int _disposed;

	private volatile ReceivedLog? _received;

	/// <summary>Initializes a new instance of the <see cref="ScriptedSshServer"/> class and starts listening on a free loopback port.</summary>
	/// <param name="deviceFactory">Creates the simulated device of each new shell.</param>
	/// <param name="options">The behaviour switches; <see langword="null"/> for the defaults.</param>
	/// <exception cref="SocketException">The server could not bind a port in five attempts (see the remarks of the class).</exception>
	public ScriptedSshServer(Func<ScriptedDevice> deviceFactory, ScriptedServerOptions? options = null)
		: this(deviceFactory, options, ProbeLoopbackPort)
	{
	}

	internal ScriptedSshServer(Func<ScriptedDevice> deviceFactory, ScriptedServerOptions? options, Func<int> portProbe)
		: this(deviceFactory, null, options, portProbe)
	{
	}

	private ScriptedSshServer(Func<ScriptedDevice>? deviceFactory, Func<ManualTimeProvider, IDeviceTransport>? transportFactory, ScriptedServerOptions? options, Func<int> portProbe)
	{
		if (transportFactory is null)
		{
			ArgumentNullException.ThrowIfNull(deviceFactory);
		}

		ArgumentNullException.ThrowIfNull(portProbe);

		_deviceFactory = deviceFactory;
		_transportFactory = transportFactory;
		_options = options ?? new ScriptedServerOptions();
		(_server, Port) = StartOnAFreePort(portProbe, CreateServer);
		Created?.Invoke(this);
	}

	/// <summary>Starts a server whose shells are played by the transports a factory makes, in place of the simulated devices, and listens on a free loopback port.</summary>
	/// <param name="transportFactory">Makes the transport of each new shell, on the fake clock that the pump of the shell advances. <see cref="Devices"/> stays empty.</param>
	/// <param name="options">The behaviour switches; <see langword="null"/> for the defaults.</param>
	/// <returns>The running server.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="transportFactory"/> is <see langword="null"/>.</exception>
	/// <exception cref="SocketException">The server could not bind a port in five attempts (see the remarks of the class).</exception>
	public static ScriptedSshServer Over(Func<ManualTimeProvider, IDeviceTransport> transportFactory, ScriptedServerOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(transportFactory);

		return new ScriptedSshServer(null, transportFactory, options, ProbeLoopbackPort);
	}

	/// <summary>
	/// Gets or sets a callback that observes every instance when its constructor ends (the server already listens, but nobody knows its port yet); it is <see langword="null"/> (a no-op)
	/// unless a test project installs one.
	/// </summary>
	/// <remarks>
	/// The SSH golden recorder of <c>NetTiller.Integration.Standalone.Tests</c> uses it to find the servers each test created and to call <see cref="StartRecording"/>. This type is shared with other
	/// test projects through <c>NetTiller.TestKit</c>, so the hook is a plain delegate and refers to no other type.
	/// </remarks>
	public static Action<ScriptedSshServer>? Created { get; set; }

	/// <summary>
	/// Gets or sets a callback that receives the channel of every interactive shell the server accepts and the tap that delivers its data, on the message loop of FxSsh, right after the
	/// shell started; it is <see langword="null"/> (a no-op) unless a test installs one.
	/// </summary>
	/// <remarks>
	/// For a test that must hold a thread of the connection at a known point to make the order in which the server handles the messages deterministic: a handler of the channel event
	/// <c>DataReceived</c> runs on the message loop of FxSsh, a subscriber of the tap runs on the thread that reads the socket.
	/// </remarks>
	public Action<SessionChannel, ChannelDataTap>? ShellOpened { get; set; }

	/// <summary>Gets the loopback address the server listens on.</summary>
	public static string Host => "127.0.0.1";

	/// <summary>Gets the SHA-256 fingerprint of the host key in the unpadded base64 form OpenSSH and NetTiller print (43 characters, no prefix).</summary>
	public static string HostKeyFingerprintSha256 => _fingerprint.Value;

	/// <summary>Gets the TCP port the server listens on.</summary>
	public int Port { get; }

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

	/// <summary>Gets the unexpected server-side errors (an exception raised by FxSsh or by a pump), not counting the connections that a client dropped (<see cref="LostConnections"/>). A test that does not provoke a fault may assert it is empty.</summary>
	public IReadOnlyList<string> Errors => [.. _errors];

	/// <summary>Gets how many times a client closed its TCP stream under FxSsh, which FxSsh reports as an <see cref="SshConnectionException"/> of the reason <see cref="DisconnectReason.ConnectionLost"/>; that is a client that left, not an error of the server.</summary>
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
	/// <see cref="ScriptedFaultStage.ScpDisconnect"/>) the entry is added before <c>Session.Disconnect</c> is called and stays even if that call throws (best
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

	/// <summary>Waits until no connection is open, up to <paramref name="timeout"/>.</summary>
	/// <param name="timeout">The longest wait.</param>
	/// <param name="cancellationToken">A token that aborts the wait.</param>
	/// <returns><see langword="true"/> when every connection is closed; <see langword="false"/> when some were still open at the deadline.</returns>
	public async Task<bool> WaitUntilIdleAsync(TimeSpan timeout, CancellationToken cancellationToken)
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		deadline.CancelAfter(timeout);
		try
		{
			while (ActiveSessions > 0)
			{
				await Task.Delay(TimeSpan.FromMilliseconds(50), deadline.Token);
			}

			return true;
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return ActiveSessions == 0;
		}
	}

	/// <summary>Waits until no connection is open, up to <paramref name="timeout"/>, on the calling thread: for code that cannot await (an after-test hook).</summary>
	/// <param name="timeout">The longest wait.</param>
	/// <returns><see langword="true"/> when every connection is closed; <see langword="false"/> when some were still open at the deadline.</returns>
	public bool WaitUntilIdle(TimeSpan timeout) => SpinWait.SpinUntil(() => ActiveSessions == 0, timeout);

	/// <summary>
	/// Sends an <c>SSH_MSG_DISCONNECT</c> with the given description on every connection that is open right now, the way a device that drops its management sessions does.
	/// </summary>
	/// <param name="description">The description of the disconnect message.</param>
	/// <returns>How many connections were disconnected.</returns>
	public int DisconnectAll(string description)
	{
		ArgumentNullException.ThrowIfNull(description);

		int count = 0;
		foreach (Session session in _sessions.Keys)
		{
			if (TryDisconnect(session, DisconnectReason.ByApplication, description, "on demand"))
			{
				count++;
			}
		}

		return count;
	}

	/// <summary>
	/// Starts recording what the clients send (connections, channel requests and the bytes of each channel). It records nothing that happened before the call, so call it right after
	/// the constructor, before the first client connects; a second call returns the same log.
	/// </summary>
	/// <returns>The log.</returns>
	public ReceivedLog StartRecording()
	{
		ReceivedLog log = _received ??= new ReceivedLog();
		return log;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		// A NetTiller client closes its connection and returns; the session thread of the server may not have read the last bytes of it yet (the logout), and stopping the server discards
		// what is still unread. Wait for the sessions to end first: the wait costs nothing when the clients are gone and ends as soon as the last session has ended.
		_ = WaitUntilIdle(_sessionDrainTimeout);
		_shutdown.Cancel();

		// FxSsh stops the listener and disconnects its sessions synchronously; bound it so a stuck session can never hang the test run.
		Task stop = Task.Run(_server.Stop);
		if (stop.Wait(_stopTimeout))
		{
			// The listener is closed, so the port can be handed out again. A stop that timed out keeps the port claimed: the listener may still be open.
			ReleasePort(Port);
		}

		// The pumps end on the cancellation; after this the errors of the server are final. A pump never faults (it records what fails), so the wait only ends early or times out.
		_ = Task.WaitAll([.. _pumps], _pumpJoinTimeout);
		_shutdown.Dispose();
	}

	private static string SocketFailureText(Exception exception) => exception.GetType().Name + ": " + exception.Message;

	/// <summary>Gets the file that a server locks while it holds a port, so that servers of other processes of the same user do not take the port.</summary>
	/// <param name="port">The port.</param>
	/// <returns>The path of the file; the file need not exist.</returns>
	internal static string PortClaimPath(int port) => Path.Combine(Path.GetTempPath(), "nettiller-scripted-ssh-ports-" + Environment.UserName, port.ToString(CultureInfo.InvariantCulture));

	private static int ProbeLoopbackPort()
	{
		using TcpListener probe = new(IPAddress.Loopback, 0);
		probe.Start();
		return ((IPEndPoint)probe.LocalEndpoint).Port;
	}

	private static void ReleasePort(int port)
	{
		if (_claimedPorts.TryRemove(port, out FileStream? claim))
		{
			claim?.Dispose();
		}
	}

	// Locks the claim file of a port; null when another process holds it.
	private static FileStream? TryLockClaim(int port)
	{
		string path = PortClaimPath(port);
		_ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		try
		{
			// The system unlocks the file when the process ends, however it ends; a clean release also removes it.
			return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, bufferSize: 1, FileOptions.DeleteOnClose);
		}
		catch (IOException)
		{
			return null;
		}
	}

	// Asks the probe for a port that no server holds, in this process or another, and claims it, so that no other start is offered it until the server stops or the start fails.
	private static int ClaimPort(Func<int> probe)
	{
		for (int offer = 0; offer < MAX_PROBES; offer++)
		{
			int port = probe();
			if (!_claimedPorts.TryAdd(port, null))
			{
				continue;
			}

			FileStream? claim = null;
			try
			{
				claim = TryLockClaim(port);
			}
			finally
			{
				if (claim is null)
				{
					ReleasePort(port);
				}
			}

			if (claim is not null)
			{
				_claimedPorts[port] = claim;
				return port;
			}
		}

		throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The probe offered only ports that running servers already hold, in {MAX_PROBES} offers."));
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The started server is returned to the caller, which owns it; a server that failed to start is stopped before the next attempt.")]
	private static (SshServer Server, int Port) StartOnAFreePort(Func<int> probe, Func<int, SshServer> create)
	{
		// FxSsh cannot report the port of a listener that was started on port 0 without reading a private field, so the port is chosen first (see the remarks of the class). A failed attempt costs a fresh server instance: a server whose start failed cannot be started again.
		for (int attempt = 1; ; attempt++)
		{
			int port = ClaimPort(probe);
			SshServer? candidate = null;
			bool started = false;
			try
			{
				candidate = create(port);
				candidate.Start();
				started = true;
				return (candidate, port);
			}
			catch (Exception ex) when (attempt < PORT_ATTEMPTS && ex is SocketException or IOException)
			{
				// Somebody took the port between the probe and the start: the next attempt asks the probe again.
				_ = ex;
			}
			finally
			{
				if (!started)
				{
					if (candidate is not null)
					{
						StopQuietly(candidate);
					}

					ReleasePort(port);
				}
			}
		}
	}

	private static void StopQuietly(SshServer server)
	{
		try
		{
			server.Stop();
		}
		catch (Exception ex) when (ex is SocketException or IOException or InvalidOperationException or ObjectDisposedException)
		{
			_ = ex;
		}
	}

	private SshServer CreateServer(int port)
	{
		SshServer server = new(new StartingInfo(IPAddress.Loopback, port, SERVER_BANNER));
		server.AddHostKey(HOST_KEY_ALGORITHM, _hostKeyPem.Value);
		server.ExceptionRaised += (_, exception) => OnServerException(exception);
		server.ConnectionAccepted += OnConnectionAccepted;
		return server;
	}

	private void OnServerException(Exception exception)
	{
		if (IsClientLeaving(exception))
		{
			_ = Interlocked.Increment(ref _lostConnections);
			return;
		}

		_errors.Enqueue("FxSsh: " + SocketFailureText(exception));
	}

	/// <summary>Tells whether an exception that FxSsh raised is a client that closed its TCP stream (the reason <see cref="DisconnectReason.ConnectionLost"/>), which is not a fault of the server.</summary>
	/// <param name="exception">The exception that FxSsh raised.</param>
	/// <returns><see langword="true"/> for the loss of the connection by the client; <see langword="false"/> for every other exception.</returns>
	internal static bool IsClientLeaving(Exception exception) => exception is SshConnectionException { DisconnectReason: DisconnectReason.ConnectionLost };

	private void OnConnectionAccepted(object? sender, Session session)
	{
		int position = Interlocked.Increment(ref _acceptedSessions);
		_ = Interlocked.Increment(ref _activeSessions);
		_ = _sessions.TryAdd(session, 0);
		_received?.Connected(position);
		TaskCompletionSource sessionEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
		session.Disconnected += (_, _) =>
		{
			_ = _sessions.TryRemove(session, out _);
			_ = Interlocked.Decrement(ref _activeSessions);
			_ = sessionEnded.TrySetResult();
		};

		ChannelCount channels = new();
		ScriptedFault? fault = _options.Fault is { } candidate && candidate.AppliesTo(position) ? candidate : null;
		if (fault is { Stage: ScriptedFaultStage.KeyExchange })
		{
			session.KeysExchanged += (_, _) => TryDisconnect(session, fault.Reason, fault.Text, $"{fault.Stage} on connection {position}");
		}

		session.ServiceRegistered += (_, service) =>
		{
			if (service is UserAuthService auth)
			{
				auth.UserAuth += OnUserAuth;
			}
			else if (service is ConnectionService connection)
			{
				ChannelDataTap tap = ChannelDataTap.Install(connection, message => _errors.Enqueue(message));
				connection.PtyReceived += (_, pty) =>
				{
					string request = string.Create(CultureInfo.InvariantCulture, $"{pty.Terminal} {pty.WidthChars}x{pty.HeightRows}");
					_ptyRequests.Enqueue(request);
					_received?.Request(position, pty.Channel, "pty " + request);
				};
				connection.CommandOpened += (_, args) => OnCommandOpened(session, position, fault, tap, sessionEnded.Task, channels, args);
				if (fault is { Stage: ScriptedFaultStage.Login })
				{
					_ = TryDisconnect(session, fault.Reason, fault.Text, $"{fault.Stage} on connection {position}");
				}
			}
		};
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The disconnect is best effort: the client may already be gone, and FxSsh raises whatever a closed socket raises. A failed injection shows in a test as a fault that never happened (Faults), never as an exception inside FxSsh's message loop.")]
	private bool TryDisconnect(Session session, DisconnectReason reason, string description, string what)
	{
		try
		{
			_faults.Enqueue(what);
			session.Disconnect(reason, description);
			return true;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
			return false;
		}
	}

	private void OnUserAuth(object? sender, UserAuthArgs args)
	{
		string? account = args.Username;
		if (_options.AcceptsLoginOptions && account is not null && account.IndexOf('+', StringComparison.Ordinal) is > 0 and int plus)
		{
			account = account[..plus];
		}

		bool accepted = string.Equals(args.AuthMethod, "password", StringComparison.Ordinal)
			&& account is not null
			&& _options.Accounts.TryGetValue(account, out string? password)
			&& string.Equals(password, args.Password, StringComparison.Ordinal);
		args.Result = accepted;
		if (accepted)
		{
			_logins.Enqueue(account!);
			_loginNames.Enqueue(args.Username!);
		}
	}

	private void OnCommandOpened(Session session, int position, ScriptedFault? fault, ChannelDataTap tap, Task sessionEnded, ChannelCount channels, CommandRequestedArgs args)
	{
		// Passive: every request is recorded, a refused one (SCP) included, and the bytes of the channel are recorded beside the pump, which is not touched. The bytes are taken from the
		// tap, which sees them when the session reads them from the socket; the DataReceived event of FxSsh would lose the last line of a client that disconnects right after it.
		if (_received is { } received)
		{
			received.Request(position, args.Channel, args.CommandText is null ? args.ShellType : args.ShellType + " " + args.CommandText);
			tap.Subscribe(args.Channel.ServerChannelId, data => received.Data(position, args.Channel, data.Span));
		}

		// A device that accepts a number of channels per connection refuses the request of a further one, whatever it asks for.
		if (_options.MaxChannelsPerConnection is { } limit)
		{
			if (!channels.TryOpen(limit))
			{
				_refusedChannels.Enqueue($"{args.ShellType} on connection {position}");
				args.Agreed = false;

				// FxSsh answers the request with a failure once this handler returns. The SSH library of the client does not look at the answer to an exec request, so the device ends the
				// channel as well, the way a device that cannot serve a request does; the client then sees a channel that ended before anything was said.
				args.Channel.SendEof();
				args.Channel.SendClose(1);
				return;
			}

			args.Channel.CloseReceived += (_, _) => channels.Close();
		}

		// Only an interactive shell is served: SCP (an exec request) is refused, unless a fault plays an SCP server that fails.
		if (!string.Equals(args.ShellType, "shell", StringComparison.Ordinal))
		{
			args.Agreed = false;
			if (fault is { Stage: ScriptedFaultStage.ScpErrorLine })
			{
				args.Agreed = true;
				_faults.Enqueue($"{fault.Stage} on connection {position}");

				// The protocol: a status byte (1 is a warning, 2 is fatal) and a line of text. SSH.NET reads it as the answer to whichever step it is in.
				args.Channel.SendData(Encoding.UTF8.GetBytes("\u0002" + fault.Text + "\n"));
				args.Channel.SendEof();
				args.Channel.SendClose(1);
			}
			else if (fault is { Stage: ScriptedFaultStage.ScpDisconnect })
			{
				_ = TryDisconnect(session, fault.Reason, fault.Text, $"{fault.Stage} on connection {position}");
			}

			return;
		}

		args.Agreed = true;
		Func<ManualTimeProvider, IDeviceTransport> attach = _transportFactory ?? AttachDevice();
		Func<string, bool> faultOnLine = line =>
			fault is { Stage: ScriptedFaultStage.ShellLine } && (fault.LinePrefix is null || line.StartsWith(fault.LinePrefix, StringComparison.Ordinal))
			&& TryDisconnect(session, fault.Reason, fault.Text, $"{fault.Stage} on connection {position}");
		Shell shell = new(args.Channel, tap, sessionEnded, attach, _options, _errors.Enqueue, _stalledLines.Enqueue, _mismatches.Enqueue, faultOnLine, _shutdown.Token);
		_pumps.Enqueue(shell.Start());
		ShellOpened?.Invoke(args.Channel, tap);
	}

	// Makes the simulated device of a new shell and remembers it, before the shell starts, so that a test that reads Devices as soon as the shell opened finds it.
	private Func<ManualTimeProvider, IDeviceTransport> AttachDevice()
	{
		ScriptedDevice device = _deviceFactory!();
		_devices.Enqueue(device);
		return device.Attach;
	}

	/// <summary>The channels one connection carries now, for <see cref="ScriptedServerOptions.MaxChannelsPerConnection"/>.</summary>
	private sealed class ChannelCount
	{
		private readonly Lock _gate = new();

		private int _open;

		internal bool TryOpen(int limit)
		{
			lock (_gate)
			{
				if (_open >= limit)
				{
					return false;
				}

				_open++;
				return true;
			}
		}

		internal void Close()
		{
			lock (_gate)
			{
				if (_open > 0)
				{
					_open--;
				}
			}
		}
	}

	/// <summary>
	/// What the clients of one server sent, recorded passively (see <see cref="StartRecording"/>): the connections, the requests of each channel (pseudo-terminal, shell, exec) and the raw
	/// bytes each channel received.
	/// </summary>
	/// <remarks>
	/// The log keeps bytes, not decoded text, and no packet boundaries: the bytes of a channel are the concatenation of its channel-data packets, so a reader that decodes the whole
	/// stream once gets the same text however TCP and the client library cut the stream into packets. Every member is thread-safe.
	/// </remarks>
	internal sealed class ReceivedLog
	{
		private readonly Lock _gate = new();

		private readonly List<int> _connections = [];

		private readonly Dictionary<SessionChannel, ChannelEntry> _channels = [];

		private long _sequence;

		/// <summary>Takes a copy of what was recorded so far, in a stable order.</summary>
		/// <returns>The connections in the order they were accepted and the channels ordered by connection, then by the channel number the client chose, then by first appearance.</returns>
		public ReceivedSnapshot Snapshot()
		{
			lock (_gate)
			{
				return new ReceivedSnapshot(
					[.. _connections],
					[.. _channels.Values
						.OrderBy(static entry => entry.Connection)
						.ThenBy(static entry => entry.ClientChannelId)
						.ThenBy(static entry => entry.Sequence)
						.Select(static entry => entry.ToChannel())]);
			}
		}

		internal void Connected(int connection)
		{
			lock (_gate)
			{
				_connections.Add(connection);
			}
		}

		internal void Request(int connection, SessionChannel channel, string request)
		{
			lock (_gate)
			{
				Entry(connection, channel).Requests.Add(request);
			}
		}

		internal void Data(int connection, SessionChannel channel, ReadOnlySpan<byte> data)
		{
			lock (_gate)
			{
				Entry(connection, channel).Data.AddRange(data);
			}
		}

		private ChannelEntry Entry(int connection, SessionChannel channel)
		{
			if (!_channels.TryGetValue(channel, out ChannelEntry? entry))
			{
				_channels[channel] = entry = new ChannelEntry(connection, channel.ClientChannelId, ++_sequence);
			}

			return entry;
		}

		private sealed class ChannelEntry(int connection, uint clientChannelId, long sequence)
		{
			internal int Connection { get; } = connection;

			internal uint ClientChannelId { get; } = clientChannelId;

			internal long Sequence { get; } = sequence;

			internal List<string> Requests { get; } = [];

			internal List<byte> Data { get; } = [];

			internal ReceivedChannel ToChannel() => new(Connection, [.. Requests], Data.ToArray());
		}
	}

	/// <summary>A copy of a <see cref="ReceivedLog"/>.</summary>
	/// <param name="Connections">The positions of the connections the server accepted (1-based, in accept order).</param>
	/// <param name="Channels">The channels the clients opened.</param>
	internal sealed record ReceivedSnapshot(IReadOnlyList<int> Connections, IReadOnlyList<ReceivedChannel> Channels);

	/// <summary>One channel a client opened, as the server saw it.</summary>
	/// <param name="Connection">The position of the connection that carries the channel.</param>
	/// <param name="Requests">The requests in arrival order: <c>pty &lt;terminal&gt; &lt;columns&gt;x&lt;rows&gt;</c>, <c>shell</c>, <c>exec &lt;command line&gt;</c>.</param>
	/// <param name="Data">The bytes the client sent on the channel (channel data only), in order.</param>
	internal sealed record ReceivedChannel(int Connection, IReadOnlyList<string> Requests, ReadOnlyMemory<byte> Data);

	/// <summary>
	/// The pump of one shell: client bytes to lines to the simulator, and the simulator's output back to the client.
	/// </summary>
	private sealed class Shell
	{
		private readonly SessionChannel _channel;

		private readonly ChannelDataTap _tap;

		private readonly Task _sessionEnded;

		private readonly Func<ManualTimeProvider, IDeviceTransport> _attach;

		private readonly ScriptedServerOptions _options;

		private readonly CancellationToken _shutdown;

		private readonly Action<string> _report;

		private readonly Action<string> _stalled;

		private readonly Action<string> _mismatched;

		private readonly Func<string, bool> _faultOnLine;

		private readonly Channel<string> _inbox = System.Threading.Channels.Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });

		private readonly StringBuilder _typed = new();

		// Set when the client closed the channel or its session ended (NetTiller closes the connection client first and sends no channel close): whatever the pump still has to say (the echo
		// of the logout it processes last) has nobody to hear it.
		private volatile bool _clientClosed;

		internal Shell(SessionChannel channel, ChannelDataTap tap, Task sessionEnded, Func<ManualTimeProvider, IDeviceTransport> attach, ScriptedServerOptions options, Action<string> report, Action<string> stalled, Action<string> mismatched, Func<string, bool> faultOnLine, CancellationToken shutdown)
		{
			_stalled = stalled;
			_mismatched = mismatched;
			_faultOnLine = faultOnLine;
			_channel = channel;
			_tap = tap;
			_sessionEnded = sessionEnded;
			_attach = attach;
			_options = options;
			_shutdown = shutdown;
			_report = report;
		}

		internal Task Start()
		{
			_tap.Subscribe(_channel.ServerChannelId, OnData);
			_channel.CloseReceived += (_, _) =>
			{
				_clientClosed = true;
				_ = _inbox.Writer.TryComplete();

				// A server answers the close of the client with its own (RFC 4254 section 5.3); FxSsh does not, and SSH.NET then waits for its ChannelCloseTimeout (one second).
				TryClose();
			};
			_channel.EofReceived += (_, _) => _ = _inbox.Writer.TryComplete();
			_ = _sessionEnded.ContinueWith(static (_, state) => ((Shell)state!).OnSessionEnded(), this, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
			return Task.Run(RunAsync, CancellationToken.None);
		}

		private void OnSessionEnded()
		{
			_clientClosed = true;
			_ = _inbox.Writer.TryComplete();
		}

		private void OnData(ReadOnlyMemory<byte> data)
		{
			// SSH may split or coalesce writes: collect until a line terminator (a lone CR is what a terminal sends for Enter).
			_ = _typed.Append(Encoding.UTF8.GetString(data.Span));
			string text = _typed.ToString().Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
			int last = text.LastIndexOf('\n');
			if (last < 0)
			{
				_ = _typed.Clear().Append(text);
				return;
			}

			_ = _typed.Clear().Append(text, last + 1, text.Length - last - 1);
			foreach (string line in text[..last].Split('\n'))
			{
				Trace("<< " + line);
				_ = _inbox.Writer.TryWrite(line + "\n");
			}
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The pump is a background task: whatever fails is recorded on the server (tests can assert it is empty) and ends the shell instead of becoming an unobserved task exception.")]
		private async Task RunAsync()
		{
			try
			{
				ManualTimeProvider time = new();
				IDeviceTransport transport = _attach(time);
				await PumpAsync(transport);

				await foreach (string line in _inbox.Reader.ReadAllAsync(_shutdown))
				{
					// A fault that strikes on a line ends the connection instead of answering it.
					if (_faultOnLine(line))
					{
						return;
					}

					if (_options.Stall?.Invoke(line) == true)
					{
						_stalled(line.TrimEnd('\n'));
						if (_options.EchoStalledLines)
						{
							_channel.SendData(Encoding.UTF8.GetBytes(line.TrimEnd('\n') + "\r\n"));
						}

						continue;
					}

					try
					{
						await transport.WriteAsync(line, _shutdown);
					}
					catch (ReplayMismatchException mismatch)
					{
						// A replayed device that does not expect the line: the diff stays at the server, the channel ends, and nothing of the diff reaches the client.
						_mismatched(mismatch.Message);
						TryClose();
						return;
					}

					await PumpAsync(transport);
					if (!transport.IsAlive)
					{
						break;
					}
				}

				if (!transport.IsAlive)
				{
					await CloseChannelAsync();
				}
			}
			catch (OperationCanceledException)
			{
				// The server is shutting down.
			}
			catch (Exception ex)
			{
				// A pump that fails because the client already left is not a failure of the server.
				if (!await ClientLeftAsync().ConfigureAwait(false))
				{
					_report("Shell pump failed: " + SocketFailureText(ex));
				}

				TryClose();
			}
		}

		private async Task<bool> ClientLeftAsync()
		{
			if (_clientClosed)
			{
				return true;
			}

			// FxSsh drops the socket of a session before it raises Disconnected, so a pump that fails in between is judged when the session has ended.
			try
			{
				await _sessionEnded.WaitAsync(_sessionEndGrace, _shutdown).ConfigureAwait(false);
				return true;
			}
			catch (TimeoutException)
			{
				return false;
			}
			catch (OperationCanceledException)
			{
				// The server is shutting down.
				return true;
			}
		}

		private async Task PumpAsync(IDeviceTransport transport)
		{
			while (true)
			{
				string text = transport.ReadAvailable();
				if (text.Length > 0)
				{
					Trace(">> " + text);
					SendInPackets(Encoding.UTF8.GetBytes(text));
					continue;
				}

				// Nothing readable: let the fake clock run up to the next scheduled chunk (a delayed response), if there is one in the window.
				if (transport.IsAlive && await transport.WaitForDataAsync(_options.DelayedOutputWindow, _shutdown))
				{
					continue;
				}

				return;
			}
		}

		/// <summary>Sends bytes to the client in channel-data packets no larger than <see cref="MAX_DATA_PACKET_BYTES"/>, in order.</summary>
		private void SendInPackets(byte[] data)
		{
			for (int offset = 0; offset < data.Length && !_clientClosed; offset += MAX_DATA_PACKET_BYTES)
			{
				_channel.SendData(data.AsSpan(offset, Math.Min(MAX_DATA_PACKET_BYTES, data.Length - offset)).ToArray());
			}
		}

		private async Task CloseChannelAsync()
		{
			// A real device needs a moment between echoing "exit" and closing the channel. Closing in the same instant is the dispose-deadlock scenario.
			if (_options.CloseDelay > TimeSpan.Zero)
			{
				await Task.Delay(_options.CloseDelay, _shutdown);
			}

			TryClose();
		}

		private static void Trace(string message)
		{
			if (!string.IsNullOrWhiteSpace(_tracePath))
			{
				string text = message.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
				lock (_traceLock)
				{
					File.AppendAllText(_tracePath, string.Create(CultureInfo.InvariantCulture, $"[{DateTime.UtcNow:HH:mm:ss.fff}] {text}{Environment.NewLine}"));
				}
			}
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Closing a channel that the client (or the server) already closed can fail in FxSsh in ways that carry no information; the close is best effort and must never raise into FxSsh's message loop.")]
		private void TryClose()
		{
			try
			{
				_channel.SendEof();
				_channel.SendClose(0);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				// The channel is already closed, or the client already went away.
				_ = ex;
			}
		}
	}
}
