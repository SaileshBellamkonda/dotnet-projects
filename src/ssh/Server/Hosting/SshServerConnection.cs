// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Protocol.Transport;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Handlers;
using GoldBull.Ssh.Server.Separation.Dispatch;
using GoldBull.Ssh.Server.Separation.UserProcess;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// One connection from the accepted carrier to the end of everything that ran on it: key exchange, authentication, the
/// connection protocol and teardown.
/// </summary>
/// <remarks>
/// <para>
/// The key exchange is bounded by the handshake timeout of the transport and the authentication by its own timeout, so a
/// peer that says nothing or stops in the middle is dropped. Carrier layers are set up first, within a handshake timeout
/// of their own. The client is judged by its address as soon as that is known: before the first layer, or after the last
/// one that replaces it.
/// </para>
/// <para>
/// Specification: RFC 4253 section 4; RFC 4252 section 4; RFC 4254 section 5.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Its token source has no timer and no wait handle, and plug-ins may still hold the token.")]
internal sealed partial class SshServerConnection
{
	private const int LOGGED_NAME_LENGTH = 64;

	// How long teardown waits for code of a consumer that does not come back.
	private static TimeSpan Grace => TimeSpan.FromSeconds(10);

	private readonly Lock _gate = new();
	private readonly CancellationTokenSource _abort = new();
	private readonly TaskCompletionSource _completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly List<string> _channels = [];
	private readonly SshServerSettings _settings;
	private readonly SshRefusalRecords _refusals;

	private bool _draining;

	// Set while the layers come up, where the source they name is over its rate.
	private bool _overRate;
	private SshTransport? _transport;
	private SshConnection? _connection;

	// Set while a network process serves the connection.
	private volatile SshMonitorDispatcher? _monitor;
	private readonly TaskCompletionSource<SshConnection> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private IAsyncDisposable? _listeners;

	// What holds the host keys and the login record.
	private ISshServerAuthority? _authority;
	private SshUserPrograms? _userPrograms;
	private (SshDisconnectReason Reason, string? Description)? _disconnect;

	// Only for a carrier that was handed in: somebody waits for it to authenticate.
	private readonly TaskCompletionSource<ISshConnection>? _ready;

	public SshServerConnection(SshServerSettings settings, EndPoint? remoteEndPoint, SshRefusalRecords refusals, bool served = false)
	{
		_ready = served ? new(TaskCreationOptions.RunContinuationsAsynchronously) : null;
		_settings = settings;
		_refusals = refusals;
		RemoteEndPoint = remoteEndPoint;
		Started = settings.TimeProvider.GetUtcNow();
		Work = new SshServerWork();
		Output = new SshServerOutput(settings.Logger);
		Audit = new SshServerAudit(this, settings.Audit);
		Approvals = settings.ApprovalsFor(Audit);
		Approvals.Held = HoldIdle;
	}

	public string Id { get; init; } = Guid.NewGuid().ToString("N");

	/// <summary>Gets the sessions of the server that can outlive their connection.</summary>
	public required SshServerDetachedSessions Detached { get; init; }

	/// <summary>Gets what keeps the configuration of the connection until the returned value is disposed.</summary>
	public required Func<IAsyncDisposable> Retain { get; init; }

	/// <summary>Gets whether the transport was lost and neither side said that it ends the connection.</summary>
	public bool IsTransportLost
	{
		get
		{
			lock (_gate)
			{
				return _disconnect is null && !_draining
					&& (_networkLost || _connection?.Disconnection is { SentByPeer: false, Reason: SshDisconnectReason.ConnectionLost });
			}
		}
	}

	/// <summary>Gets whether the connection protocol has ended, so that nothing of it serves a channel any more.</summary>
	public bool HasEnded
	{
		get
		{
			lock (_gate)
			{
				return _networkEnded || _connection is ISshDroppableConnection { IsEnded: true };
			}
		}
	}

	/// <summary>Counts a failed attempt against the client. A guard that fails counts nothing.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The guard is a plug-in; the refusal does not depend on it.")]
	public async ValueTask RecordFailedAttemptAsync(string method, CancellationToken cancellationToken)
	{
		SshAuthenticationAttempt attempt = new() { RemoteEndPoint = RemoteEndPoint, UserName = UserName, Method = method };

		try
		{
			await _settings.Guard
				.RecordAsync(attempt, SshServerAuthenticationDecision.Rejected, cancellationToken)
				.ConfigureAwait(false);
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			SshServerLog.PluginFailed(_settings.Logger, "attempt guard", SshServerTelemetry.ErrorType(exception));
		}
	}

	public DateTimeOffset Started { get; }

	/// <summary>Gets the address of the client: that of the accepted carrier until its layers are up.</summary>
	public EndPoint? RemoteEndPoint { get; private set; }

	/// <summary>Gets the address the client connected to, once the carrier is up.</summary>
	public EndPoint? LocalEndPoint { get; private set; }

	public SshServerSettings Settings => _settings;

	/// <summary>Gets whether the server is draining, so that no new session and no new listen request is to be taken.</summary>
	public bool Draining => Volatile.Read(ref _draining);

	/// <summary>Refuses new sessions from now on; a connection that has not authenticated ends at once.</summary>
	public void Drain()
	{
		bool early;

		lock (_gate)
		{
			_draining = true;
			early = _authority?.User is null;
		}

		if (early)
		{
			_ = DisconnectAsync(SshDisconnectReason.ByApplication, "The server is stopping.");
		}
	}

	/// <summary>Gets what takes the audit events of the connection.</summary>
	public SshServerAudit Audit { get; }

	/// <summary>Gets what decides about the requests of this connection that a policy holds.</summary>
	public SshServerApprovals Approvals { get; }

	/// <summary>Gets whether the server has operating system accounts.</summary>
	public bool RunsAsAccount => _settings.RunsAsAccount;

	/// <summary>Gets the name of the user, once there is one.</summary>
	public string? UserName => _authority?.User?.UserName;

	/// <summary>Gets what the programs of the connection write through.</summary>
	public SshServerOutput Output { get; }

	/// <summary>Gets what of a consumer is running for the connection.</summary>
	public SshServerWork Work { get; }

	/// <summary>Gets what the middleware of the connection carry from stage to stage.</summary>
	public SshMiddlewareItems Items { get; } = new();

	/// <summary>Gets what the programs of a session with an endpoint of its own get, by the end of the session.</summary>
	public ConditionalWeakTable<Task, IReadOnlyDictionary<string, string>> SessionVariables { get; } = [];

	/// <summary>Gets the user. It is set before the connection protocol starts.</summary>
	public SshAuthenticatedUser User => _authority?.User ?? throw new InvalidOperationException("Nobody has authenticated.");

	/// <summary>
	/// Gets what runs shells and commands as the account of the login, where the server has operating system accounts.
	/// </summary>
	/// <value><see langword="null"/> when there is no login to an account, and then nothing is run.</value>
	public SshUserPrograms? UserPrograms
	{
		get
		{
			lock (_gate)
			{
				if (_userPrograms is null && _authority is SshInProcessAuthority { AccountLogin: { } login })
				{
					_userPrograms = new SshUserPrograms(
						login,
						User,
						_settings.ServerName,
						() => _ = DisconnectAsync(SshDisconnectReason.ByApplication, description: null),
						reason => SshServerLog.ProgramNotStarted(_settings.Logger, Id, reason));
				}

				return _userPrograms;
			}
		}
	}

	/// <summary>Takes what decides for the connection where the connection protocol does not run here.</summary>
	public void Hold(ISshServerAuthority authority)
	{
		lock (_gate)
		{
			_authority = authority;
		}
	}

	/// <summary>Gets what decides and owns what the client asks for. It is there once a user is.</summary>
	public ISshServerAuthority Authority => _authority ?? throw new InvalidOperationException("Nobody has authenticated.");

	/// <summary>Gets why the connection ended, as far as anybody said.</summary>
	public SshDisconnectReason? EndedBy
	{
		get
		{
			lock (_gate)
			{
				return _disconnect?.Reason ?? _connection?.Disconnection?.Reason;
			}
		}
	}

	/// <summary>Gets a task that completes when the connection and what ran on it are gone.</summary>
	public Task Completed => _completed.Task;

	/// <summary>Gets a task with the connection once the client has authenticated; only for a carrier that was handed in.</summary>
	public Task<ISshConnection> Ready => _ready?.Task ?? throw new InvalidOperationException("Nobody waits for this connection.");

	public SshServerConnectionInfo Describe()
	{
		lock (_gate)
		{
			return new SshServerConnectionInfo
			{
				ConnectionId = Id,
				Started = Started,
				RemoteEndPoint = RemoteEndPoint,
				User = _authority?.User,
				Channels = [.. _channels],
			};
		}
	}

	public void ChannelOpened(string channelType)
	{
		lock (_gate)
		{
			_channels.Add(channelType);
		}
	}

	public void ChannelClosed(string channelType)
	{
		lock (_gate)
		{
			_ = _channels.Remove(channelType);
		}
	}

	/// <summary>Asks the connection to end; it does not wait for that.</summary>
	public async Task DisconnectAsync(SshDisconnectReason reason, string? description)
	{
		SshConnection? connection;
		SshTransport? transport;

		lock (_gate)
		{
			_disconnect ??= (reason, description);
			connection = _connection;
			transport = _transport;
		}

		if (connection is not null)
		{
			await connection.DisconnectAsync(reason, description).ConfigureAwait(false);

			return;
		}

		if (transport is not null)
		{
			await transport.DisconnectAsync(reason, description).ConfigureAwait(false);
		}

		await _abort.CancelAsync().ConfigureAwait(false);
	}

	/// <summary>Sends the client a global request, once the connection protocol has started.</summary>
	/// <remarks>For a network process, which is asked by the server's process.</remarks>
	public async ValueTask<SshRequestReply> SendGlobalRequestAsync(SshRequest request, CancellationToken cancellationToken = default)
	{
		// Completed by then in all but the moment after the login, so that requests keep their order.
		SshConnection connection = await _started.Task.WaitAsync(cancellationToken).ConfigureAwait(false);

		return await connection.SendGlobalRequestAsync(request, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Marks the connection as gone, once whoever lists it no longer does.</summary>
	public void Complete() => _completed.TrySetResult();

	/// <summary>Serves the connection until it has ended. It does not throw.</summary>
	/// <param name="carrier">The accepted carrier, which this method owns.</param>
	/// <param name="slot">The place among the unauthenticated, given back at authentication or at the end.</param>
	/// <returns>A <see cref="Task"/> that completes when nothing of the connection is left.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One connection's failure never reaches another or the listener.")]
	public async Task RunAsync(ISshCarrier carrier, SshUnauthenticatedSlots.Slot slot)
	{
		ISshCarrier? unused = carrier;
		bool layering = false;
		bool recorded = false;
		SshDisconnectReason? endedBy = null;

		// Set where only the network process said why the connection ended.
		bool reported = false;

		// A connection is no part of whatever was traced where the server started.
		Activity.Current = null;
		using SshServerOperation accepting = SshServerTelemetry.StartAccept(_settings.TimeProvider);

		try
		{
			(SshDisconnectReason? Refusal, bool Complete) setUp;
			layering = _settings.CarrierLayers.Count > 0;

			// A layer that fails disposes what it was given; disposing the accepted carrier again does nothing.
			(carrier, setUp.Refusal, setUp.Complete) = await SetUpAsync(carrier, slot).ConfigureAwait(false);
			layering = false;
			unused = carrier;
			LocalEndPoint = carrier.LocalEndPoint;
			SshDisconnectReason? refusal = setUp.Refusal;

			if (refusal is null)
			{
				SshMiddlewareResult passed = await SshServerRequestPipeline.PassConnectionAsync(
					this,
					async token => recorded = await Audit.RecordAsync(SshAuditEventTypes.CONNECTION, SshAuditOutcome.Success, cancellationToken: token)
						.ConfigureAwait(false),
					_abort.Token).ConfigureAwait(false);
				refusal = recorded ? null : SshDisconnectReason.ByApplication;

				// A refusal of a middleware is no failed attempt of the client, which the guard is not told of.
				if (passed.Outcome != SshMiddlewareOutcome.Allowed)
				{
					_ = await Audit.RecordAsync(
						Refused(SshDisconnectReason.ByApplication) with { Properties = SshServerAudit.Named(passed.Middleware) },
						_abort.Token).ConfigureAwait(false);
				}
			}
			else if (_overRate)
			{
				// As a refusal at the accept: it took nothing from the rate, so nothing else bounds how often it comes.
				_refusals.Record(RemoteEndPoint, refusal.Value);
			}
			else
			{
				_ = await Audit.RecordAsync(Refused(refusal.Value), _abort.Token).ConfigureAwait(false);
			}

			if (refusal is SshDisconnectReason reason)
			{
				SshServerLog.Refused(_settings.Logger, RemoteEndPoint?.ToString(), reason);
				SshServerTelemetry.CountRefused(reason);
				accepting.Refuse(reason);
				Unready(new SshDisconnectedException("The server refused the carrier.") { DisconnectReason = reason });

				// Under a layer that is not up, the carrier is only closed.
				if (setUp.Complete)
				{
					unused = null;
					await SshTransport.RefuseAsync(carrier, _settings.TransportOptions([]), reason, cancellationToken: _abort.Token)
						.ConfigureAwait(false);
				}

				return;
			}

			ISshServerAuthority authority = await CreateAuthorityAsync().ConfigureAwait(false);

			lock (_gate)
			{
				_authority = authority;
			}

			if (_settings.Separation is { } separation)
			{
				// The network process serves it; the carrier is closed with the rest at the end.
				(endedBy, reported) = await ServeSeparatedAsync(carrier, authority, separation, slot, accepting).ConfigureAwait(false);

				return;
			}

			// The transport owns the carrier from this call on, also when the call fails.
			unused = null;
			SshTransport transport = await ExchangeKeysAsync(carrier, authority).ConfigureAwait(false);

			if (!Keep(transport) || !await ExchangedAsync(transport).ConfigureAwait(false))
			{
				return;
			}

			SshAuthenticatedUser user = await AuthenticateAsync(transport, authority, slot).ConfigureAwait(false);

			// Before the connection starts, whose own work is no part of the accept.
			accepting.Succeed();
			SshServerLog.Authenticated(_settings.Logger, _settings.Redactors, Id, ForLog(user.UserName), string.Join(',', user.Methods));
			SshConnection connection = Start(transport, user, authority);
			_ = _ready?.TrySetResult(connection);
			await connection.Closed.ConfigureAwait(false);
		}
		catch (OperationCanceledException exception) when (_abort.IsCancellationRequested)
		{
			accepting.Fail(exception);
			SshServerLog.Ended(_settings.Logger, Id, _disconnect?.Reason);
		}
		catch (Exception exception) when (layering && exception is SshException or IOException or OperationCanceledException)
		{
			// A peer can bring this about as often as it likes.
			accepting.Fail(exception);
			Unready(exception);
			SshServerLog.LayerFailed(
				_settings.Logger,
				RemoteEndPoint?.ToString(),
				exception is SshCarrierException failed ? failed.Layer : null,
				SshServerTelemetry.ErrorType(exception));
		}
		catch (SshException exception)
		{
			endedBy = exception.DisconnectReason;
			accepting.Fail(exception);
			Unready(exception);
			SshServerLog.Ended(_settings.Logger, Id, exception.DisconnectReason);
		}
		catch (Exception exception)
		{
			accepting.Fail(exception);
			Unready(exception);
			SshServerLog.Failed(_settings.Logger, SshServerTelemetry.ErrorType(exception), Id);
		}
		finally
		{
			Unready(cause: null);
			await EndAsync(unused).ConfigureAwait(false);
			Output.End();

			if (recorded)
			{
				await DisconnectedAsync(
					_connection?.Disconnection?.Reason ?? _disconnect?.Reason ?? endedBy,
					reported && _disconnect is null).ConfigureAwait(false);
			}

			slot.Dispose();
		}
	}

	// Tells whoever handed the carrier in that no connection comes of it.
	private void Unready(Exception? cause) => _ = _ready?.TrySetException(cause as SshException
		?? (cause is null
			? new SshDisconnectedException("The connection ended before the client had authenticated.") { DisconnectReason = _disconnect?.Reason }
			: new SshException("The connection failed before the client had authenticated.", cause)));

	// Sets the layers up and judges the client as soon as its address is known: after the last layer that replaces it,
	// and before any that follows. The layers are part of the start of the connection, so one handshake timeout bounds
	// them all, without the time the judging takes, which has a limit of its own; a layer can be stricter by itself. A
	// refusal leaves the layers after it unmade.
	private async ValueTask<(ISshCarrier Carrier, SshDisconnectReason? Refusal, bool Complete)> SetUpAsync(
		ISshCarrier carrier,
		SshUnauthenticatedSlots.Slot slot)
	{
		IReadOnlyList<ISshCarrierLayer> layers = _settings.CarrierLayers;

		if (layers.Count == 0)
		{
			return (carrier, await JudgeAsync(carrier.RemoteEndPoint, place: null).ConfigureAwait(false), true);
		}

		TimeProvider time = _settings.TimeProvider;
		TimeSpan left = _settings.Limits.HandshakeTimeout;
		using CancellationTokenSource limit = new(left, time);
		long armed = time.GetTimestamp();
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, _abort.Token);

		try
		{
			EndPoint? judged = null;

			for (int up = 0; ; up++)
			{
				bool known = up == _settings.LayersBeforeTheClientIsKnown;

				// The end is judged again where a layer changed the address without saying that it would.
				if (known || (up == layers.Count && !Equals(carrier.RemoteEndPoint, judged)))
				{
					judged = carrier.RemoteEndPoint;

					// Where no layer names the client, the place already counts against the peer that connected.
					SshUnauthenticatedSlots.Slot? place = known && _settings.LayersNameTheClient ? slot : null;

					// The clock of the layers stands while the client is judged.
					if (left != Timeout.InfiniteTimeSpan)
					{
						left -= time.GetElapsedTime(armed);
						limit.CancelAfter(Timeout.InfiniteTimeSpan);
					}

					if (await JudgeAsync(judged, place).ConfigureAwait(false) is SshDisconnectReason reason)
					{
						return (carrier, reason, up == layers.Count);
					}

					if (left != Timeout.InfiniteTimeSpan)
					{
						armed = time.GetTimestamp();
						limit.CancelAfter(left > TimeSpan.Zero ? left : TimeSpan.Zero);
					}
				}

				if (up == layers.Count)
				{
					return (carrier, null, true);
				}

				carrier = await layers[up].AcceptAsync(carrier, either.Token).ConfigureAwait(false);
			}
		}
		catch
		{
			// What the layers made so far is closed with them.
			await EndPartAsync(carrier).ConfigureAwait(false);

			throw;
		}
	}

	// From here on lists, limits, policies, lockout and logs see the client the layers name, not who connected.
	private async ValueTask<SshDisconnectReason?> JudgeAsync(EndPoint? named, SshUnauthenticatedSlots.Slot? place)
	{
		EndPoint? client = SshSourceAddress.Unmapped(named);

		lock (_gate)
		{
			RemoteEndPoint = client;
		}

		if (!_settings.Addresses.Admits(client))
		{
			// Gap OPS-G14.
			return SshDisconnectReason.HostNotAllowedToConnect;
		}

		if (place is not null && !place.TryName(client, out _overRate))
		{
			// Gaps TRN-G34, OPS-G14.
			return SshDisconnectReason.TooManyConnections;
		}

		return await _settings.Admission.AdmitsAsync(client, _abort.Token).ConfigureAwait(false)
			? null
			: SshDisconnectReason.HostNotAllowedToConnect;
	}

	// The name is what a client sent, so it is escaped and cut for the log.
	private static string ForLog(string userName) =>
		SshPeerText.ForLog(userName.Length <= LOGGED_NAME_LENGTH ? userName : string.Concat(userName.AsSpan(0, LOGGED_NAME_LENGTH), "..."));

	private async Task<SshAuthenticatedUser> AuthenticateAsync(
		SshTransport transport,
		ISshServerAuthority authority,
		SshUnauthenticatedSlots.Slot slot)
	{
		using Activity? span = SshServerTelemetry.StartAuthentication();

		try
		{
			// Before the client can act on its success: the list names its user by then, and its place among the
			// unauthenticated is free for its next connection.
			SshAuthenticatedUser user = await authority.AuthenticateAsync(
				new SshTransportConversation(transport),
				_ => slot.Dispose(),
				_abort.Token).ConfigureAwait(false);
			_ = span?.SetTag("ssh.auth.method", string.Join(',', user.Methods));

			return user;
		}
		catch (Exception exception)
		{
			SshServerTelemetry.Fail(span, SshServerTelemetry.ErrorType(exception), (exception as SshException)?.DisconnectReason);

			throw;
		}
	}

	// False when the connection was asked to end during the key exchange.
	private bool Keep(SshTransport transport)
	{
		lock (_gate)
		{
			_transport = transport;

			return _disconnect is null;
		}
	}

	// With accounts the endpoint of a session is made by the process of the account, so the handler of the feature, which
	// would make it here, is not run.
	private SshServerAccountForwarding? AccountForwarding(ISshChannelRequestHandler handler) =>
		_settings.RunsAsAccount && handler.ChannelType == SshChannelTypes.SESSION
			&& _settings.AccountForwardings.FirstOrDefault(item => item.RequestName == handler.RequestName) is { } forwarding
				? new SshServerAccountForwarding(this, forwarding)
				: null;

	/// <summary>Keeps the connection from ending as idle until what is returned is disposed.</summary>
	/// <returns>What ends the hold, or <see langword="null"/> before there is anything that could be idle.</returns>
	public ISshIdleHold? HoldIdle()
	{
		SshConnection? connection;

		lock (_gate)
		{
			connection = _connection;
		}

		// With a network process there is no connection here, and the monitor has idle limits of its own.
		return connection?.HoldIdle(_settings.ApprovalTimeout) ?? _monitor?.HoldIdle(_settings.ApprovalTimeout);
	}

	private SshConnection Start(SshTransport transport, SshAuthenticatedUser user, ISshServerAuthority authority)
	{
		SshServerForwardingListeners listeners = new(this);
		_listeners = authority.Listeners;
		SshConnectionOptions options = new()
		{
			Limits = _settings.Limits,
			TimeProvider = _settings.TimeProvider,
			UserName = user.UserName,
			ChannelHandlers = SshServerChannels.Create(this),
			Subsystems = [.. _settings.Subsystems.Select(subsystem => new SshAuthorizedSubsystem(this, subsystem))],
			ChannelRequestHandlers =
			[
				.. _settings.ChannelRequestHandlers.Select(handler => (ISshChannelRequestHandler?)AccountForwarding(handler)
					?? new SshAuthorizedRequestHandler(this, handler)),
			],
			GlobalRequestHandlers = listeners.Handlers(
			[
				.. _settings.GlobalRequestHandlers.Select(handler => new SshAuthorizedGlobalRequestHandler(this, handler)),
			]),
		};
		SshServerHookSessions hooks = _settings.Hooks.Attach(
			authority.HostPublicKeys, authority, options, handler => new SshAuthorizedGlobalRequestHandler(this, handler), _settings.Logger);
		SshConnection connection;
		(SshDisconnectReason Reason, string? Description)? asked;

		// Started under the lock, so that a request that is held at once finds the connection to hold.
		lock (_gate)
		{
			connection = SshConnection.Start(transport, options);
			_connection = connection;
			asked = _disconnect;
		}

		if (asked is (SshDisconnectReason reason, var description))
		{
			_ = connection.DisconnectAsync(reason, description).AsTask();
		}

		hooks.Start(connection, Work);
		_ = _started.TrySetResult(connection);

		return connection;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Teardown goes on whatever one part of it does.")]
	private async Task EndAsync(ISshCarrier? carrier)
	{
		// Each part ends on its own, so that one that fails leaves none of the others open. The listeners go with the
		// connection.
		await EndPartAsync(carrier).ConfigureAwait(false);
		await EndPartAsync(_connection).ConfigureAwait(false);
		await EndPartAsync(_listeners).ConfigureAwait(false);
		await EndPartAsync(_transport).ConfigureAwait(false);

		try
		{
			await Work.Idle.WaitAsync(Grace, _settings.TimeProvider).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			SshServerLog.LeftBehind(_settings.Logger, Id);
		}

		lock (_gate)
		{
			// The process of the account, its login and its session stay while a session that can be resumed needs them.
			_leftToSessions = _keeping > 0 && _userPrograms is not null;

			if (_leftToSessions)
			{
				return;
			}
		}

		await ReleaseAccountAsync().ConfigureAwait(false);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Teardown goes on whatever one part of it does.")]
	private async ValueTask EndPartAsync(IAsyncDisposable? part)
	{
		if (part is null)
		{
			return;
		}

		try
		{
			await part.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			SshServerLog.Failed(_settings.Logger, SshServerTelemetry.ErrorType(exception), Id);
		}
	}
}
