// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using GoldBull.NetTiller.Core.Engine;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The <see cref="INetTillerClient"/>: runs each operation as resolve, check, filters, lease, connect, operation, release.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order of a call.</b> (1) The arguments and the target are resolved against the options of the credential domain (host, port, device type, transport, identity). (2) The request is checked with
/// <see cref="Preflight"/>: a request that can never succeed fails here, before credentials are looked up and before anything is opened. The commands of the request are then shown to the command policies
/// (<see cref="ICommandPolicy"/>), in the same step, so a denied command is refused before the credentials, the
/// filters, the lease and the connection (<see cref="CommandPolicyEnforcer"/>). The actor of the call is resolved in
/// that step too: the one the target names (<see cref="DeviceTarget.Actor"/>), else the one
/// of the ambient <see cref="ActorScope"/>, else the one the <see cref="IActorProvider"/> gives; it travels on the context that the policies, the filters and the session see (<see cref="DeviceOperationContext.Actor"/>). (3) The credentials are resolved
/// (target, then the credential provider, then the options). (4) The filters run, the telemetry filter outermost, then the audit filter and the approval filter when an audit sink or an approval hook is registered, then the
/// registered <see cref="INetTillerOperationFilter"/> instances in registration order (<see cref="GovernanceServices.ComposeFilters"/>). (5) Inside the filters the client
/// takes a lease on the device from the <see cref="IDeviceLeaseCoordinator"/> (<see cref="NetTillerOptions.MaxConcurrentSessionsPerDevice"/> sessions per device, waiting up to
/// <see cref="NetTillerOptions.SessionAcquireTimeout"/>), (6) opens the session through the <see cref="IDeviceSessionFactory"/>, (7) enters enable mode when a secret is configured and the platform has one, and
/// (8) runs the operation. (9) Last, on every path including a failure and a cancellation, it closes the session (bounded by <see cref="NetTillerOptions.SessionCloseTimeout"/>) and then releases the lease.
/// </para>
/// <para>
/// <b>Connection guards.</b> When connection guards are registered (<see cref="IConnectionGuard"/>), the client asks them before every attempt to connect, after the lease of the device is taken and before the transport is created:
/// for each attempt of the connect retry, for a probe, an open and a detection, and for the shell and the file channel of a transfer. A refused attempt creates no transport and releases the lease, and the guards that allowed
/// an attempt are told how it ended. A session that the pool hands out again is not a connect, and no guard is asked about it.
/// </para>
/// <para>
/// <b>Failures.</b> A failure is reported once, as the exception it is: nothing is swallowed and nothing is wrapped. The messages of the exceptions of the core are fixed text. An exception that leaves an
/// operation is reported to the session (<see cref="DeviceSession.NoteOperationFailure"/>), which then closes without the graceful logout unless the engine declared the failure harmless.
/// <see cref="TestConnectionAsync"/> reports the failures of connecting as data; configuration problems and a refusal by a filter are thrown.
/// </para>
/// <para>
/// <b>Telemetry.</b> The telemetry filter wraps the whole call in the span and metrics of its operation; the connection itself (lease and connect) is a nested connect operation, except for a probe, which is a
/// connect as a whole. The device type and the outcome are the only tags; the endpoint goes on the span only.
/// </para>
/// <para>
/// <b>Transcripts.</b> With a <see cref="NetTillerOptions.SessionLogDirectory"/> the client creates one <see cref="FileSessionTranscriptSink"/> for its credential domain and hands it to every session it opens; the session
/// records itself (see <see cref="DeviceConnectionOptions.TranscriptSink"/>). A transcript that cannot be written fails
/// the session, so a configured log is never silently dropped (where a sink of a plugin writes next to the directory, a
/// directory that cannot be written is reported by a Warning and the call goes on, see below). The container may hand
/// the client a sink of its own
/// (<see cref="TelemetryBuilderExtensions.AddTranscriptSink{T}"/>), which is then the sink of the sessions; when several sinks, or a sink and a directory, are in use the container builds the composite that writes to all of them
/// (see <see cref="CompositeSessionTranscriptSink"/>), and a directory that cannot be written then leaves the other sinks to go on.
/// </para>
/// <para>
/// <b>Connect retry.</b> When the <see cref="IConnectRetryPolicy"/> of the credential domain allows more than one attempt (the policy of NetTiller.Core allows one; a package or a host registers another),
/// the connect step of a call (and of a probe) is repeated after a failure that the policy calls transient, while the device slot stays held; the client keeps the loop (<see cref="ConnectRetryLoop"/>) and the policy only answers.
/// With one attempt, the default, the connect is a plain call: the policy is not asked anything and no observer is created.
/// </para>
/// <para>
/// <b>Session pool.</b> With <see cref="NetTillerOptions.SessionPoolEnabled"/> the client owns a <see cref="SessionPool"/> (behind <see cref="IPooledSessions"/>) that keeps the sessions of commands and configuration sends between calls. Without it no pool object exists, no
/// timer runs, and a call opens, runs and closes its session as described above. Disposing the client closes the pooled sessions with the usual close bound (<see cref="NetTillerOptions.SessionCloseTimeout"/>).
/// An idle pooled connection holds a slot of its device, so a call that is refused its slot closes the idle ones of the device first, in the pool of this client and in every other pool of the container; see <see cref="AcquireLeaseAsync"/>. A pooled
/// session that a call is using is not idle and is never closed this way.
/// </para>
/// </remarks>
internal sealed partial class NetTillerClient : INetTillerClient, IAsyncDisposable, IDisposable
{
	private const string GENERIC = "generic";

	private readonly NetTillerOptions _options;

	private readonly string? _serviceKey;

	private readonly DeviceDriverRegistry _registry;

	private readonly DeviceConnectionResolver _resolver;

	private readonly IDeviceSessionFactory _sessions;

	private readonly IDeviceLeaseCoordinator _leases;

	private readonly NetTillerTelemetry _telemetry;

	private readonly TimeProvider _timeProvider;

	private readonly OperationPipeline _pipeline;

	private readonly ILogger? _logger;

	private readonly IConnectRetryPolicy _connectRetry;

	private readonly IFailureClassifier? _failureClassifier;

	[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The pool is internal behind an interface on purpose: it is not a seam, and the client does not name the class that implements it.")]
	private readonly IPooledSessions? _pool;

	private readonly IdleSessionRegistry _idleSessions;
	private readonly IDeviceTypeDetector _detector;

	private readonly IDeviceCapabilityRegistry _capabilities;

	private readonly ConfigNormalizer _normalizer;

	private readonly ConfigRedaction _redaction;

	// NetTillerOptions.RedactConfigSecrets, read when the client is made: what a snapshot is given is fixed at start-up like the rest of the redaction.
	private readonly bool _redactConfigSecrets;

	// The redaction that the sessions put on the device text they hand out, or null to hand it over as printed (NetTillerOptions.RedactCommandOutput, read when the client is made).
	private readonly ConfigRedaction? _outputRedaction;

	private readonly ICommandPolicy[] _commandPolicies;

	private readonly AuditOperationFilter? _audit;

	private readonly bool _approvalAvailable;

	private readonly IActorProvider? _actorProvider;

	private readonly ConnectionGuardChain? _connectionGuards;

	private readonly ISecretsContributor[] _secretsContributors;

	/// <summary>Initializes a new instance of the <see cref="NetTillerClient"/> class.</summary>
	/// <param name="options">The options of the credential domain this client serves.</param>
	/// <param name="serviceKey">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	/// <param name="registry">The driver registry that knows the device types.</param>
	/// <param name="sessions">Opens the sessions.</param>
	/// <param name="leases">Limits the sessions to one device.</param>
	/// <param name="idleSessions">The registry of the idle connections of the container, which the pools of every client and domain share.</param>
	/// <param name="telemetry">The spans, metrics and health of the client.</param>
	/// <param name="timeProvider">The time source for durations and timeouts.</param>
	/// <param name="detector">The detector of device types, which the container resolves (<see cref="IDeviceTypeDetector"/>).</param>
	/// <param name="normalizer">The normalizer that prepares the text of a configuration snapshot for its hash, which the container resolves from the driver registry and the rules that were registered.</param>
	/// <param name="connectRetry">The connect retry policy of the credential domain, which the container resolves (<see cref="IConnectRetryPolicy"/>).</param>
	/// <param name="filters">The registered operation filters, outermost first; the telemetry filter is added in front of them.</param>
	/// <param name="logger">The optional logger.</param>
	/// <param name="outputParser">The optional structured-output parser of the domain.</param>
	/// <param name="credentialProvider">The optional credential provider of the domain.</param>
	/// <param name="fileTransferProviders">The file channels the transport packages registered, in registration order; a transfer needs one that serves the connection.</param>
	/// <param name="transcriptSink">The sink that receives the transcript of every session (the container passes the sinks
	/// that were registered, joined with the file sink of the directory by <see cref="TranscriptSinkServices"/>), or
	/// <see langword="null"/> to write the files of <see cref="NetTillerOptions.SessionLogDirectory"/> when it is set (and
	/// no transcript when it is not).</param>
	/// <param name="capabilities">The capability providers that were registered, which a leased session asks for its facilities, or <see langword="null"/> for none.</param>
	/// <param name="redaction">The redaction that the rules of the container make
	/// (<see cref="ConfigRuleRegistry.CreateRedaction"/>), or <see langword="null"/> for the built-in rules only. The
	/// client adds <see cref="NetTillerOptions.SecretLinePatterns"/>, as they are now, ahead of its secret-line
	/// rules.</param>
	/// <param name="commandPolicies">The command policies that the client asks next to the preflight, in registration order, or <see langword="null"/> for none.</param>
	/// <param name="secretDecoders">The secret decoders of the credential domain (the shared ones and those of its own key), or <see langword="null"/> for none.</param>
	/// <param name="failureClassifier">The classifiers of failures of the container, which give the telemetry of an operation the category of a failure that is not an exception of NetTiller, or <see langword="null"/> for none.</param>
	/// <param name="transport">The descriptor of the session protocol the credential domain selected, or <see langword="null"/> when it selected none; the client carries it on every device and connection it resolves.</param>
	/// <param name="actorProvider">The provider of the actor of a call whose target and ambient scope name none (<see cref="IActorProvider"/>), which the container resolves, or <see langword="null"/> for none.</param>
	/// <param name="writeGate">The gate that judges the text every session of the client writes for its caller (the
	/// registered gates, composed by <see cref="GovernanceServices.ComposeWriteGate"/>), or <see langword="null"/> for
	/// none. When <see cref="NetTillerOptions.GovernanceCallTimeout"/> is set the client puts that bound on each gate
	/// (<see cref="SessionWriteGates.Bound"/>) before it hands the gate to its sessions.</param>
	/// <param name="connectionGuards">The guards that decide whether a connection may be made (<see cref="IConnectionGuard"/>), in registration order, or <see langword="null"/> for none. <see cref="NetTillerOptions.GovernanceCallTimeout"/> bounds each decision.</param>
	/// <param name="secretsContributors">The secrets contributors of the credential domain, whose secrets are masked in the text of a failure, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException"><see cref="NetTillerOptions.RedactCommandOutput"/> is on and a transcript sink was given or <see cref="NetTillerOptions.SessionLogDirectory"/> is set; the message is fixed.</exception>
	internal NetTillerClient(
		NetTillerOptions options,
		string? serviceKey,
		DeviceDriverRegistry registry,
		IDeviceSessionFactory sessions,
		IDeviceLeaseCoordinator leases,
		IdleSessionRegistry idleSessions,
		NetTillerTelemetry telemetry,
		TimeProvider timeProvider,
		IDeviceTypeDetector detector,
		ConfigNormalizer normalizer,
		IConnectRetryPolicy connectRetry,
		IEnumerable<INetTillerOperationFilter>? filters = null,
		ILogger? logger = null,
		ICliOutputParser? outputParser = null,
		IDeviceCredentialProvider? credentialProvider = null,
		IEnumerable<IDeviceCapabilityProvider<IFileTransferProvider>>? fileTransferProviders = null,
		ISessionTranscriptSink? transcriptSink = null,
		IDeviceCapabilityRegistry? capabilities = null,
		ConfigRedaction? redaction = null,
		IEnumerable<ICommandPolicy>? commandPolicies = null,
		SecretDecoders? secretDecoders = null,
		IFailureClassifier? failureClassifier = null,
		TransportDescriptor? transport = null,
		IActorProvider? actorProvider = null,
		ISessionWriteGate? writeGate = null,
		IEnumerable<IConnectionGuard>? connectionGuards = null,
		IEnumerable<ISecretsContributor>? secretsContributors = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(registry);
		ArgumentNullException.ThrowIfNull(sessions);
		ArgumentNullException.ThrowIfNull(leases);
		ArgumentNullException.ThrowIfNull(idleSessions);
		ArgumentNullException.ThrowIfNull(telemetry);
		ArgumentNullException.ThrowIfNull(timeProvider);
		ArgumentNullException.ThrowIfNull(detector);
		ArgumentNullException.ThrowIfNull(normalizer);
		ArgumentNullException.ThrowIfNull(connectRetry);

		// A recording receives the device text as the device printed it, so a client that redacts its output takes none: refused before anything is built.
		if (options.RedactCommandOutput && (transcriptSink is not null || !string.IsNullOrWhiteSpace(options.SessionLogDirectory)))
		{
			throw new InvalidOperationException(NetTillerOptionsValidator.RECORDING_WITH_REDACTION_MESSAGE);
		}

		_options = options;
		_secretsContributors = [.. secretsContributors ?? []];
		_registry = registry;
		_serviceKey = serviceKey;
		_sessions = sessions;
		_leases = leases;
		_telemetry = telemetry;
		_timeProvider = timeProvider;
		_logger = logger;
		_detector = detector;
		_capabilities = capabilities ?? ServiceProviderCapabilityRegistry.None;
		_normalizer = normalizer;
		// Fixed here: the patterns of the options are copied, so a list that is changed later changes nothing.
		_redaction = (redaction ?? ConfigRedaction.Default).WithHostPatterns(options.SecretLinePatterns);
		_redactConfigSecrets = options.RedactConfigSecrets;
		_outputRedaction = options.RedactCommandOutput ? _redaction : null;
		_commandPolicies = [.. commandPolicies ?? []];
		_actorProvider = actorProvider;
		_resolver = new DeviceConnectionResolver(options, registry, credentialProvider, timeProvider, logger, outputParser, telemetry, transcriptSink ?? CreateTranscriptSink(options, timeProvider, logger), secretDecoders, transport, SessionWriteGates.Bound(writeGate, CallBound.Of(options.GovernanceCallTimeout, timeProvider, logger)), _outputRedaction);
		_failureClassifier = failureClassifier;
		IConnectionGuard[] guards = [.. connectionGuards ?? []];
		_connectionGuards = guards.Length == 0 ? null : new ConnectionGuardChain(guards, timeProvider, options.SessionCloseTimeout, logger, failureClassifier, options.GovernanceCallTimeout);
		INetTillerOperationFilter[] chain = [.. filters ?? []];
		_audit = chain.OfType<AuditOperationFilter>().FirstOrDefault();
		_approvalAvailable = chain.OfType<ApprovalOperationFilter>().Any();
		_pipeline = new OperationPipeline([new TelemetryOperationFilter(telemetry, logger, failureClassifier), .. chain]);
		_fileTransferProviders = [.. fileTransferProviders ?? []];
		_connectRetry = connectRetry;
		_idleSessions = idleSessions;
		SessionPoolOptions poolOptions = options.ToSessionPoolOptions();
		_pool = poolOptions.Enabled ? new SessionPool(poolOptions, timeProvider, new SessionPoolTelemetry(telemetry, logger), ClosePooledAsync, _idleSessions) : null;
	}

	/// <summary>Gets whether this client keeps a session pool.</summary>
	/// <value><see langword="true"/> only when <see cref="NetTillerOptions.SessionPoolEnabled"/> was set when the client was created.</value>
	internal bool HasPool => _pool is not null;

	/// <summary>Creates the sink that writes the files of the session log directory of the options.</summary>
	/// <param name="options">The options of the credential domain.</param>
	/// <param name="timeProvider">The clock of the file names.</param>
	/// <param name="logger">The logger of the sink, or <see langword="null"/>.</param>
	/// <returns>The sink, or <see langword="null"/> when the options name no directory.</returns>
	internal static FileSessionTranscriptSink? CreateTranscriptSink(NetTillerOptions options, TimeProvider timeProvider, ILogger? logger) =>
		string.IsNullOrWhiteSpace(options.SessionLogDirectory)
			? null
			: new FileSessionTranscriptSink(new SessionTranscriptFileOptions { Directory = options.SessionLogDirectory }, timeProvider, logger);

	private ResolvedDevice ResolveAndCheck(DeviceTarget target) => _resolver.ResolveTarget(target);

	// The actor is resolved here, once for each call, after the member that was called has resolved the target and checked the request: the target, then the ambient scope, then the provider. The context that this method makes is the one the policy, the filters and
	// the session see, so they all see the same actor. A call that plans and writes nothing says so here, before the command policies are asked, so that the audit filter marks every event of it, the event of a request that a policy refuses included.
	private DeviceOperationContext CreateContext(DeviceOperationKind kind, DeviceTarget target, ResolvedDevice device, int commandCount, bool isDryRun = false, DeviceOperationAccess access = DeviceOperationAccess.Unspecified) =>
		new(kind, device.Host, device.Port, device.DeviceType, device.Identity, device.DeviceKey, _serviceKey, device.TransportName, commandCount, ActorResolver.Resolve(target.Actor, _actorProvider)) { TelemetryName = device.Transport?.TelemetryName, IsDryRun = isDryRun, Access = access };

	// The value of the protocol attribute is the one that the descriptor of the protocol of the credential domain declares; a domain without a descriptor leaves it to the name of the transport.
	private NetTillerOperationContext ConnectContext(ResolvedDevice device) =>
		new(device.Host, device.Port, device.DeviceType, device.TransportName, SessionId: null, _serviceKey, device.Transport?.TelemetryName);

	// The options of the session of a call. From here on the call knows what the text of a failure of it is masked with: the secrets of the domain and the credentials it signs in with, wherever they came from.
	private async ValueTask<DeviceConnectionOptions> ResolveConnectionAsync(DeviceOperationContext context, ResolvedDevice device, DeviceTarget target, CancellationToken cancellationToken)
	{
		DeviceConnectionOptions connection = await _resolver.ResolveConnectionAsync(device, target, cancellationToken).ConfigureAwait(false);
		context.FailureSecrets = SecretMasker.Deferred(
			_options, _secretsContributors, new DeviceCredentials(connection.Username, connection.Password, connection.PrivilegedModeSecret, connection.PrivateKey, connection.PrivateKeyPassphrase));
		connection.FailureSecrets = context.FailureSecrets;
		return connection;
	}

	private async Task<T> RunAsync<T>(
		DeviceOperationContext context,
		DeviceTarget target,
		ResolvedDevice device,
		bool enable,
		Func<DeviceSession, CancellationToken, Task<T>> body,
		CancellationToken cancellationToken)
	{
		DeviceConnectionOptions connection = await ResolveConnectionAsync(context, device, target, cancellationToken).ConfigureAwait(false);
		return await _pipeline.RunAsync<T>(
			context,
			token => new ValueTask<T>(OpenAndRunAsync(context, device, connection, enable, body, token)),
			cancellationToken).ConfigureAwait(false);
	}

	private async Task<T> OpenAndRunAsync<T>(
		DeviceOperationContext context,
		ResolvedDevice device,
		DeviceConnectionOptions connection,
		bool enable,
		Func<DeviceSession, CancellationToken, Task<T>> body,
		CancellationToken cancellationToken)
	{
		if (_pool is not null && IsPoolable(context.Kind))
		{
			return await RunPooledAsync(_pool, context, device, connection, enable, body, cancellationToken).ConfigureAwait(false);
		}

		(DeviceLease lease, DeviceSession session) = await AcquireAndConnectAsync(context, device, connection, cancellationToken).ConfigureAwait(false);
		try
		{
			return await RunOnSessionAsync(session, connection, context, enable, body, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			await ReleaseAsync(lease, session, device.DeviceType).ConfigureAwait(false);
		}
	}

	/// <summary>Closes the sessions the pool keeps, with the usual close bound, and stops its sweep.</summary>
	/// <returns>A task that completes when the pooled sessions are closed. It does nothing without a pool, and it never throws.</returns>
	/// <remarks>A call that is running while the client is disposed closes its session when it ends instead of pooling it. Calls made after the disposal still work; they are not pooled.</remarks>
	public async ValueTask DisposeAsync()
	{
		if (_pool is not null)
		{
			await _pool.DisposeAsync().ConfigureAwait(false);
		}
	}

	/// <summary>Closes the sessions the pool keeps, as <see cref="DisposeAsync"/> does; a client without a pool has nothing to close.</summary>
	[SuppressMessage("Usage", "VSTHRD002:Avoid problematic synchronous waits", Justification = "The synchronous Dispose exists for containers and callers that cannot await. The work runs on the thread pool, so it cannot deadlock on a synchronization context, and every close is bounded by SessionCloseTimeout.")]
	public void Dispose()
	{
		if (_pool is not null)
		{
			Task.Run(() => DisposeAsync().AsTask()).GetAwaiter().GetResult();
		}
	}

	/// <summary>Closes the session and then releases the lease, whatever the close does (it returns, or is abandoned after the close timeout): the slot is never kept.</summary>
	private async ValueTask ReleaseAsync(DeviceLease lease, DeviceSession session, string deviceType)
	{
		try
		{
			await session.DisposeAsync().ConfigureAwait(false);
		}
		finally
		{
			_telemetry.SessionClosed(deviceType);
			await lease.DisposeAsync().ConfigureAwait(false);
		}
	}
}
