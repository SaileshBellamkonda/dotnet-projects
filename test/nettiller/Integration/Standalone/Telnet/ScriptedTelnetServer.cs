// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Threading.Channels;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// A real Telnet server (raw <see cref="TcpListener"/>, in process, loopback only) whose post-login shell is played by
/// one of the transcript simulators of <c>NetTiller.Core.Tests</c> (<c>CiscoIosScript</c>, <c>JunosScript</c>, ...),
/// exactly like <see cref="ScriptedSshServer"/>. Every accepted connection gets its own device from the factory.
/// </summary>
/// <remarks>
/// <para>
/// Unlike SSH, Telnet has no separate authentication layer: this server itself simulates the whole in-band
/// <c>Username:</c>/<c>Password:</c> exchange (<see cref="ScriptedTelnetLoginMode.UsernamePassword"/>, the default)
/// before handing control to the scripted device, or skips it entirely for a terminal-server device
/// (<see cref="ScriptedTelnetLoginMode.None"/>, which reads
/// and writes nothing). No Telnet option negotiation is sent: the client (<c>TelnetTransport</c>) never negotiates on its
/// own and only ever refuses what the device offers, so a plain byte pump is a faithful simulation.
/// </para>
/// <para>
/// A blank line during the login exchange (the Enter that the base <c>DialogLoginAsync</c> sends as its last resort
/// after a whole read timeout of silence) is ignored rather than treated as an empty user name or
/// password attempt: only a non-empty line advances the exchange, exactly like a real terminal driver that discards a
/// bare Enter at a login prompt.
/// </para>
/// </remarks>
internal sealed class ScriptedTelnetServer : IDisposable
{
	private const int PORT_ATTEMPTS = 5;

	private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(5);

	// NETTILLER_IT_TRACE=<file> appends every line the client typed and every chunk the device printed, with a time stamp, to that file; the password itself is
	// never traced (see Shell.OnData), mirroring the gate ScriptedSshServer already applies to its own tracing.
	private static readonly Lock _traceLock = new();

	private static readonly string? _tracePath = Environment.GetEnvironmentVariable("NETTILLER_IT_TRACE");

	private readonly Func<ScriptedDevice> _deviceFactory;

	private readonly ScriptedTelnetServerOptions _options;

	private readonly CancellationTokenSource _shutdown = new();

	private readonly ConcurrentQueue<ScriptedDevice> _devices = new();

	private readonly ConcurrentQueue<string> _logins = new();

	private readonly ConcurrentQueue<string> _errors = new();

	private readonly ConcurrentDictionary<TcpClient, byte> _sockets = new();

	private readonly TcpListener _listener;

	private int _activeSessions;

	private int _acceptedSessions;

	private int _passwordAttempts;

	private int _disposed;

	/// <summary>Initializes a new instance of the <see cref="ScriptedTelnetServer"/> class and starts listening on a free loopback port.</summary>
	/// <param name="deviceFactory">Creates the simulated device of each new connection; not called at all until (and unless) login succeeds.</param>
	/// <param name="options">The behaviour switches; <see langword="null"/> for the defaults.</param>
	public ScriptedTelnetServer(Func<ScriptedDevice> deviceFactory, ScriptedTelnetServerOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(deviceFactory);

		_deviceFactory = deviceFactory;
		_options = options ?? new ScriptedTelnetServerOptions();
		(_listener, Port) = StartOnAFreePort();
		_ = AcceptLoopAsync();
	}

	/// <summary>Gets the loopback address the server listens on.</summary>
	public static string Host => "127.0.0.1";

	/// <summary>Gets the TCP port the server listens on.</summary>
	public int Port { get; }

	/// <summary>Gets a <c>host:port</c> key for log messages.</summary>
	public string Endpoint => string.Create(CultureInfo.InvariantCulture, $"{Host}:{Port}");

	/// <summary>Gets the simulated devices created so far, one per successful login, in the order they were created.</summary>
	public IReadOnlyList<ScriptedDevice> Devices => [.. _devices];

	/// <summary>Gets the user names that logged in successfully, one entry per authenticated connection.</summary>
	public IReadOnlyList<string> Logins => [.. _logins];

	/// <summary>Gets the unexpected server-side errors (an exception raised by the accept loop or a connection pump). Tests may assert it is empty.</summary>
	public IReadOnlyList<string> Errors => [.. _errors];

	/// <summary>Gets how many TCP connections the server accepted so far.</summary>
	public int AcceptedSessions => Volatile.Read(ref _acceptedSessions);

	/// <summary>Gets how many TCP connections are open right now.</summary>
	public int ActiveSessions => Volatile.Read(ref _activeSessions);

	/// <summary>Gets how many password attempts were made across every connection (whether or not they succeeded).</summary>
	public int PasswordAttempts => Volatile.Read(ref _passwordAttempts);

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

	/// <inheritdoc/>
	public void Dispose()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		_shutdown.Cancel();
		StopQuietly();

		foreach (TcpClient client in _sockets.Keys)
		{
			CloseQuietly(client);
		}

		Task stop = Task.Delay(50);
		_ = stop.Wait(_stopTimeout);
		_shutdown.Dispose();
	}

	private static string SocketFailureText(Exception exception) => exception.GetType().Name + ": " + exception.Message;

	private static (TcpListener Listener, int Port) StartOnAFreePort()
	{
		for (int attempt = 1; ; attempt++)
		{
			TcpListener candidate = new(IPAddress.Loopback, 0);
			try
			{
				candidate.Start();
				return (candidate, ((IPEndPoint)candidate.LocalEndpoint).Port);
			}
			catch (SocketException) when (attempt < PORT_ATTEMPTS)
			{
				candidate.Stop();
			}
		}
	}

	private void StopQuietly()
	{
		try
		{
			_listener.Stop();
		}
		catch (Exception ex) when (ex is SocketException or InvalidOperationException or ObjectDisposedException)
		{
			_ = ex;
		}
	}

	private static void CloseQuietly(TcpClient client)
	{
		try
		{
			client.Close();
		}
		catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
		{
			_ = ex;
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "The accept loop is a background task: whatever fails is recorded on the server (tests can assert Errors is empty) instead of becoming an unobserved task exception.")]
	private async Task AcceptLoopAsync()
	{
		while (!_shutdown.IsCancellationRequested)
		{
			TcpClient client;
			try
			{
				client = await _listener.AcceptTcpClientAsync(_shutdown.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				return;
			}
			catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException)
			{
				return;
			}

			client.NoDelay = true;
			_ = _sockets.TryAdd(client, 0);
			_ = Interlocked.Increment(ref _acceptedSessions);
			_ = Interlocked.Increment(ref _activeSessions);
			_ = Task.Run(() => HandleConnectionAsync(client), CancellationToken.None);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "One connection's pump is a background task: whatever fails is recorded on the server instead of becoming an unobserved task exception.")]
	private async Task HandleConnectionAsync(TcpClient client)
	{
		try
		{
			await using NetworkStream stream = client.GetStream();
			Connection connection = new(stream, _options, ReportError, _shutdown.Token);
			await connection.RunAsync(_deviceFactory, RecordLogin, RecordDevice, RecordPasswordAttempt).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// The server is shutting down.
		}
		catch (Exception ex)
		{
			ReportError("Connection pump failed: " + SocketFailureText(ex));
		}
		finally
		{
			_ = _sockets.TryRemove(client, out _);
			_ = Interlocked.Decrement(ref _activeSessions);
			CloseQuietly(client);
		}
	}

	private void ReportError(string message) => _errors.Enqueue(message);

	private void RecordLogin(string username) => _logins.Enqueue(username);

	private void RecordDevice(ScriptedDevice device) => _devices.Enqueue(device);

	private void RecordPasswordAttempt() => Interlocked.Increment(ref _passwordAttempts);

	/// <summary>
	/// The pump of one Telnet connection: the in-band login exchange (when <see cref="ScriptedTelnetServerOptions.LoginMode"/> requires one), then client
	/// bytes to lines to the simulator, and the simulator's output back to the client.
	/// </summary>
	private sealed class Connection
	{
		private readonly NetworkStream _stream;

		private readonly ScriptedTelnetServerOptions _options;

		private readonly Action<string> _report;

		private readonly CancellationToken _shutdown;

		private readonly Channel<string> _inbox = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });

		private readonly StringBuilder _typed = new();

		// Set when the client closed the connection: whatever the pump still has to say has nobody to hear it.
		private volatile bool _clientClosed;

		// Set once login has completed (or was never required): gates trace masking, since only the login exchange can carry the password (see Trace calls
		// in OnData). Starts true for ScriptedTelnetLoginMode.None, where no exchange ever happens.
		private volatile bool _loginComplete;

		internal Connection(NetworkStream stream, ScriptedTelnetServerOptions options, Action<string> report, CancellationToken shutdown)
		{
			_stream = stream;
			_options = options;
			_report = report;
			_shutdown = shutdown;
		}

		internal async Task RunAsync(Func<ScriptedDevice> deviceFactory, Action<string> onLogin, Action<ScriptedDevice> onDevice, Action onPasswordAttempt)
		{
			_ = Task.Run(ReceiveLoopAsync, CancellationToken.None);

			ManualTimeProvider time = new();
			ScriptedDeviceTransport transport;

			if (_options.LoginMode == ScriptedTelnetLoginMode.None)
			{
				_loginComplete = true;
				ScriptedDevice device = deviceFactory();
				onDevice(device);
				transport = device.Attach(time);
			}
			else
			{
				string? username = await LoginAsync(onPasswordAttempt).ConfigureAwait(false);
				_loginComplete = true;
				if (username is null)
				{
					// The client gave up (EOF) before completing login: nothing more to pump.
					return;
				}

				onLogin(username);
				ScriptedDevice device = deviceFactory();
				onDevice(device);
				transport = device.Attach(time);
			}

			await PumpAsync(transport).ConfigureAwait(false);

			await foreach (string line in _inbox.Reader.ReadAllAsync(_shutdown))
			{
				if (_options.DisconnectOnLine?.Invoke(line.TrimEnd('\n')) == true)
				{
					// Abrupt close: no response, no graceful FIN, a reset the client's receive loop observes as a broken connection.
					_stream.Socket.LingerState = new LingerOption(true, 0);
					_stream.Socket.Close();
					return;
				}

				if (_options.Stall?.Invoke(line) == true)
				{
					if (_options.EchoStalledLines)
					{
						await WriteRawAsync(line.TrimEnd('\n') + "\r\n").ConfigureAwait(false);
					}

					continue;
				}

				await transport.WriteAsync(line, _shutdown).ConfigureAwait(false);
				await PumpAsync(transport).ConfigureAwait(false);
				if (!transport.IsAlive)
				{
					break;
				}
			}

			if (!transport.IsAlive)
			{
				await CloseGracefullyAsync().ConfigureAwait(false);
			}
		}

		/// <summary>Runs the in-band Username/Password exchange, ignoring blank lines (see the class remarks).</summary>
		/// <param name="onPasswordAttempt">Called once per non-blank line submitted at the password prompt, whether or not it is correct.</param>
		/// <returns>The accepted user name, or <see langword="null"/> when the client closed the connection before completing login.</returns>
		private async Task<string?> LoginAsync(Action onPasswordAttempt)
		{
			StringBuilder greeting = new();
			if (!string.IsNullOrEmpty(_options.Banner))
			{
				greeting.Append(_options.Banner);
			}

			greeting.Append(_options.UsernamePrompt);
			await WriteRawAsync(greeting.ToString()).ConfigureAwait(false);

			string? username = await ReadNonBlankLineAsync().ConfigureAwait(false);
			if (username is null)
			{
				return null;
			}

			await WriteRawAsync(_options.PasswordPrompt).ConfigureAwait(false);

			while (true)
			{
				string? password = await ReadNonBlankLineAsync().ConfigureAwait(false);
				if (password is null)
				{
					return null;
				}

				onPasswordAttempt();
				if (_options.Accounts.TryGetValue(username, out string? expected) && string.Equals(expected, password, StringComparison.Ordinal))
				{
					return username;
				}

				await WriteRawAsync("\r\n% Login invalid\r\n\r\n" + _options.PasswordPrompt).ConfigureAwait(false);
			}
		}

		/// <summary>Reads lines from the inbox until a non-blank one arrives (a bare Enter nudge is ignored, never counted as an answer).</summary>
		/// <returns>The line without its terminator, or <see langword="null"/> when the client closed the connection first.</returns>
		private async Task<string?> ReadNonBlankLineAsync()
		{
			await foreach (string line in _inbox.Reader.ReadAllAsync(_shutdown))
			{
				string trimmed = line.TrimEnd('\r', '\n');
				if (trimmed.Length > 0)
				{
					return trimmed;
				}
			}

			return null;
		}

		private async Task PumpAsync(ScriptedDeviceTransport transport)
		{
			while (true)
			{
				string text = transport.ReadAvailable();
				if (text.Length > 0)
				{
					Trace(">> " + text);
					await WriteRawAsync(text).ConfigureAwait(false);
					continue;
				}

				if (transport.IsAlive && await transport.WaitForDataAsync(_options.DelayedOutputWindow, _shutdown).ConfigureAwait(false))
				{
					continue;
				}

				return;
			}
		}

		private async Task CloseGracefullyAsync()
		{
			// A real device needs a moment between echoing "exit" and closing the connection.
			if (_options.CloseDelay > TimeSpan.Zero)
			{
				await Task.Delay(_options.CloseDelay, _shutdown).ConfigureAwait(false);
			}

			try
			{
				_stream.Socket.Shutdown(SocketShutdown.Send);
			}
			catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
			{
				_ = ex;
			}
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types",
			Justification = "A write that fails because the client already left is not a failure of the server; the receive loop observes the closed connection independently.")]
		private async Task WriteRawAsync(string text)
		{
			if (_clientClosed)
			{
				return;
			}

			try
			{
				byte[] bytes = Encoding.UTF8.GetBytes(text);
				await _stream.WriteAsync(bytes, _shutdown).ConfigureAwait(false);
				await _stream.FlushAsync(_shutdown).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_clientClosed = true;
				_ = ex;
			}
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types",
			Justification = "The receive loop is a background task: whatever fails means the connection is unusable, recorded as a close, exactly like ScriptedSshServer.Shell.OnData's channel handlers.")]
		private async Task ReceiveLoopAsync()
		{
			byte[] buffer = new byte[4096];
			try
			{
				while (true)
				{
					int read = await _stream.ReadAsync(buffer, _shutdown).ConfigureAwait(false);
					if (read <= 0)
					{
						break;
					}

					OnData(buffer.AsSpan(0, read));
				}
			}
			catch (OperationCanceledException)
			{
				// The server is shutting down.
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_ = ex;
			}
			finally
			{
				_clientClosed = true;
				_ = _inbox.Writer.TryComplete();
			}
		}

		private void OnData(ReadOnlySpan<byte> data)
		{
			// The client may split or coalesce writes: collect until a line terminator (a lone CR is what a terminal sends for Enter).
			_ = _typed.Append(Encoding.UTF8.GetString(data));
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
				// A line arriving before login completes can be the password: it is never traced verbatim, unlike ScriptedSshServer (which never even
				// sees the password, since FxSsh authenticates the transport itself, outside the shell it pumps).
				Trace("<< " + (_loginComplete ? line : "********"));
				_ = _inbox.Writer.TryWrite(line + "\n");
			}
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
	}
}

/// <summary>Whether <see cref="ScriptedTelnetServer"/> simulates an in-band login exchange before handing control to the scripted device.</summary>
internal enum ScriptedTelnetLoginMode
{
	/// <summary>Prompts for a user name then a password (the default: every registered platform but the terminal-server one).</summary>
	UsernamePassword,

	/// <summary>Reads and writes nothing before the scripted device takes over (the terminal-server login).</summary>
	None,
}

/// <summary>
/// The behaviour switches of a <see cref="ScriptedTelnetServer"/>.
/// </summary>
internal sealed record ScriptedTelnetServerOptions
{
	/// <summary>The accounts the server accepts, keyed by user name.</summary>
	public IReadOnlyDictionary<string, string> Accounts { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		[ScriptedCredentials.USER] = ScriptedCredentials.PASSWORD,
	};

	/// <summary>How the server simulates (or skips) the Telnet login exchange.</summary>
	public ScriptedTelnetLoginMode LoginMode { get; init; } = ScriptedTelnetLoginMode.UsernamePassword;

	/// <summary>Extra text (a MOTD or authorized-access banner) sent before the user name prompt; <see langword="null"/> for none.</summary>
	public string? Banner { get; init; }

	/// <summary>The user name prompt text.</summary>
	public string UsernamePrompt { get; init; } = "Username: ";

	/// <summary>The password prompt text.</summary>
	public string PasswordPrompt { get; init; } = "Password: ";

	/// <summary>
	/// How long the server waits between the device closing its own command loop and shutting down its side of the socket. A real network operating
	/// system needs a moment between echoing <c>exit</c> and closing the connection.
	/// </summary>
	public TimeSpan CloseDelay { get; init; } = TimeSpan.FromMilliseconds(100);

	/// <summary>
	/// How much simulated time the server lets a script run after each line to flush delayed chunks. The scripts run on a fake clock, so this costs no
	/// real time, but it also spends the transcript's fake-time fuse: keep it small unless a script needs a long simulated delay.
	/// </summary>
	public TimeSpan DelayedOutputWindow { get; init; } = TimeSpan.FromSeconds(2);

	/// <summary>
	/// A predicate that selects the (post-login) lines the server swallows without answering, to keep a command "running" for as long as the client
	/// waits. <see langword="null"/> forwards every line to the device.
	/// </summary>
	public Func<string, bool>? Stall { get; init; }

	/// <summary>Whether the server echoes a stalled line back before it falls silent.</summary>
	public bool EchoStalledLines { get; init; } = true;

	/// <summary>
	/// A predicate that, for a (post-login) line, selects an abrupt close instead of an answer: the server resets the connection without a response and
	/// without a graceful FIN, so the client observes a broken connection rather than a clean close.
	/// </summary>
	public Func<string, bool>? DisconnectOnLine { get; init; }
}
