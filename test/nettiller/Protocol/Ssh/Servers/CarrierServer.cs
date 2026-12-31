// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.NetTiller.TestKit.Fixtures;

using LibraryChannel = GoldBull.Ssh.Channels.ISshChannel;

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
/// What it cannot do is stated where a scenario needs it: it writes no extended data (no standard error), offers no keyboard-interactive login, has no server-side session limit, and its keep-alive probes are
/// global requests, not channel requests, so the Docker tier proves the channel-level answers.
/// </para>
/// </remarks>
internal sealed partial class CarrierServer : IAsyncDisposable
{
	/// <summary>The loopback address the server listens on.</summary>
	internal const string HOST = "127.0.0.1";

	private const string PROMPT = "lab$ ";

	private const int UNANSWERED_PROBE_LIMIT = 3;

	private readonly CarrierServerOptions _options;

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "DisposeAsync stops it, within its time limit.")]
	private InProcessSshHost _server = null!;

	private readonly CancellationTokenSource _shutdown = new();

	// Read once: the programs that are still running when the server is disposed must not touch the disposed source.
	private readonly CancellationToken _stopping;

	private readonly ConditionalWeakTable<ISshConnection, ChannelCount> _connections = [];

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

	private CarrierServer(CarrierServerOptions? options)
	{
		_options = options ?? new CarrierServerOptions();
		_stopping = _shutdown.Token;
	}

	/// <summary>Starts a server on a free port.</summary>
	/// <param name="options">What the server accepts; <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the listening server.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host owns the key and disposes it; the caller owns the server.")]
	internal static async Task<CarrierServer> StartAsync(CarrierServerOptions? options = null, CancellationToken cancellationToken = default)
	{
		CarrierServer server = await CarrierServer.StartAsync(options, cancellationToken: cancellationToken);
		server._server = await InProcessSshHost.StartAsync(0, server._options.HostKey.CreatePrivateKey(), server.Configure, server.OnConnectionAccepted, server._errors.Enqueue, cancellationToken).ConfigureAwait(false);
		server.Port = server._server.Port;
		return server;
	}

	/// <summary>Gets the port the server listens on.</summary>
	/// <value>An ephemeral port.</value>
	internal int Port { get; private set; }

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
	/// <value>One entry per accepted password or signature.</value>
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

	/// <summary>Gets what went wrong inside the server.</summary>
	/// <value>The errors the server logged and the failures of its programs.</value>
	internal IReadOnlyList<string> Errors => [.. _errors];

	/// <summary>Gets the channel requests refused because the connection already carried <see cref="CarrierServerOptions.MaxChannelsPerConnection"/> channels (<c>exec</c> or <c>shell</c>), in order.</summary>
	/// <value>The kinds of the refused requests.</value>
	internal IReadOnlyList<string> RefusedChannels => [.. _refusedChannels];

	/// <summary>Disconnects every session at once.</summary>
	/// <returns>The number of sessions that were asked to disconnect.</returns>
	internal int DisconnectAll()
	{
		int count = 0;
		foreach (SshServerConnectionInfo connection in _server.Connections.List())
		{
			// Not awaited: the disconnect message is on its way when the call returns, and the end of the connection is what the tests wait for.
			Forget(_server.Connections.DisconnectAsync(connection.ConnectionId, SshDisconnectReason.ByApplication, "closed by the test server").AsTask());
			count++;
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
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		await _shutdown.CancelAsync().ConfigureAwait(false);
		Volatile.Read(ref _shell)?.ResumeReading();

		// Bounded, so a stuck session can never hang the test run.
		_ = await _server.StopAsync(CancellationToken.None).ConfigureAwait(false);
		_shutdown.Dispose();
	}

	private static void Forget(Task disconnect) =>
		_ = disconnect.ContinueWith(static finished => _ = finished.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

	// Counts down when the client closed the channel. A connection that ends as a whole closes nothing, so its channels stay counted.
	private static void WhenClosedByTheClient(LibraryChannel channel, Action closed)
	{
		ISshConnection connection = channel.Connection;
		_ = channel.Closed.ContinueWith(
			_ =>
			{
				if (!connection.Closed.IsCompleted)
				{
					closed();
				}
			},
			CancellationToken.None,
			TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);
	}

	private Action OnConnectionAccepted(EndPoint? remote)
	{
		_ = Interlocked.Increment(ref _accepted);
		_ = Interlocked.Increment(ref _active);
		return () => _ = Interlocked.Decrement(ref _active);
	}

	private ChannelCount ChannelsOf(ISshConnection connection) =>
		_connections.GetValue(
			connection,
			opened =>
			{
				if (_options.KeepaliveIdle is { } idle)
				{
					_ = Task.Run(() => ProbeAsync(opened, idle, _stopping), CancellationToken.None);
				}

				return new ChannelCount();
			});

	// A probe at every interval; the connection is ended when this many probes in a row have no answer. A failure is an answer too.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The prober is a background task: the end of the connection or of the server ends it.")]
	private static async Task ProbeAsync(ISshConnection connection, TimeSpan idle, CancellationToken cancellationToken = default)
	{
		List<Task> unanswered = [];
		try
		{
			while (!connection.Closed.IsCompleted)
			{
				await Task.Delay(idle, cancellationToken);
				_ = unanswered.RemoveAll(static probe => probe.IsCompletedSuccessfully);
				if (unanswered.Count >= UNANSWERED_PROBE_LIMIT)
				{
					Forget(connection.DisconnectAsync(SshDisconnectReason.ByApplication, "no answer to the keep-alive probes", CancellationToken.None).AsTask());
					return;
				}

				unanswered.Add(connection.SendGlobalRequestAsync(new SshRequest("keepalive@openssh.com", default, WantReply: true), cancellationToken).AsTask());
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	// Offers an exec command to the handler of the options, then to the built-in commands; returns the program that serves the channel.
	private Task StartExec(LibraryChannel channel, string command)
	{
		if (_options.ExecHandler?.Invoke(channel, command, _stopping) is { } program)
		{
			return program;
		}

		string[] words = command.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
		switch (words.Length > 0 ? words[0] : string.Empty)
		{
			case "echo":
				return AnswerAsync(channel, (words.Length > 1 ? words[1] : string.Empty) + "\n", 0, _stopping);
			case "exit" when words.Length == 2:
				return AnswerAsync(channel, null, uint.Parse(words[1], CultureInfo.InvariantCulture), _stopping);
			case "cat":
				return Task.Run(() => CatAsync(channel, _stopping), CancellationToken.None);
			case "flood" when words.Length == 2:
				_ = ServerChannel.DrainAsync(channel);
				return Task.Run(() => FloodAsync(channel, long.Parse(words[1], CultureInfo.InvariantCulture), (byte)'z', closeAfterwards: true, _stopping), _stopping);
			case "hold":
				_ = ServerChannel.DrainAsync(channel);
				return ServerChannel.TryWriteAsync(channel, "started\n", _stopping);
			default:
				return AnswerAsync(channel, "unknown command\n", 127, _stopping);
		}
	}

	private static async Task AnswerAsync(LibraryChannel channel, string? output, uint exitStatus, CancellationToken cancellationToken = default)
	{
		_ = ServerChannel.DrainAsync(channel, CancellationToken.None);
		if (output is not null)
		{
			_ = await ServerChannel.TryWriteAsync(channel, output, cancellationToken);
		}

		await ServerChannel.CloseAfterTheReplyAsync(channel, exitStatus, CancellationToken.None);
	}

	// Echoes the input until its end.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The end of the channel or of the connection ends the program, however it shows.")]
	private static async Task CatAsync(LibraryChannel channel, CancellationToken cancellationToken = default)
	{
		byte[] buffer = new byte[16 * 1024];
		try
		{
			int read;
			while ((read = await channel.Stream.ReadAsync(buffer, cancellationToken)) > 0)
			{
				_ = await ServerChannel.TryWriteAsync(channel, buffer.AsMemory(0, read), cancellationToken);
			}

			await ServerChannel.TryCloseAsync(channel, 0, CancellationToken.None);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}
}
