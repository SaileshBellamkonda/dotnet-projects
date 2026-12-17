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
internal sealed partial class ScriptedTelnetServer : IDisposable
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
}
