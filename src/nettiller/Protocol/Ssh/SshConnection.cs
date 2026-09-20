// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Renci.SshNet;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// One authenticated SSH connection to a device, normally with its interactive shell: the carrier that the shell transport and the channel provider share, and the owner of every thread-affine
/// resource that belongs to the connection. A connection opened for a channel-only transport (<see cref="DeviceTransportRequest.OpenShell"/> is <see langword="false"/>) has no shell.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the teardown is client first.</b> The SSH library takes two locks in opposite orders when a shell stream is disposed (it holds the stream lock while it closes the channel) and when
/// the server closes the channel at the same moment (the message-loop thread holds the channel lock and then disposes the stream). Disposing the stream first deadlocked in 17 of 18 000 runs
/// against a server that closes at the instant of the dispose, leaked three threads each time, and a forced close from a third thread never returned, because disconnecting waits without a
/// timeout for the message-loop thread. Disposing the <i>client</i> first took neither lock (0 hangs in 21 900 runs): it shuts the socket and waits for the message loop, which can finish
/// because nobody holds the locks. The client dispose alone does not wake a reader that is blocked in the stream (a client-initiated disconnect and a TCP reset raise nothing the stream
/// observes), so the teardown then disposes the stream and every other resource of the connection itself.
/// </para>
/// <para>
/// The teardown runs on a thread of its own, because the client dispose is the one call that may block without limit. <see cref="Abort()"/> starts it and returns; <see cref="DisposeAsync"/> waits
/// for it for <see cref="DeviceTransportRequest.SessionCloseTimeout"/> and, when the time elapses, abandons the wait (the abandoned close is counted and logged by the <see cref="BoundedCloser"/>)
/// and disposes the resources the blocked disposal never reached from other threads.
/// </para>
/// <para>
/// <b>Channels.</b> The connection allows <see cref="ChannelBudget"/> channels at once, the shell included when there is one; the library itself would block without a timeout on the first channel
/// beyond its session limit, so the budget is enforced before the library is called (<see cref="TryReserveChannel"/>).
/// </para>
/// </remarks>
internal sealed class SshConnection : IAsyncDisposable
{
	private const int SHELL_BUFFER_SIZE = 4096;

	private readonly Lock _gate = new();

	private readonly List<IDisposable> _beforeClient = [];

	private readonly List<IDisposable> _resources = [];

	private readonly SshTunnel? _tunnel;

	private readonly SshConnectionContext _deviceContext;

	private int _openChannels;

	private int _closing;

	private int _lossReported;

	private DisposalSequence? _sequence;

	private Task? _teardown;

	private Task? _disposeTask;

	private SshConnection(
		SshClient client,
		ShellStream? shell,
		SshTunnel? tunnel,
		SshConnectionContext deviceContext,
		BoundedCloser closer,
		DeviceTransportRequest request,
		int channelBudget)
	{
		Client = client;
		Shell = shell;
		_tunnel = tunnel;
		_deviceContext = deviceContext;
		Closer = closer;
		Host = request.Host.Trim();
		Port = request.Port;
		DeviceType = request.DeviceType;
		Logger = request.Logger ?? NullLogger.Instance;
		TimeProvider = request.TimeProvider;
		CloseTimeout = request.SessionCloseTimeout;
		Encoding = request.Encoding;
		ChannelBudget = channelBudget;
		_openChannels = shell is null ? 0 : 1;
		Details = new DeviceConnectionDetails
		{
			ServerVersion = client.ConnectionInfo.ServerVersion,
			HostKeyName = deviceContext.HostKeyName,
			HostKeyFingerprintSha256 = deviceContext.HostKeyFingerprintSha256,
		};
	}

	/// <summary>Gets the client of the device.</summary>
	/// <value>The library client; valid until the teardown starts.</value>
	internal SshClient Client { get; }

	/// <summary>Gets the interactive shell stream.</summary>
	/// <value>The shell stream opened with the pseudo-terminal of the request, or <see langword="null"/> for a connection opened without a shell.</value>
	internal ShellStream? Shell { get; }

	/// <summary>Gets the device host.</summary>
	/// <value>The host of the request.</value>
	internal string Host { get; }

	/// <summary>Gets the device port.</summary>
	/// <value>The port of the request.</value>
	internal int Port { get; }

	/// <summary>Gets the device type of the request.</summary>
	/// <value>The device type, used in diagnostics.</value>
	internal string DeviceType { get; }

	/// <summary>Gets the logger.</summary>
	/// <value>The logger of the request, or a logger that discards.</value>
	internal ILogger Logger { get; }

	/// <summary>Gets the time source.</summary>
	/// <value>The time source of the request.</value>
	internal TimeProvider TimeProvider { get; }

	/// <summary>Gets the longest time a teardown is waited for.</summary>
	/// <value>The close limit of the request.</value>
	internal TimeSpan CloseTimeout { get; }

	/// <summary>Gets the encoding of the connection.</summary>
	/// <value>The encoding of the request.</value>
	internal Encoding Encoding { get; }

	/// <summary>Gets the bounded closer that waits for a teardown and reports an abandoned one.</summary>
	/// <value>The closer of this connection.</value>
	internal BoundedCloser Closer { get; }

	/// <summary>Gets the number of channels the connection may have open at once, the shell included.</summary>
	/// <value>The budget.</value>
	internal int ChannelBudget { get; }

	/// <summary>Gets what the server presented when the connection was made.</summary>
	/// <value>The server version string and the host key.</value>
	internal DeviceConnectionDetails Details { get; }

	/// <summary>Gets the thread that runs the teardown, once it has started.</summary>
	/// <value>The thread, or <see langword="null"/> before the teardown started. For tests that prove no thread is left behind.</value>
	internal Thread? CloseThread { get; private set; }

	/// <summary>Gets whether the teardown has started.</summary>
	/// <value><see langword="true"/> once <see cref="Abort()"/> or <see cref="DisposeAsync"/> was called, or a failure started the teardown.</value>
	internal bool IsClosing => Volatile.Read(ref _closing) != 0;

	/// <summary>Gets whether the connection is open.</summary>
	/// <value><see langword="true"/> while the teardown has not started and the library reports the client connected.</value>
	internal bool IsConnected
	{
		get
		{
			if (IsClosing)
			{
				return false;
			}

			try
			{
				return Client.IsConnected;
			}
			catch (ObjectDisposedException)
			{
				return false;
			}
		}
	}

	/// <summary>Gets the number of channels that are open, the shell included.</summary>
	/// <value>A count from 0 (a connection without a shell and without a channel) to <see cref="ChannelBudget"/>.</value>
	internal int OpenChannels => Volatile.Read(ref _openChannels);

	/// <summary>Opens a connection to a device: the jump host tunnel when configured, the client, the authentication, and the shell unless the request asks for none.</summary>
	/// <param name="request">What to connect to.</param>
	/// <param name="options">The SSH options of the credential domain.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the connection.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the open connection.</returns>
	/// <exception cref="DeviceHostKeyException">Strict verification is configured and no fingerprint is pinned for the device or the jump host (nothing was opened), or the key presented did not match.</exception>
	/// <exception cref="DeviceAuthenticationException">The credentials are missing or were refused.</exception>
	/// <exception cref="DeviceConnectTimeoutException"><see cref="DeviceTransportRequest.ConnectionTimeout"/> elapsed.</exception>
	/// <exception cref="DeviceConnectionException">The endpoint cannot be reached or the connection failed.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>
	/// Everything that was created and is not handed to the returned connection is torn down client first, bounded by the close limit, before the exception reaches the caller; so a failed attempt
	/// leaves no socket, thread or key behind. The connect itself starts on the default scheduler because the library creates its message-loop thread on the scheduler of the caller.
	/// </remarks>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership of the client, the tunnel and the contexts moves to the returned connection; every failure path hands them to the bounded teardown.")]
	internal static async Task<SshConnection> OpenAsync(DeviceTransportRequest request, SshOptions options, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(options);

		SshConnectionSettings settings = CreateSettings(request, options);
		SshJumpHostOptions? jump = Preflight(request, options);
		// One trimmed form of the host, the one the pins were looked up with.
		string host = request.Host.Trim();
		TimeProvider time = request.TimeProvider;
		ILogger logger = settings.Logger;
		TimeSpan keepAlive = options.KeepAliveInterval > TimeSpan.Zero ? options.KeepAliveInterval : Timeout.InfiniteTimeSpan;

		using CancellationTokenSource timeoutSource = new(request.ConnectionTimeout, time);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
		BoundedCloser closer = new(request.SessionCloseTimeout, time, logger, host, request.Port, request.DeviceType, request.OnSessionCloseAbandoned);

		SshTunnel? tunnel = null;
		SshConnectionContext? deviceContext = null;
		SshClient? client = null;

		SshLog.ConnectionOpening(logger, host, request.Port, jump is not null);

		try
		{
			string connectHost = host;
			int connectPort = request.Port;

			if (jump is not null)
			{
				tunnel = new SshTunnel(jump, host, request.Port, keepAlive, settings);
				await tunnel.OpenAsync(linked.Token).ConfigureAwait(false);
				connectHost = tunnel.Host;
				connectPort = tunnel.Port;
			}

			deviceContext = SshConnectionContextFactory.Create(
				host,
				request.Port,
				connectHost,
				connectPort,
				new SshCredentials(request.Username?.Trim(), request.Password, request.PrivateKey, request.PrivateKeyPath, request.PrivateKeyPassphrase),
				settings);
			client = new SshClient(deviceContext.ConnectionInfo) { KeepAliveInterval = keepAlive };
			client.HostKeyReceived += deviceContext.OnHostKeyReceived;
			await ConnectClientAsync(client, linked.Token).ConfigureAwait(false);

			ShellStream? shell = request.OpenShell ? await OpenShellAsync(client, request, linked.Token).ConfigureAwait(false) : null;
			SshConnection connection = new(client, shell, tunnel, deviceContext, closer, request, settings.MaxChannels);
			SshLog.ConnectionOpened(logger, host, request.Port);
			return connection;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			await ReleaseFailedAsync(closer, client, tunnel, deviceContext).ConfigureAwait(false);
			throw;
		}
		catch (NetTillerException)
		{
			await ReleaseFailedAsync(closer, client, tunnel, deviceContext).ConfigureAwait(false);
			throw;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			await ReleaseFailedAsync(closer, client, tunnel, deviceContext).ConfigureAwait(false);
			NetTillerException mapped = SshFailureMapper.MapConnectFailure(
				ex,
				host,
				request.Port,
				deviceContext,
				tunnel?.Context,
				bastionOnly: deviceContext is null && tunnel is not null,
				timedOut: timeoutSource.IsCancellationRequested);
			string outcome = mapped.GetType().Name;
			SshLog.ConnectFailed(logger, host, request.Port, outcome);
			throw mapped;
		}
	}

	/// <summary>Connects a client from the default scheduler and waits for it without blocking the caller.</summary>
	/// <param name="client">The client with its connection information and host-key handler attached.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the connection.</param>
	/// <returns>A <see cref="Task"/> that completes when the client is connected and authenticated.</returns>
	/// <remarks>
	/// The socket connect and the identification exchange observe the token; the key exchange and the authentication are synchronous waits inside the library, bounded by the connection timeout
	/// of the connection information. When the token fires first the wait ends at once and the connect attempt keeps running until the caller disposes the client (which fails it); its
	/// outcome is observed so that it never surfaces as an unobserved task exception.
	/// </remarks>
	internal static async Task ConnectClientAsync(SshClient client, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(client);

		Task connect = Task.Run(() => client.ConnectAsync(cancellationToken), CancellationToken.None);
		_ = connect.ContinueWith(static task => _ = task.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
		await connect.WaitAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Reserves one channel of the budget.</summary>
	/// <returns><see langword="true"/> when a channel was reserved (the caller releases it with <see cref="ReleaseChannel"/>); <see langword="false"/> when every channel is in use or the connection is closing.</returns>
	internal bool TryReserveChannel()
	{
		if (IsClosing)
		{
			return false;
		}

		while (true)
		{
			int current = Volatile.Read(ref _openChannels);
			if (current >= ChannelBudget)
			{
				return false;
			}

			if (Interlocked.CompareExchange(ref _openChannels, current + 1, current) == current)
			{
				return true;
			}
		}
	}

	/// <summary>Gives back a channel reserved with <see cref="TryReserveChannel"/>.</summary>
	internal void ReleaseChannel() => _ = Interlocked.Decrement(ref _openChannels);

	/// <summary>Registers a resource that is disposed, after the client, when the connection is torn down.</summary>
	/// <param name="resource">The resource.</param>
	/// <returns><see langword="true"/> when registered; <see langword="false"/> when the teardown has already started (the caller disposes the resource itself).</returns>
	internal bool TryRegister(IDisposable resource) => TryAdd(resource, _resources);

	/// <summary>Registers a resource that is disposed, before the client, when the connection is torn down.</summary>
	/// <param name="resource">The resource; disposing it must be quick and must not wait for the connection.</param>
	/// <returns><see langword="true"/> when registered; <see langword="false"/> when the teardown has already started (the caller disposes the resource itself).</returns>
	/// <remarks>
	/// For the loopback sockets of port-forwarded channels: the client waits, when it is disposed, for every forwarded port to finish its pending channels, and those finish only when the
	/// socket at the other end of the loopback connection closes.
	/// </remarks>
	internal bool TryRegisterBeforeClient(IDisposable resource) => TryAdd(resource, _beforeClient);

	/// <summary>Removes a resource that was disposed on its own, so the teardown does not touch it again.</summary>
	/// <param name="resource">The resource.</param>
	internal void Unregister(IDisposable resource)
	{
		ArgumentNullException.ThrowIfNull(resource);

		lock (_gate)
		{
			_ = _resources.Remove(resource);
			_ = _beforeClient.Remove(resource);
		}
	}

	/// <summary>Starts the teardown on a thread of its own and returns at once.</summary>
	/// <remarks>Idempotent, never blocks, never throws; safe to call from the library's message-loop thread.</remarks>
	internal void Abort() => _ = StartTeardown();

	/// <summary>Logs, once, that the connection failed, and starts the teardown on a thread of its own.</summary>
	/// <param name="reason">The failure the library reported. Only its type name is logged: its message may carry text from the device.</param>
	/// <remarks>
	/// Nothing is logged when the teardown has already started, because a failure the library reports then is a consequence of the close and not a loss. Idempotent, never blocks, never throws; safe to call
	/// from the library's message-loop thread.
	/// </remarks>
	internal void Abort(Exception reason)
	{
		ArgumentNullException.ThrowIfNull(reason);

		if (!IsClosing && Interlocked.Exchange(ref _lossReported, 1) == 0)
		{
			string kind = reason.GetType().Name;
			SshLog.ConnectionLost(Logger, Host, Port, kind);
		}

		Abort();
	}

	/// <summary>Tears the connection down and waits for it, bounded by the close limit.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes when the teardown finished or was abandoned after the close limit.</returns>
	/// <remarks>
	/// Idempotent and never throws. An abandoned teardown is reported once (log and callback of the request); the resources it never reached are disposed from other threads, so a
	/// blocked library call leaks its threads but not the device connection.
	/// </remarks>
	public ValueTask DisposeAsync()
	{
		Task teardown = StartTeardown();
		Task? disposal = Volatile.Read(ref _disposeTask);
		if (disposal is null)
		{
			TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
			disposal = Interlocked.CompareExchange(ref _disposeTask, completion.Task, null);
			if (disposal is null)
			{
				disposal = completion.Task;
				_ = WaitForTeardownAsync(teardown, completion);
			}
		}

		return new ValueTask(disposal);
	}

	private async Task WaitForTeardownAsync(Task teardown, TaskCompletionSource completion)
	{
		try
		{
			bool finished = await Closer.RunAsync(() => teardown).ConfigureAwait(false);
			if (!finished)
			{
				_ = _sequence?.ForceCloseRemaining(Closer);
			}
		}
		finally
		{
			_ = completion.TrySetResult();
		}
	}

	private bool TryAdd(IDisposable resource, List<IDisposable> list)
	{
		ArgumentNullException.ThrowIfNull(resource);

		lock (_gate)
		{
			if (_teardown is not null)
			{
				return false;
			}

			list.Add(resource);
			return true;
		}
	}

	private Task StartTeardown()
	{
		lock (_gate)
		{
			if (_teardown is not null)
			{
				return _teardown;
			}

			Volatile.Write(ref _closing, 1);

			// The loopback sockets of forwarded channels (they must close before the client waits for them), then the client, then the shell stream and every registered channel, then the
			// forwarded port, the bastion and the authentication contexts (see the remarks of the type).
			List<IDisposable?> order = [.. _beforeClient, Client, Shell, .. _resources];
			order.AddRange(_tunnel?.Resources() ?? []);
			order.Add(_deviceContext);
			order.Add(_tunnel?.Context);
			DisposalSequence sequence = new(order.Where(static resource => resource is not null));
			_sequence = sequence;
			_teardown = SshTeardown.Start(sequence, out Thread? thread);
			CloseThread = thread;
			return _teardown;
		}
	}

	private static SshConnectionSettings CreateSettings(DeviceTransportRequest request, SshOptions options) =>
		new(
			request.ConnectionTimeout,
			request.Encoding,
			options.MaxConcurrentChannels,
			options.AllowKeyboardInteractive,
			options.HostKeyVerification,
			new Dictionary<string, string>(options.HostKeyFingerprints, StringComparer.OrdinalIgnoreCase),
			options.ConfigureConnectionInfo,
			options.AnswerServerProbes,
			request.Logger ?? NullLogger.Instance);

	/// <summary>Checks everything that can be checked without opening a socket.</summary>
	/// <param name="request">The request.</param>
	/// <param name="options">The options.</param>
	/// <returns>The jump host to tunnel through, or <see langword="null"/> for a direct connection.</returns>
	private static SshJumpHostOptions? Preflight(DeviceTransportRequest request, SshOptions options)
	{
		IReadOnlyList<string> problems = request.Validate();
		if (problems.Count > 0)
		{
			throw new ArgumentException(string.Join(' ', problems), nameof(request));
		}

		if (string.IsNullOrWhiteSpace(request.Username))
		{
			throw new DeviceAuthenticationException("The device user name is not configured. Set it in the credentials of the device or of the credential domain.");
		}

		if (string.IsNullOrEmpty(request.Password) && string.IsNullOrEmpty(request.PrivateKey) && string.IsNullOrEmpty(request.PrivateKeyPath))
		{
			throw new DeviceAuthenticationException("Device authentication is not configured. Provide a private key, a private key path, or a password.");
		}

		SshJumpHostOptions? jump = options.JumpHost is { Host: { } jumpHost } && !string.IsNullOrWhiteSpace(jumpHost) ? options.JumpHost : null;
		if (options.HostKeyVerification == SshHostKeyVerificationMode.Strict)
		{
			if (!HostKeyPins.Contains(options.HostKeyFingerprints, request.Host.Trim(), request.Port))
			{
				throw NoFingerprint(request.Host.Trim(), request.Port);
			}

			if (jump is not null && !HostKeyPins.Contains(options.HostKeyFingerprints, jump.Host!.Trim(), jump.Port))
			{
				throw NoFingerprint(jump.Host.Trim(), jump.Port);
			}
		}

		return jump;
	}

	private static DeviceHostKeyException NoFingerprint(string host, int port) =>
		new($"No trusted host key fingerprint is configured for '{HostKeyPins.EndpointKey(host, port)}'. Add SshOptions.HostKeyFingerprints[\"{HostKeyPins.EndpointKey(host, port)}\"] (this port only; \"{HostKeyPins.ConfigurationEndpointKey(host, port)}\" when bound from configuration) or SshOptions.HostKeyFingerprints[\"{host}\"] (every port), SHA256 base64, or set SshOptions.HostKeyVerification to AcceptAny in a non-production configuration to discover it with a connection test.");

	private static async Task<ShellStream> OpenShellAsync(SshClient client, DeviceTransportRequest request, CancellationToken cancellationToken)
	{
		string terminal = request.TerminalType;
		uint columns = (uint)request.TerminalColumns;
		uint rows = (uint)request.TerminalRows;

		// Opening the channel and requesting the pseudo-terminal are synchronous waits inside the library, bounded by the connection timeout.
		Task<ShellStream> open = Task.Run(() => client.CreateShellStream(terminal, columns, rows, 0, 0, SHELL_BUFFER_SIZE), CancellationToken.None);
		_ = open.ContinueWith(static task => _ = task.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
		return await open.WaitAsync(cancellationToken).ConfigureAwait(false);
	}

	private static async Task ReleaseFailedAsync(BoundedCloser closer, SshClient? client, SshTunnel? tunnel, SshConnectionContext? deviceContext)
	{
		List<IDisposable?> order = [client];
		order.AddRange(tunnel?.Resources() ?? []);
		order.Add(deviceContext);
		order.Add(tunnel?.Context);
		DisposalSequence sequence = new(order.Where(static resource => resource is not null));

		Task teardown = SshTeardown.Start(sequence, out _);
		bool finished = await closer.RunAsync(() => teardown).ConfigureAwait(false);
		if (!finished)
		{
			_ = sequence.ForceCloseRemaining(closer);
		}
	}
}
