// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Sessions;

using Microsoft.Extensions.Logging.Abstractions;

using ILibraryChannel = GoldBull.Ssh.Channels.ISshChannel;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// One authenticated SSH connection to a device, normally with its interactive shell: the carrier that the shell transport and the channel provider share, and the owner of everything that
/// belongs to the connection, the connection to a jump host included. A connection opened for a channel-only transport (<see cref="DeviceTransportRequest.OpenShell"/> is <see langword="false"/>) has no shell.
/// </summary>
/// <remarks>
/// <para>
/// <b>Teardown.</b> The channels are released first, which never waits, then the connection to the device and then the one to the jump host are closed. <see cref="Abort()"/> starts it and returns;
/// <see cref="DisposeAsync"/> waits for it for <see cref="DeviceTransportRequest.SessionCloseTimeout"/> and, when the time elapses, abandons the wait (the abandoned close is counted and logged by the
/// <see cref="BoundedCloser"/>) and drops both connections without a farewell.
/// </para>
/// <para>
/// <b>Loss.</b> The connection watches itself. It is lost when it ends for another reason than a close on purpose (by this side or by an orderly disconnect of the server); the loss is logged once
/// with the type of the failure only, and the teardown starts.
/// </para>
/// <para>
/// <b>Channels.</b> The connection allows <see cref="ChannelBudget"/> channels at once, the shell included when there is one; the budget is enforced before the client is asked (<see cref="TryReserveChannel"/>).
/// </para>
/// </remarks>
internal sealed partial class SshConnection : IAsyncDisposable
{
	private readonly Lock _gate = new();

	private readonly List<IDisposable> _resources = [];

	private readonly ISshConnection? _jump;

	private readonly CancellationTokenSource _stop;

	private readonly TaskCompletionSource _lost = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private int _openChannels;

	private int _closing;

	private int _lossReported;

	private Task? _teardown;

	private Task? _disposeTask;

	private SshConnection(
		ISshConnection client,
		ISshRemoteProgram? shell,
		ISshConnection? jump,
		CancellationTokenSource stop,
		SshConnectionContext deviceContext,
		BoundedCloser closer,
		DeviceTransportRequest request,
		int channelBudget)
	{
		Client = client;
		Shell = shell;
		_jump = jump;
		_stop = stop;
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
			ServerVersion = (client as ISshServerIdentificationSource)?.ServerIdentification,
			HostKeyName = deviceContext.HostKeyName,
			HostKeyFingerprintSha256 = deviceContext.HostKeyFingerprintSha256,
		};
	}

	/// <summary>Gets the connection of the client to the device.</summary>
	/// <value>The library connection; valid until the teardown starts.</value>
	internal ISshConnection Client { get; }

	/// <summary>Gets the interactive shell.</summary>
	/// <value>The shell started with the pseudo-terminal of the request, or <see langword="null"/> for a connection opened without a shell.</value>
	internal ISshRemoteProgram? Shell { get; }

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

	/// <summary>Gets the teardown, once it has started.</summary>
	/// <value>The task, or <see langword="null"/> before the teardown started. For tests that prove the teardown ends.</value>
	internal Task? CloseTask => Volatile.Read(ref _teardown);

	/// <summary>Gets a task that completes when the connection was found to be lost.</summary>
	/// <value>It does not fail, and never completes for a connection that is closed on purpose.</value>
	internal Task Lost => _lost.Task;

	/// <summary>Gets whether the connection sends keep-alive traffic.</summary>
	/// <value><see langword="true"/> when the options ask for it.</value>
	internal bool SendsKeepAlive { get; private set; }

	/// <summary>Gets whether the teardown has started.</summary>
	/// <value><see langword="true"/> once <see cref="Abort()"/> or <see cref="DisposeAsync"/> was called, or a failure started the teardown.</value>
	internal bool IsClosing => Volatile.Read(ref _closing) != 0;

	/// <summary>Gets whether the connection is open.</summary>
	/// <value><see langword="true"/> while the teardown has not started and the connection has not ended.</value>
	internal bool IsConnected => !IsClosing && !HasEnded(Client);

	/// <summary>Gets the number of channels that are open, the shell included.</summary>
	/// <value>A count from 0 (a connection without a shell and without a channel) to <see cref="ChannelBudget"/>.</value>
	internal int OpenChannels => Volatile.Read(ref _openChannels);

	/// <summary>Opens a connection to a device: the jump host when configured, the authentication, and the shell unless the request asks for none.</summary>
	/// <param name="request">What to connect to.</param>
	/// <param name="options">The SSH options of the credential domain.</param>
	/// <param name="stack">The SSH client of the credential domain.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the connection.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the open connection.</returns>
	/// <exception cref="DeviceHostKeyException">Strict verification is configured and no fingerprint is pinned for the device or the jump host (nothing was opened), or the key presented did not match.</exception>
	/// <exception cref="DeviceAuthenticationException">The credentials are missing or were refused.</exception>
	/// <exception cref="DeviceConnectTimeoutException"><see cref="DeviceTransportRequest.ConnectionTimeout"/> elapsed.</exception>
	/// <exception cref="DeviceConnectionException">The endpoint cannot be reached or the connection failed.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	/// <exception cref="InvalidOperationException">The identity hook of <see cref="SshOptions.ConfigureConnectionIdentity"/> returned no identity.</exception>
	/// <remarks>
	/// Keys are loaded and the identity hook runs before anything is opened. Everything that was created and is not handed to the returned connection is closed, bounded by the close limit, before the
	/// exception reaches the caller; so a failed attempt leaves no connection or key behind.
	/// </remarks>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership of the connections and the token source moves to the returned connection; every failure path hands them to the bounded teardown.")]
	internal static async Task<SshConnection> OpenAsync(DeviceTransportRequest request, SshOptions options, SshClientStack stack, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(stack);

		SshConnectionSettings settings = CreateSettings(request, options);
		SshJumpHostOptions? jump = Preflight(request, options);
		// One trimmed form of the host, the one the pins were looked up with.
		string host = request.Host.Trim();
		TimeProvider time = request.TimeProvider;
		ILogger logger = settings.Logger;
		TimeSpan keepAlive = options.KeepAliveInterval;

		using CancellationTokenSource timeoutSource = new(request.ConnectionTimeout, time);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
		BoundedCloser closer = new(request.SessionCloseTimeout, time, logger, host, request.Port, request.DeviceType, request.OnSessionCloseAbandoned);

		CancellationTokenSource stop = new();
		SshConnectionContext? jumpContext = null;
		SshConnectionContext? deviceContext = null;
		ISshConnection? bastion = null;
		ISshConnection? client = null;

		SshLog.ConnectionOpening(logger, host, request.Port, jump is not null);

		try
		{
			if (jump is not null)
			{
				jumpContext = SshConnectionContextFactory.Create(
					jump.Host!.Trim(),
					jump.Port,
					new SshCredentials(jump.Username?.Trim(), jump.Password, jump.PrivateKey, jump.PrivateKeyPath, jump.PrivateKeyPassphrase),
					settings,
					stack.Registry);
			}

			deviceContext = SshConnectionContextFactory.Create(
				host,
				request.Port,
				new SshCredentials(request.Username?.Trim(), request.Password, request.PrivateKey, request.PrivateKeyPath, request.PrivateKeyPassphrase),
				settings,
				stack.Registry);

			SshConnectionIdentity identity = deviceContext.Identity;
			if (jumpContext is not null)
			{
				bastion = await stack.Client.ConnectAsync(jumpContext.Identity, linked.Token).ConfigureAwait(false);
				StartKeepAlive(bastion, keepAlive, stack.TimeProvider, stop.Token);
				// Set after the identity hook ran: whatever the hook chose, a device behind a jump host is reached through it.
				identity = identity with { CarrierConnector = new SshJumpCarrierConnector(bastion) };
			}

			client = await stack.Client.ConnectAsync(identity, linked.Token).ConfigureAwait(false);
			StartKeepAlive(client, keepAlive, stack.TimeProvider, stop.Token);

			ISshRemoteProgram? shell = request.OpenShell ? await OpenShellAsync(client, stack.Sessions, request, linked.Token).ConfigureAwait(false) : null;
			SshConnection connection = new(client, shell, bastion, stop, deviceContext, closer, request, settings.MaxChannels)
			{
				SendsKeepAlive = keepAlive > TimeSpan.Zero,
			};
			connection.Watch();
			SshLog.ConnectionOpened(logger, host, request.Port);
			return connection;
		}
		catch (NetTillerException)
		{
			await ReleaseFailedAsync(closer, stop, client, bastion).ConfigureAwait(false);
			throw;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			await ReleaseFailedAsync(closer, stop, client, bastion).ConfigureAwait(false);
			// The caller's cancellation wins over whatever the interrupted step threw.
			cancellationToken.ThrowIfCancellationRequested();

			NetTillerException mapped = SshFailureMapper.MapConnectFailure(
				ex,
				host,
				request.Port,
				client is null && jumpContext is not null && bastion is null ? null : deviceContext,
				jumpContext,
				bastionOnly: jumpContext is not null && bastion is null,
				timedOut: timeoutSource.IsCancellationRequested);
			string outcome = mapped.GetType().Name;
			SshLog.ConnectFailed(logger, host, request.Port, outcome);
			throw mapped;
		}
		finally
		{
			// The keys are needed for the authentication only.
			deviceContext?.Dispose();
			jumpContext?.Dispose();
		}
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

	/// <summary>Registers a resource that is disposed, before the connection is closed, when the connection is torn down.</summary>
	/// <param name="resource">The resource; disposing it must be quick and must not wait for the connection.</param>
	/// <returns><see langword="true"/> when registered; <see langword="false"/> when the teardown has already started (the caller disposes the resource itself).</returns>
	internal bool TryRegister(IDisposable resource)
	{
		ArgumentNullException.ThrowIfNull(resource);

		lock (_gate)
		{
			if (_teardown is not null)
			{
				return false;
			}

			_resources.Add(resource);
			return true;
		}
	}

	/// <summary>Removes a resource that was disposed on its own, so the teardown does not touch it again.</summary>
	/// <param name="resource">The resource.</param>
	internal void Unregister(IDisposable resource)
	{
		ArgumentNullException.ThrowIfNull(resource);

		lock (_gate)
		{
			_ = _resources.Remove(resource);
		}
	}

	/// <summary>Tells whether a connection of the client has ended.</summary>
	/// <param name="connection">The connection.</param>
	/// <returns><see langword="true"/> from the moment the end began, before any channel of the connection fails or closes because of it.</returns>
	internal static bool HasEnded(ISshConnection connection) =>
		connection is ISshDroppableConnection droppable ? droppable.IsEnded : connection.Closed.IsCompleted;

	private static void StartKeepAlive(ISshConnection connection, TimeSpan interval, TimeProvider timeProvider, CancellationToken cancellationToken)
	{
		if (interval > TimeSpan.Zero)
		{
			_ = SshKeepAlive.RunAsync(connection, interval, timeProvider, cancellationToken);
		}
	}

	private static SshConnectionSettings CreateSettings(DeviceTransportRequest request, SshOptions options) =>
		new(
			options.MaxConcurrentChannels,
			options.AllowKeyboardInteractive,
			options.HostKeyVerification,
			new Dictionary<string, string>(options.HostKeyFingerprints, StringComparer.OrdinalIgnoreCase),
			options.ConfigureConnectionIdentity,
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

	private static async Task<ISshRemoteProgram> OpenShellAsync(ISshConnection client, ISshSessionClient sessions, DeviceTransportRequest request, CancellationToken cancellationToken)
	{
		ILibraryChannel channel = await client.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: cancellationToken).ConfigureAwait(false);
		SshSessionRequest terminal = new()
		{
			Terminal = new SshTerminalRequest
			{
				Type = request.TerminalType,
				Size = new SshTerminalSize((uint)request.TerminalColumns, (uint)request.TerminalRows),
			},
		};
		return await sessions.StartShellAsync(channel, terminal, cancellationToken).ConfigureAwait(false);
	}

	private static async Task ReleaseFailedAsync(BoundedCloser closer, CancellationTokenSource stop, ISshConnection? client, ISshConnection? bastion)
	{
		await stop.CancelAsync().ConfigureAwait(false);
		bool finished = await closer.RunAsync(() => CloseAsync(client, bastion, CancellationToken.None)).ConfigureAwait(false);
		if (finished)
		{
			stop.Dispose();
		}
		else
		{
			Drop(client, bastion);
		}
	}
}
