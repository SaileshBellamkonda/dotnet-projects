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
internal sealed class CarrierServer : IDisposable
{
	/// <summary>The loopback address the server listens on.</summary>
	internal const string HOST = "127.0.0.1";

	// FxSsh refuses one channel-data packet of more than about 32 KB, so a large output is sent in several packets.
	private const int MAX_DATA_PACKET_BYTES = 16 * 1024;

	private const string PROMPT = "lab$ ";

	private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(5);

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
		session.Disconnected += (_, _) =>
		{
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
				connection.TcpForwardRequest += (_, args) => OnForwardRequested(args);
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
				// FxSsh answers the request with a failure once this handler returns. The SSH library of the client does not look at the answer to an exec request, so the device ends the
				// channel as well, the way a device that cannot serve a request does.
				_refusedChannels.Enqueue(args.ShellType);
				args.Agreed = false;
				TryClose(args.Channel, 1);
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

	private void StartShell(SessionChannel channel)
	{
		if (_options.RawShell)
		{
			ShellPeer peer = new(channel);
			Volatile.Write(ref _shell, peer);
			channel.DataReceived += (_, data) => peer.OnData(data);
			return;
		}

		StringBuilder line = new();
		channel.DataReceived += (_, data) =>
		{
			foreach (byte b in data.Span)
			{
				if (b is (byte)'\n' or (byte)'\r')
				{
					if (line.Length > 0)
					{
						string command = line.ToString();
						line.Clear();
						RunShellCommand(channel, command);
					}
				}
				else
				{
					_ = line.Append((char)b);
				}
			}
		};

		TrySend(channel, _options.ShellBanner + PROMPT);
	}

	private void RunShellCommand(SessionChannel channel, string command)
	{
		string[] words = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		switch (words[0])
		{
			case "exit":
				// The instant the client's disposal races with: no pause between the line and the close.
				TryClose(channel, 0);
				break;
			case "numbered" when words.Length == 2:
				_ = Task.Run(() => SendNumbered(channel, int.Parse(words[1], CultureInfo.InvariantCulture)), _shutdown.Token);
				break;
			case "utf8split":
				_ = Task.Run(() => SendSplitUtf8(channel), _shutdown.Token);
				break;
			case "silent" when words.Length == 2:
				_ = Task.Run(() => SendAfterSilence(channel, int.Parse(words[1], CultureInfo.InvariantCulture)), _shutdown.Token);
				break;
			case "flood" when words.Length == 2:
				_ = Task.Run(() => Flood(channel, long.Parse(words[1], CultureInfo.InvariantCulture), (byte)'y', closeAfterwards: false), _shutdown.Token);
				break;
			default:
				TrySend(channel, command + "\r\n" + PROMPT);
				break;
		}
	}

	private static void SendNumbered(SessionChannel channel, int count)
	{
		StringBuilder batch = new();
		for (int i = 1; i <= count; i++)
		{
			_ = batch.Append(CultureInfo.InvariantCulture, $"line {i:D7}\r\n");
			if (batch.Length >= MAX_DATA_PACKET_BYTES - 64 || i == count)
			{
				TrySend(channel, batch.ToString());
				_ = batch.Clear();
			}
		}

		TrySend(channel, "numbered done\r\n" + PROMPT);
	}

	private static void SendSplitUtf8(SessionChannel channel)
	{
		// One byte per packet: a two-byte, a three-byte and a four-byte character each cross a packet boundary.
		foreach (byte b in Encoding.UTF8.GetBytes("café € \U0001F600"))
		{
			TrySend(channel, (byte[])[b]);
		}

		TrySend(channel, "\r\n" + PROMPT);
	}

	private void SendAfterSilence(SessionChannel channel, int seconds)
	{
		try
		{
			Task.Delay(TimeSpan.FromSeconds(seconds), _shutdown.Token).GetAwaiter().GetResult();
		}
		catch (OperationCanceledException)
		{
			return;
		}

		TrySend(channel, "silent done\r\n" + PROMPT);
	}

	private static void Flood(SessionChannel channel, long total, byte fill, bool closeAfterwards)
	{
		byte[] packet = new byte[MAX_DATA_PACKET_BYTES];
		Array.Fill(packet, fill);
		long remaining = total;
		while (remaining > 0)
		{
			int count = (int)Math.Min(remaining, packet.Length);
			TrySend(channel, packet.AsMemory(0, count));
			remaining -= count;
		}

		if (closeAfterwards)
		{
			TryClose(channel, 0);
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
				TryClose(channel, 0);
				break;
			case "exit" when words.Length == 2:
				TryClose(channel, uint.Parse(words[1], CultureInfo.InvariantCulture));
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
				TryClose(channel, 127);
				break;
		}
	}

	/// <summary>
	/// The raw interactive shell as a peer of the transport contract: it sends bytes to the client, ends the shell, records what the client wrote, and can stop consuming it.
	/// </summary>
	internal sealed class ShellPeer(SessionChannel channel)
	{
		private readonly object _sync = new();

		private readonly List<byte> _received = [];

		private bool _paused;

		/// <summary>Sends bytes to the client in packets the server library accepts.</summary>
		/// <param name="data">The bytes.</param>
		/// <returns><see langword="true"/> when every packet was handed to the connection; <see langword="false"/> when the client is gone, in which case the rest is dropped.</returns>
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Once the client has closed the connection the server library fails with whatever its disposed socket throws (a connection exception, a null reference); a peer that is cut off ignores it.")]
		internal bool Send(ReadOnlySpan<byte> data)
		{
			for (int offset = 0; offset < data.Length; offset += MAX_DATA_PACKET_BYTES)
			{
				try
				{
					channel.SendData(data.Slice(offset, Math.Min(MAX_DATA_PACKET_BYTES, data.Length - offset)).ToArray());
				}
				catch (Exception ex) when (ex is not OutOfMemoryException)
				{
					_ = ex;
					return false;
				}
			}

			return true;
		}

		/// <summary>Ends the shell the way a logout does: an end of file and a close with status zero.</summary>
		internal void Close() => TryClose(channel, 0);

		/// <summary>Stops consuming what the client writes: the server library stops reading the channel, so the window of the client fills.</summary>
		internal void PauseReading()
		{
			lock (_sync)
			{
				_paused = true;
			}
		}

		/// <summary>Consumes again.</summary>
		internal void ResumeReading()
		{
			lock (_sync)
			{
				_paused = false;
				Monitor.PulseAll(_sync);
			}
		}

		/// <summary>Gets what the client has written so far.</summary>
		/// <returns>The bytes, in order.</returns>
		internal byte[] ReceivedBytes()
		{
			lock (_sync)
			{
				return [.. _received];
			}
		}

		/// <summary>Records the data of the client; blocks the server library while reading is paused.</summary>
		/// <param name="data">The data.</param>
		internal void OnData(ReadOnlyMemory<byte> data)
		{
			lock (_sync)
			{
				while (_paused)
				{
					_ = Monitor.Wait(_sync);
				}

				_received.AddRange(data.Span);
			}
		}
	}

	private void OnForwardRequested(TcpRequestArgs args)
	{
		_ = Interlocked.Increment(ref _channelRequests);
		_forwardRequests.Enqueue(string.Create(CultureInfo.InvariantCulture, $"{args.Host}:{args.Port}"));
		SessionChannel channel = args.Channel;
		if (!_options.ForwardAllowed(args.Host, args.Port))
		{
			TryClose(channel, 1);
			return;
		}

		// The handlers are attached before this method returns: the client may send the first bytes (the identification string of an SSH client) the instant the channel is open.
		Channel<byte[]> toTarget = System.Threading.Channels.Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
		channel.DataReceived += (_, data) => _ = toTarget.Writer.TryWrite(data.ToArray());
		channel.EofReceived += (_, _) => toTarget.Writer.TryComplete();
		channel.CloseReceived += (_, _) => toTarget.Writer.TryComplete();
		_ = Task.Run(() => ForwardAsync(channel, args.Host, args.Port, toTarget.Reader), _shutdown.Token);
	}

	private async Task ForwardAsync(SessionChannel channel, string host, int port, ChannelReader<byte[]> fromClient)
	{
		using TcpClient target = new();
		try
		{
			await target.ConnectAsync(host, port, _shutdown.Token);
		}
		catch (Exception ex) when (ex is SocketException or OperationCanceledException or IOException)
		{
			TryClose(channel, 1);
			return;
		}

		NetworkStream stream = target.GetStream();
		Task upstream = Task.Run(
			async () =>
			{
				try
				{
					await foreach (byte[] chunk in fromClient.ReadAllAsync(_shutdown.Token))
					{
						await stream.WriteAsync(chunk, _shutdown.Token);
					}

					target.Client.Shutdown(SocketShutdown.Send);
				}
				catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException or OperationCanceledException)
				{
					_ = ex;
				}
			},
			_shutdown.Token);

		try
		{
			byte[] buffer = new byte[8192];
			while (true)
			{
				int read = await stream.ReadAsync(buffer, _shutdown.Token);
				if (read <= 0)
				{
					break;
				}

				TrySend(channel, buffer.AsMemory(0, read).ToArray());
			}
		}
		catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException or OperationCanceledException)
		{
			_ = ex;
		}

		TryClose(channel, 0);
		_ = await Task.WhenAny(upstream, Task.Delay(TimeSpan.FromSeconds(2)));
	}

	/// <summary>The channels one connection carries now, for <see cref="CarrierServerOptions.MaxChannelsPerConnection"/>.</summary>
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
}
