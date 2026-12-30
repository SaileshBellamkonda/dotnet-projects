// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Threading.Channels;

using FxSsh;
using FxSsh.Services;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// An in-process SSH server on the loopback interface that the hermetic scenarios drive: password and public-key login, an interactive shell with a few scripted commands, exec commands,
/// <c>direct-tcpip</c> forwarding, and the server's own keep-alive probes.
/// </summary>
/// <remarks>
/// <para>
/// The shell and exec commands are chosen by what the client types, so one server serves every scenario: <c>numbered N</c> prints N numbered lines, <c>utf8split</c> prints a multi-byte text one byte
/// per packet, <c>silent S</c> prints nothing for S seconds, <c>flood N</c> prints N bytes without waiting for the reader, <c>exit</c> ends the shell at once (the instant the client's disposal races
/// with). For exec: <c>echo TEXT</c>, <c>cat</c> (echoes the input until its end), <c>exit N</c>, <c>flood N</c> and <c>hold</c> (never ends).
/// </para>
/// <para>
/// What it cannot do is stated where a scenario needs it: it has no extended data (no standard error), no keyboard-interactive login, no server-side session limit, and its keep-alive probes are
/// global requests, not channel requests, so the Docker tier proves the channel-level answers.
/// </para>
/// </remarks>
internal sealed partial class CarrierServer : IDisposable
{
	/// <summary>The loopback address the server listens on.</summary>
	internal const string HOST = "127.0.0.1";

	// FxSsh refuses one channel-data packet of more than about 32 KB, so a large output is sent in several packets.
	private const int MAX_DATA_PACKET_BYTES = 16 * 1024;

	private const string PROMPT = "lab$ ";

	private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(5);

	private static readonly TimeSpan _replyMargin = TimeSpan.FromMilliseconds(50);

	private readonly CarrierServerOptions _options;

	private readonly SshServer _server;

	private readonly CancellationTokenSource _shutdown = new();

	private readonly ConcurrentDictionary<Session, byte> _sessions = new();

	private readonly ConcurrentQueue<string> _authAttempts = new();

	private readonly ConcurrentQueue<string> _logins = new();

	private readonly ConcurrentQueue<string> _execRequests = new();

	private readonly ConcurrentQueue<string> _forwardRequests = new();

	private readonly ConcurrentQueue<string> _ptyRequests = new();

	private readonly ConcurrentQueue<string> _errors = new();

	private readonly ConcurrentQueue<string> _refusedChannels = new();

	private ShellPeer? _shell;

	private int _channelRequests;

	private int _silentExecChannels;

	private int _accepted;

	private int _active;

	private int _shells;

	private int _disposed;

	/// <summary>Initializes a new instance of the <see cref="CarrierServer"/> class and starts listening on a free port.</summary>
	/// <param name="options">What the server accepts; <see langword="null"/> for the defaults.</param>
	internal CarrierServer(CarrierServerOptions? options = null)
	{
		_options = options ?? new CarrierServerOptions();
		(_server, Port) = Start();
	}

	/// <summary>Gets the port the server listens on.</summary>
	/// <value>An ephemeral port.</value>
	internal int Port { get; }

	/// <summary>Gets the fingerprint of the host key the server presents.</summary>
	/// <value>Unpadded base64 SHA-256, as a pin is written.</value>
	internal string FingerprintSha256 => _options.HostKey.FingerprintSha256;

	/// <summary>Gets the number of TCP connections the server accepted.</summary>
	/// <value>A count.</value>
	internal int AcceptedConnections => Volatile.Read(ref _accepted);

	/// <summary>Gets the number of sessions that are connected now.</summary>
	/// <value>A count.</value>
	internal int ActiveSessions => Volatile.Read(ref _active);

	/// <summary>Gets the number of interactive shells the server served.</summary>
	/// <value>A count.</value>
	internal int ShellsOpened => Volatile.Read(ref _shells);

	/// <summary>Gets the number of channel requests that reached the server: shells, commands (also those it refuses) and forwarded connections.</summary>
	/// <value>A count that only grows.</value>
	internal int ChannelRequests => Volatile.Read(ref _channelRequests);

	/// <summary>Gets the number of exec channels that <see cref="CarrierServerOptions.RefuseExecAndStaySilent"/> refused and the client has not closed yet.</summary>
	/// <value>A count.</value>
	internal int SilentExecChannels => Volatile.Read(ref _silentExecChannels);

	/// <summary>Gets the controllable end of the raw interactive shell (see <see cref="CarrierServerOptions.RawShell"/>).</summary>
	/// <value>The shell of the first client that opened one, or <see langword="null"/> before a shell was opened or when the shell is not raw.</value>
	internal ShellPeer? Shell => Volatile.Read(ref _shell);

	/// <summary>Gets every authentication attempt as <c>method:user:accepted</c>.</summary>
	/// <value>The attempts in arrival order.</value>
	internal IReadOnlyList<string> AuthAttempts => [.. _authAttempts];

	/// <summary>Gets the users that logged in with a password or a key.</summary>
	/// <value>One entry per accepted attempt.</value>
	internal IReadOnlyList<string> Logins => [.. _logins];

	/// <summary>Gets the commands of the exec requests.</summary>
	/// <value>The command texts.</value>
	internal IReadOnlyList<string> ExecRequests => [.. _execRequests];

	/// <summary>Gets the targets of the <c>direct-tcpip</c> requests as <c>host:port</c>.</summary>
	/// <value>The targets in arrival order.</value>
	internal IReadOnlyList<string> ForwardRequests => [.. _forwardRequests];

	/// <summary>Gets the pseudo-terminal requests as <c>terminal columnsxrows</c>.</summary>
	/// <value>The requests.</value>
	internal IReadOnlyList<string> PtyRequests => [.. _ptyRequests];

	/// <summary>Gets what went wrong inside the server library.</summary>
	/// <value>The failures, as type and message.</value>
	internal IReadOnlyList<string> Errors => [.. _errors];

	/// <summary>Gets the channel requests refused because the connection already carried <see cref="CarrierServerOptions.MaxChannelsPerConnection"/> channels (<c>exec</c> or <c>shell</c>), in order.</summary>
	/// <value>The kinds of the refused requests.</value>
	internal IReadOnlyList<string> RefusedChannels => [.. _refusedChannels];

	/// <summary>Disconnects every session at once.</summary>
	/// <returns>The number of sessions that were asked to disconnect.</returns>
	internal int DisconnectAll()
	{
		int count = 0;
		foreach (Session session in _sessions.Keys)
		{
			if (TryDisconnect(session))
			{
				count++;
			}
		}

		return count;
	}

	/// <summary>Waits until no session is connected.</summary>
	/// <param name="timeout">The longest time to wait.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns><see langword="true"/> when every session ended in time.</returns>
	internal async Task<bool> WaitForNoSessionsAsync(TimeSpan timeout, CancellationToken cancellationToken)
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		deadline.CancelAfter(timeout);
		try
		{
			while (ActiveSessions > 0)
			{
				await Task.Delay(TimeSpan.FromMilliseconds(20), deadline.Token);
			}

			return true;
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return ActiveSessions == 0;
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		_shutdown.Cancel();
		Volatile.Read(ref _shell)?.ResumeReading();

		// FxSsh stops the listener and disconnects its sessions synchronously; bound it so a stuck session can never hang the test run.
		Task stop = Task.Run(_server.Stop);
		_ = stop.Wait(_stopTimeout);
		_shutdown.Dispose();
	}

	private static int? TryReadBoundPort(SshServer server)
	{
		// FxSsh does not expose the endpoint it listens on when it is told to bind port 0; the listener is a private field.
		foreach (FieldInfo field in typeof(SshServer).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
		{
			if (field.FieldType == typeof(TcpListener) && field.GetValue(server) is TcpListener { LocalEndpoint: IPEndPoint endpoint })
			{
				return endpoint.Port;
			}
		}

		return null;
	}

	private static bool TryDisconnect(Session session)
	{
		try
		{
			session.Disconnect(DisconnectReason.ByApplication, "closed by the test server");
			return true;
		}
		catch (Exception ex) when (ex is ObjectDisposedException or IOException or SocketException or InvalidOperationException or SshConnectionException)
		{
			_ = ex;
			return false;
		}
	}

	private static void TrySend(SessionChannel channel, ReadOnlyMemory<byte> data)
	{
		try
		{
			channel.SendData(data);
		}
		catch (Exception ex) when (ex is ObjectDisposedException or IOException or SocketException or InvalidOperationException or SshConnectionException)
		{
			// The client is gone: nothing to tell it.
			_ = ex;
		}
	}

	private static void TrySend(SessionChannel channel, string text) => TrySend(channel, Encoding.UTF8.GetBytes(text));

	private static void TryClose(SessionChannel channel, uint exitStatus)
	{
		try
		{
			channel.SendEof();
			channel.SendClose(exitStatus);
		}
		catch (Exception ex) when (ex is ObjectDisposedException or IOException or SocketException or InvalidOperationException or SshConnectionException)
		{
			_ = ex;
		}
	}

	// FxSsh answers a request when its handler returns, and a channel that was closed cannot be answered any more (RFC 4254 section 5.3): the client would end the connection. So a channel that the
	// handler of a request ends is closed a moment after it returned.
	private static void CloseAfterTheReply(SessionChannel channel, uint exitStatus) =>
		_ = Task.Delay(_replyMargin).ContinueWith(_ => TryClose(channel, exitStatus), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);

	private (SshServer Server, int Port) Start()
	{
		SshServer server = new(new StartingInfo(IPAddress.Loopback, 0, "SSH-2.0-NetTillerCarrierServer"));
		server.AddHostKey(HostKeyMaterial.Algorithm, _options.HostKey.Pem);
		server.ExceptionRaised += (_, exception) => _errors.Enqueue(exception.GetType().Name + ": " + exception.Message);
		server.ConnectionAccepted += OnConnectionAccepted;
		server.Start();
		return TryReadBoundPort(server) is int port
			? (server, port)
			: throw new InvalidOperationException("The port the in-process server is bound to cannot be read from this version of the server library.");
	}

	private void OnConnectionAccepted(object? sender, Session session)
	{
		_ = Interlocked.Increment(ref _accepted);
		_ = Interlocked.Increment(ref _active);
		_ = _sessions.TryAdd(session, 0);
		TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
		session.Disconnected += (_, _) =>
		{
			_ = ended.TrySetResult();
			_ = _sessions.TryRemove(session, out _);
			_ = Interlocked.Decrement(ref _active);
		};

		ChannelCount channels = new();
		session.ServiceRegistered += (_, service) =>
		{
			if (service is UserAuthService auth)
			{
				auth.UserAuth += OnUserAuth;
			}
			else if (service is ConnectionService connection)
			{
				connection.PtyReceived += (_, pty) => _ptyRequests.Enqueue(string.Create(CultureInfo.InvariantCulture, $"{pty.Terminal} {pty.WidthChars}x{pty.HeightRows}"));
				connection.CommandOpened += (_, args) => OnCommandOpened(channels, args);
				connection.TcpForwardRequest += (_, args) => OnForwardRequested(args, ended.Task);
				if (_options.KeepaliveIdle is { } idle)
				{
					session.ConfigureKeepalive(idle);
				}
			}
		};
	}

	private void OnUserAuth(object? sender, UserAuthArgs args)
	{
		bool accepted = args.Username is not null && args.AuthMethod switch
		{
			"password" => _options.Accounts.TryGetValue(args.Username, out string? password) && string.Equals(password, args.Password, StringComparison.Ordinal),
			"publickey" => _options.AuthorizedKeys.TryGetValue(args.Username, out List<byte[]>? keys) && keys.Exists(key => key.AsSpan().SequenceEqual(args.Key)),
			_ => false,
		};
		args.Result = accepted;
		_authAttempts.Enqueue(string.Create(CultureInfo.InvariantCulture, $"{args.AuthMethod}:{args.Username}:{accepted}"));
		if (accepted)
		{
			_logins.Enqueue(args.Username!);
		}
	}

	private void OnCommandOpened(ChannelCount channels, CommandRequestedArgs args)
	{
		_ = Interlocked.Increment(ref _channelRequests);
		if (_options.MaxChannelsPerConnection is { } limit)
		{
			if (!channels.TryOpen(limit))
			{
				// FxSsh answers the request with a failure once this handler returns. The transport does not judge the answer to an exec request, so the device ends the channel as well, the way a
				// device that cannot serve a request does.
				_refusedChannels.Enqueue(args.ShellType);
				args.Agreed = false;
				CloseAfterTheReply(args.Channel, 1);
				return;
			}

			args.Channel.CloseReceived += (_, _) => channels.Close();
		}

		switch (args.ShellType)
		{
			case "shell":
				args.Agreed = true;
				_ = Interlocked.Increment(ref _shells);
				StartShell(args.Channel);
				break;
			case "exec" when args.CommandText is not null && _options.RefuseExecAndStaySilent:
				// FxSsh answers the refused request with a channel failure and nothing else. The SSH library of the client does not look at the answer, so the channel looks like a command that is still starting.
				args.Agreed = false;
				_execRequests.Enqueue(args.CommandText);
				_ = Interlocked.Increment(ref _silentExecChannels);
				args.Channel.CloseReceived += (_, _) => Interlocked.Decrement(ref _silentExecChannels);
				break;
			case "exec" when args.CommandText is not null:
				args.Agreed = true;
				_execRequests.Enqueue(args.CommandText);
				StartExec(args.Channel, args.CommandText);
				break;
			default:
				args.Agreed = false;
				break;
		}
	}

	private void StartExec(SessionChannel channel, string command)
	{
		if (_options.ExecHandler is { } handler && handler(channel, command, _shutdown.Token))
		{
			return;
		}

		string[] words = command.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
		switch (words.Length > 0 ? words[0] : string.Empty)
		{
			case "echo":
				TrySend(channel, (words.Length > 1 ? words[1] : string.Empty) + "\n");
				CloseAfterTheReply(channel, 0);
				break;
			case "exit" when words.Length == 2:
				CloseAfterTheReply(channel, uint.Parse(words[1], CultureInfo.InvariantCulture));
				break;
			case "cat":
				channel.DataReceived += (_, data) => TrySend(channel, data.ToArray());
				channel.EofReceived += (_, _) => TryClose(channel, 0);
				break;
			case "flood" when words.Length == 2:
				_ = Task.Run(() => Flood(channel, long.Parse(words[1], CultureInfo.InvariantCulture), (byte)'z', closeAfterwards: true), _shutdown.Token);
				break;
			case "hold":
				TrySend(channel, "started\n");
				break;
			default:
				TrySend(channel, "unknown command\n");
				CloseAfterTheReply(channel, 127);
				break;
		}
	}
}
