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
/// An idle pooled session holds a slot of its device, so a call that never uses the pool (a caller-defined operation, a configuration retrieval, a detection, a probe, a file transfer, an open lease) first closes the idle pooled
/// sessions of its device, whatever their credentials, when it is refused its slot; see <see cref="AcquireLeaseAsync"/>. A pooled session that a call is using is not idle and is never closed this way.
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

	/// <summary>Initializes a new instance of the <see cref="NetTillerClient"/> class.</summary>
	/// <param name="options">The options of the credential domain this client serves.</param>
	/// <param name="serviceKey">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	/// <param name="registry">The driver registry that knows the device types.</param>
	/// <param name="sessions">Opens the sessions.</param>
	/// <param name="leases">Limits the sessions to one device.</param>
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
	/// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException"><see cref="NetTillerOptions.RedactCommandOutput"/> is on and a transcript sink was given or <see cref="NetTillerOptions.SessionLogDirectory"/> is set; the message is fixed.</exception>
	internal NetTillerClient(
		NetTillerOptions options,
		string? serviceKey,
		DeviceDriverRegistry registry,
		IDeviceSessionFactory sessions,
		IDeviceLeaseCoordinator leases,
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
		IEnumerable<IConnectionGuard>? connectionGuards = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(registry);
		ArgumentNullException.ThrowIfNull(sessions);
		ArgumentNullException.ThrowIfNull(leases);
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
		SessionPoolOptions poolOptions = options.ToSessionPoolOptions();
		_pool = poolOptions.Enabled ? new SessionPool(poolOptions, timeProvider, new SessionPoolTelemetry(telemetry, logger), ClosePooledAsync) : null;
	}

	/// <summary>Gets whether this client keeps a session pool.</summary>
	/// <value><see langword="true"/> only when <see cref="NetTillerOptions.SessionPoolEnabled"/> was set when the client was created.</value>
	internal bool HasPool => _pool is not null;

	/// <summary>Asks the command policies about a request of one command, and makes sure that a request that a policy wants approved has an approval hook to ask.</summary>
	/// <param name="context">The operation context of the call.</param>
	/// <param name="command">The command.</param>
	/// <returns>The exception that refuses the request, not yet thrown, or <see langword="null"/> when the request may go on.</returns>
	private DeviceUnsupportedException? Judge(DeviceOperationContext context, string command) =>
		CommandPolicyEnforcer.Check(_commandPolicies, context, command) ?? CommandPolicyEnforcer.CheckApprovalPath(context, _approvalAvailable);

	/// <summary>Asks the command policies about a request of several commands or lines, and makes sure that a request that a policy wants approved has an approval hook to ask.</summary>
	/// <param name="context">The operation context of the call.</param>
	/// <param name="commands">The commands or configuration lines, which the preflight has found to be single lines.</param>
	/// <returns>The exception that refuses the request, not yet thrown, or <see langword="null"/> when the request may go on.</returns>
	private DeviceUnsupportedException? Judge(DeviceOperationContext context, IReadOnlyList<string> commands) =>
		CommandPolicyEnforcer.Check(_commandPolicies, context, commands) ?? CommandPolicyEnforcer.CheckApprovalPath(context, _approvalAvailable);

	/// <inheritdoc/>
	public Task<CommandResult> SendCommandAsync(DeviceTarget target, string command, CommandOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(command);
		cancellationToken.ThrowIfCancellationRequested();

		ResolvedDevice device = ResolveAndCheck(target);
		Preflight.ThrowIfCommandInvalid(command);
		DeviceOperationContext context = CreateContext(DeviceOperationKind.SendCommand, target, device, commandCount: 1, isDryRun: options?.DryRun ?? false);
		if (Judge(context, command) is { } denial)
		{
			return RefuseAsync<CommandResult>(context, denial);
		}

		return RunAsync(context, target, device, enable: true, (session, token) => session.SendCommandAsync(command, options, token), cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// Sends every command, in order, over one session. A command that throws (a timeout, a lost connection, a refused line) ends the batch with that exception; the results of the commands that ran are not
	/// returned in that case. A command whose reply holds a text of <see cref="CommandOptions.FailedWhenContains"/> does not throw: its result has <see cref="CommandResult.Failed"/> set, and the batch goes on unless
	/// <see cref="CommandOptions.StopOnFailed"/> is set, which ends it after that result and returns the results of the commands that ran, the failed one last.
	/// </para>
	/// <para>No connection is made for an empty list.</para>
	/// <para>The client copies the list when the call starts: the checks, the command policies and the send all use the copy, so a change that the caller makes to its list after that, while an approval hook is still deciding for instance, has no effect.</para>
	/// <para>
	/// A command that the session write gate refuses ends the batch with a <see cref="DeviceUnsupportedException"/>, and what the exception says of the device follows what ran before it: the first command leaves the device untouched
	/// (<see cref="DeviceStateImpact.None"/>), while a command that is refused after earlier commands ran reports <see cref="DeviceStateImpact.Unknown"/>, because the engine cannot tell whether a command that ran changed the device. A dry run sends
	/// nothing, so it always reports <see cref="DeviceStateImpact.None"/>. The session is kept (a pooled one goes back to the pool) as it is after a refusal of the first command.
	/// </para>
	/// <para>
	/// With <see cref="CommandOptions.DryRun"/> every command of the batch is planned and none is sent: the policies judge the commands as they do for a send, the session still opens (a lease, the login, enable mode when a secret is
	/// configured), and each result is the planned one (<see cref="CommandResult.IsDryRun"/>, <see cref="CommandResult.PlannedText"/>).
	/// </para>
	/// </remarks>
	public Task<IReadOnlyList<CommandResult>> SendCommandsAsync(DeviceTarget target, IReadOnlyList<string> commands, CommandOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(commands);
		cancellationToken.ThrowIfCancellationRequested();

		// The call works on a copy of the list that it takes now: the checks, the policies and the send all see this copy, so a caller that changes its own list while a hook holds the approval changes nothing that is sent.
		IReadOnlyList<string> snapshot = [.. commands];

		ResolvedDevice device = ResolveAndCheck(target);
		Preflight.ThrowIfCommandsInvalid(snapshot);
		DeviceOperationContext context = CreateContext(DeviceOperationKind.SendCommands, target, device, snapshot.Count, isDryRun: options?.DryRun ?? false);
		if (Judge(context, snapshot) is { } denial)
		{
			return RefuseAsync<IReadOnlyList<CommandResult>>(context, denial);
		}

		if (snapshot.Count == 0)
		{
			return Task.FromResult<IReadOnlyList<CommandResult>>([]);
		}

		return RunAsync<IReadOnlyList<CommandResult>>(
			context,
			target,
			device,
			enable: true,
			async (session, token) =>
			{
				bool stopOnFailed = options?.StopOnFailed ?? false;
				List<CommandResult> results = new(snapshot.Count);
				foreach (string command in snapshot)
				{
					// The session notes the commands it sends, so a gate that refuses a later command of the batch reports that the earlier ones may have changed the device, and not that it is untouched.
					CommandResult result;
					try
					{
						result = await session.SendCommandAsync(command, options, token).ConfigureAwait(false);
					}
					catch (NetTillerException failure) when (session.HasSentChanges)
					{
						// The commands before this one ran, so a failure of it, before its own write too, is not one to repeat the batch after.
						failure.MarkAfterChange();
						throw;
					}

					results.Add(result);

					if (stopOnFailed && result.Failed)
					{
						break;
					}
				}

				return results;
			},
			cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// A request that can never succeed fails before the credentials are looked up, a slot is taken, or a connection is opened: a line that is not one line of printable text is refused for every device type,
	/// and the driver of the device type then refuses what its platform cannot do (<see cref="Preflight.ThrowIfConfigWouldNotPersist"/>): a change that would be lost or left inactive for want of a commit, an
	/// unusable commit comment, a save the platform does not have. The command policies (<see cref="ICommandPolicy"/>) then judge the text that is typed to the device: the lines, preceded by the <see cref="ConfigOptions.ConfigModeCommand"/> that the
	/// caller chose when the send enters configuration mode (<see cref="ConfigOptions.EnterConfigMode"/>); the command that the platform itself uses to enter configuration mode is not the caller's and is not shown. The send itself runs on one
	/// session: it enters enable mode when a secret is configured, then <see cref="DeviceSession.SendConfigAsync"/>. With <see cref="ConfigOptions.DryRun"/> the same checks and policies apply, the session still opens, and the send ends
	/// before configuration mode is entered: the result lists the planned lines (<see cref="ConfigResult.IsDryRun"/>, <see cref="ConfigResult.PlannedLines"/>) and nothing is written, committed or saved. The client copies the list of lines when the call
	/// starts: the checks, the command policies and the send all use the copy, so a change that the caller makes to its list after that, while an approval hook is still deciding for instance, has no effect.
	/// </remarks>
	public Task<ConfigResult> SendConfigAsync(DeviceTarget target, IReadOnlyList<string> commands, ConfigOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(commands);
		cancellationToken.ThrowIfCancellationRequested();

		// The call works on a copy of the lines that it takes now: the checks, the policies and the send all see this copy, so a caller that changes its own list while a hook holds the approval changes nothing that is sent.
		IReadOnlyList<string> snapshot = [.. commands];
		ConfigOptions effective = options ?? new ConfigOptions();

		// A line that is not one line of printable text is refused whatever the device type is (an unknown one included), before anything is opened.
		CommandText.ThrowIfInvalidConfigInput(snapshot, effective);

		ResolvedDevice device = ResolveAndCheck(target);
		Preflight.ThrowIfConfigWouldNotPersist(_registry.Resolve(device.DeviceType), device.DeviceType, snapshot, effective);
		DeviceOperationContext context = CreateContext(DeviceOperationKind.SendConfig, target, device, snapshot.Count, isDryRun: effective.DryRun);
		if (Judge(context, TextTypedBy(snapshot, effective)) is { } denial)
		{
			return RefuseAsync<ConfigResult>(context, denial);
		}

		return RunAsync(context, target, device, enable: true, (session, token) => session.SendConfigAsync(snapshot, options, token), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source = ConfigSource.Running, CancellationToken cancellationToken = default) =>
		GetConfigCoreAsync(target, source, options: null, cancellationToken);

	/// <inheritdoc/>
	public Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source, ConfigRetrievalOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(options);

		return GetConfigCoreAsync(target, source, options, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Configuration problems throw. Everything that goes wrong while connecting (network, authentication, host key, a busy device, no prompt) is reported with
	/// <see cref="DeviceProbeResult.Connected"/> set to <see langword="false"/>, <see cref="DeviceProbeResult.Error"/> and <see cref="DeviceProbeResult.ErrorKind"/>; a rejected host key also reports the
	/// fingerprint the device presented. A probe does not enter enable mode.
	/// </remarks>
	public Task<DeviceProbeResult> TestConnectionAsync(DeviceTarget target, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		cancellationToken.ThrowIfCancellationRequested();

		// What can never succeed is refused here, by the call itself, before a task is returned.
		ResolvedDevice device = ResolveAndCheck(target);
		DeviceOperationContext context = CreateContext(DeviceOperationKind.TestConnection, target, device, commandCount: 0);
		return TestConnectionCoreAsync(target, device, context, cancellationToken);
	}

	// The probe of a target that has passed the checks of TestConnectionAsync.
	private async Task<DeviceProbeResult> TestConnectionCoreAsync(DeviceTarget target, ResolvedDevice device, DeviceOperationContext context, CancellationToken cancellationToken)
	{
		DeviceConnectionOptions connection = await _resolver.ResolveConnectionAsync(device, target, cancellationToken).ConfigureAwait(false);
		long start = _timeProvider.GetTimestamp();

		// The failure of the probe travels through the filters as the exception it is, so that they and the telemetry see it; only an exception that the probe itself raised is turned into data here.
		Exception? probeFailure = null;
		try
		{
			return await _pipeline.RunAsync<DeviceProbeResult>(
				context,
				async token =>
				{
					try
					{
						return await ProbeAsync(context, device, connection, start, token).ConfigureAwait(false);
					}
					catch (Exception ex) when (IsProbeFailure(ex))
					{
						probeFailure = ex;
						throw;
					}
				},
				cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (probeFailure is not null && ReferenceEquals(ex, probeFailure))
		{
			DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(ex);
			DeviceHostKeyException? hostKey = ex as DeviceHostKeyException;
			if (_logger is not null)
			{
				NetTillerLog.ProbeCompleted(_logger, NetTillerTagValues.DeviceType(device.DeviceType), connected: false, NetTillerTagValues.OutcomeOf(ex));
			}

			return new DeviceProbeResult
			{
				Connected = false,
				Host = device.Host,
				Port = device.Port,
				DeviceType = device.DeviceType,
				HostKeyName = hostKey?.HostKeyName,
				HostKeyFingerprintSha256 = hostKey?.PresentedFingerprintSha256,
				Error = diagnostic.Message ?? $"The connection failed ({diagnostic.ExceptionType}).",
				ErrorKind = ex.GetType().Name,
				Duration = _timeProvider.GetElapsedTime(start),
			};
		}
	}

	/// <inheritdoc/>
	public Task<T> ExecuteAsync<T>(DeviceTarget target, Func<DeviceSession, CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(operation);
		cancellationToken.ThrowIfCancellationRequested();

		ResolvedDevice device = ResolveAndCheck(target);
		return RunAsync<T>(
			CreateContext(DeviceOperationKind.Execute, target, device, commandCount: 0),
			target,
			device,
			enable: true,
			async (session, token) =>
			{
				try
				{
					return await operation(session, token).ConfigureAwait(false);
				}
				catch (NetTillerException failure) when (session.HasSentChanges)
				{
					// The operation is the caller's own, so what it sent may have changed the device: no failure of it is one to repeat it after.
					failure.MarkAfterChange();
					throw;
				}
			},
			cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The session is a generic one (the transport follows the session protocol of the credential domain, as for every device type), and the detector runs
	/// on it (<see cref="IDeviceTypeDetector"/>). The device type of the target, or of the options, is only a hint for the detector when it is registered, and is ignored otherwise: detection does not fail for a device type
	/// it was not asked to trust. The enable mode is not entered. The session sends the Enter sequence of the target when it has one, otherwise the one that the hinted device type would send, so a router that does not take a line feed is detected when the
	/// target names it or the hint names its type; with neither, the generic driver sends a line feed.
	/// </remarks>
	public Task<DeviceTypeDetectionResult> DetectDeviceTypeAsync(DeviceTarget target, DeviceTypeDetectionOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		cancellationToken.ThrowIfCancellationRequested();

		string? hint = string.IsNullOrWhiteSpace(target.DeviceType) ? _options.DeviceType : target.DeviceType;
		DeviceTarget probe = target with { DeviceType = GENERIC, EnterSequence = DetectionEnterSequence(target, hint) };
		DeviceTypeDetectionOptions effective = options ?? new DeviceTypeDetectionOptions();

		ResolvedDevice device = ResolveAndCheck(probe);
		return RunAsync(CreateContext(DeviceOperationKind.DetectDeviceType, probe, device, commandCount: 0), probe, device, enable: false, (session, token) => _detector.DetectAsync(session, hint, effective, token), cancellationToken);
	}

	// The Enter key of the probe session, which is a generic one: the setting of the target, else what the hinted device type would send (its settings of the domain, then its driver), else nothing, and the generic driver decides.
	private string? DetectionEnterSequence(DeviceTarget target, string? hint)
	{
		if (target.EnterSequence is not null || string.IsNullOrWhiteSpace(hint))
		{
			return target.EnterSequence;
		}

		return _resolver.ResolveEnterSequence(null, hint) ?? (_registry.TryGetPlatform(hint, out PlatformDescriptor? platform) ? platform.Terminal.EnterSequence : null);
	}

	/// <summary>Reads a configuration and builds its snapshot.</summary>
	/// <param name="target">The device.</param>
	/// <param name="source">The configuration to read.</param>
	/// <param name="options">The retrieval options, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The snapshot.</returns>
	/// <remarks>
	/// A request that can never succeed fails before the credentials are looked up, a slot is taken, or a connection is opened: a keyed hash without a usable key, and a source the platform has no command for when
	/// the caller names none (<see cref="ConfigRetrievalPreflight"/>). A session protocol whose descriptor skips the preflight (<see cref="TransportDescriptor.SkipsConfigPreflight"/>) is left to its transport, which refuses the read or
	/// connects: its refusal is the more useful message and does not depend on the platform, but the options are still
	/// checked, so a keyed hash without a usable key fails before any connection for such a protocol too. The read runs on
	/// one session, with the enable mode entered when a secret is configured, and the snapshot is built from the text
	/// exactly as the device printed it
	/// (<see cref="ConfigSnapshotBuilder"/>).
	/// </remarks>
	private Task<ConfigSnapshot> GetConfigCoreAsync(DeviceTarget target, ConfigSource source, ConfigRetrievalOptions? options, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(target);
		cancellationToken.ThrowIfCancellationRequested();

		ResolvedDevice device = ResolveAndCheck(target);
		if (device.Transport is { SkipsConfigPreflight: true })
		{
			options?.ThrowIfHashKeyInvalid();
		}
		else
		{
			ConfigRetrievalPreflight.ThrowIfNotRetrievable(_registry.Resolve(device.DeviceType), device.DeviceType, source, options);
		}

		DeviceOperationContext context = CreateContext(DeviceOperationKind.GetConfig, target, device, commandCount: 1);

		// The command that the caller chose for the read is a command like any other; the built-in command of a platform is not the caller's and is not shown to the policy.
		if (options?.Command is { } readCommand && Judge(context, readCommand) is { } denial)
		{
			return RefuseAsync<ConfigSnapshot>(context, denial);
		}

		return RunAsync(
			context,
			target,
			device,
			enable: true,
			async (session, token) =>
			{
				// The text as the device printed it, whatever the session redacts: the hash is made from it, and the snapshot is redacted by its own switch.
				string text = await session.ReadConfigAsync(source, options, token).ConfigureAwait(false);
				return ConfigSnapshotBuilder.Create(text, source, session.DeviceType, _redactConfigSecrets, secretLinePatterns: null, options, _normalizer, _redaction.Redact);
			},
			cancellationToken);
	}

	// The text a configuration send types to the device, as far as the caller chose it: the command that enters configuration mode comes first, and the session types it only when it enters configuration mode and the command is not empty.
	private static IReadOnlyList<string> TextTypedBy(IReadOnlyList<string> commands, ConfigOptions options) =>
		options is { EnterConfigMode: true, ConfigModeCommand: { Length: > 0 } configModeCommand } ? [configModeCommand, .. commands] : commands;

	private static bool IsProbeFailure(Exception exception) => exception is
		(DeviceConnectionException or DeviceBusyException or DeviceReadException or DevicePromptNotFoundException or DeviceModeException)
		or IOException or SocketException;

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
	private DeviceOperationContext CreateContext(DeviceOperationKind kind, DeviceTarget target, ResolvedDevice device, int commandCount, bool isDryRun = false) =>
		new(kind, device.Host, device.Port, device.DeviceType, device.Identity, device.DeviceKey, _serviceKey, device.TransportName, commandCount, ActorResolver.Resolve(target.Actor, _actorProvider)) { TelemetryName = device.Transport?.TelemetryName, IsDryRun = isDryRun };

	// The value of the protocol attribute is the one that the descriptor of the protocol of the credential domain declares; a domain without a descriptor leaves it to the name of the transport.
	private NetTillerOperationContext ConnectContext(ResolvedDevice device) =>
		new(device.Host, device.Port, device.DeviceType, device.TransportName, SessionId: null, _serviceKey, device.Transport?.TelemetryName);

	private async Task<T> RunAsync<T>(
		DeviceOperationContext context,
		DeviceTarget target,
		ResolvedDevice device,
		bool enable,
		Func<DeviceSession, CancellationToken, Task<T>> body,
		CancellationToken cancellationToken)
	{
		DeviceConnectionOptions connection = await _resolver.ResolveConnectionAsync(device, target, cancellationToken).ConfigureAwait(false);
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

	/// <summary>Takes the slots of a call, closing the idle pooled sessions of the device first when a call that never uses the pool is refused because they hold the slots.</summary>
	/// <param name="kind">The kind of the call.</param>
	/// <param name="device">The device the call is for.</param>
	/// <param name="slots">How many slots the call needs.</param>
	/// <param name="leaseTtl">How long the lease lasts without renewal, or <see langword="null"/> for the default.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the slots and for the closes. Cancelling it ends the wait at once and leaves the closes to finish on their own, each bounded by <see cref="NetTillerOptions.SessionCloseTimeout"/>.</param>
	/// <returns>A task that returns the lease.</returns>
	/// <exception cref="DeviceBusyException">No slot became free within <see cref="NetTillerOptions.SessionAcquireTimeout"/>, after the idle pooled sessions of the device were closed when there were any.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	/// <remarks>
	/// <para>
	/// <b>Policy.</b> A call of a kind that takes part in the pool (<see cref="IsPoolable"/>), and a call for a device without an idle pooled session, take the slots as they always did. Otherwise the client first asks without
	/// waiting. If the slots are free it takes them and closes nothing. If it is refused, an idle pooled session of the device may hold the slots, so the client closes the idle pooled sessions of the device, whatever their
	/// credentials, and asks once more with the usual wait. A session that a pooled call is using is not idle and is never closed; neither are the idle sessions of another device. The sessions are closed through the pool
	/// (<see cref="SessionPoolEviction.DeviceSlot"/>), so the pool instruments and the log of the pool report each close once. This is the policy the pool applies to its own calls when they find no usable session.
	/// </para>
	/// <para>
	/// <b>Why ask first, without waiting.</b> Asking with the usual wait and closing the idle sessions only after a refusal would work, but it would make every such call wait up to
	/// <see cref="NetTillerOptions.SessionAcquireTimeout"/> for a slot that an idle session never gives up, and the refusal would count as a busy rejection in the lease check of the health. Closing the idle sessions before
	/// every such call, with no question asked, would close sessions that a free slot makes unnecessary. The question is marked as a probe (<see cref="DeviceLeaseRequest.IsProbe"/>), which the health counters do not count.
	/// </para>
	/// <para>
	/// <b>Failure policy.</b> The request asks its coordinator what to do when a lease store behind it cannot be reached (<see cref="FailurePolicyOf"/>): a call that only reads continues under the limit of the local process, and every
	/// other call is refused. A coordinator that keeps its leases in the process has no store to lose and ignores the policy.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	private async ValueTask<DeviceLease> AcquireLeaseAsync(DeviceOperationKind kind, ResolvedDevice device, int slots, TimeSpan? leaseTtl, CancellationToken cancellationToken)
	{
		DeviceLeaseRequest request = new()
		{
			Key = device.Identity,
			Slots = slots,
			Capacity = _options.MaxConcurrentSessionsPerDevice,
			WaitTimeout = _options.SessionAcquireTimeout,
			Ttl = leaseTtl ?? DeviceLeaseRequest.DefaultTtl,
			FailurePolicy = FailurePolicyOf(kind),
		};

		if (_pool is not null && !IsPoolable(kind) && _pool.HasIdleSessionsOf(device.Identity))
		{
			try
			{
				return await _leases.AcquireAsync(request with { WaitTimeout = TimeSpan.Zero, IsProbe = true }, cancellationToken).ConfigureAwait(false);
			}
			catch (DeviceBusyException)
			{
				await _pool.CloseIdleSessionsOfAsync(device.Identity).AsTask().WaitAsync(cancellationToken).ConfigureAwait(false);
			}
		}

		return await _leases.AcquireAsync(request, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Gets what a lease coordinator that keeps its leases in a store does when the store cannot be reached: the
	/// operations that only read (a configuration read, a probe, a detection of the device type) continue under the limit
	/// of the local process, and every other operation is refused, because it can change the device.</summary>
	/// <remarks>A command is refused too, as it can be any command; so is a session that the caller opens and holds, and an operation of the caller's own, whose effect the client cannot know.</remarks>
	private static DeviceLeaseFailurePolicy FailurePolicyOf(DeviceOperationKind kind) =>
		kind is DeviceOperationKind.GetConfig or DeviceOperationKind.TestConnection or DeviceOperationKind.DetectDeviceType
			? DeviceLeaseFailurePolicy.FailOpen
			: DeviceLeaseFailurePolicy.FailClosed;

	/// <summary>Gets whether the session of an operation may be kept for the next call: the operations that send commands
	/// or configuration lines and leave the shell where they found it. Every other operation (a caller-defined operation, a
	/// probe, a configuration read, a file transfer, a detection) never shares a session.</summary>
	private static bool IsPoolable(DeviceOperationKind kind) => kind is DeviceOperationKind.SendCommand or DeviceOperationKind.SendCommands or DeviceOperationKind.SendConfig;

	/// <summary>Runs an operation on a pooled session (or on a new one the pool keeps), and gives the session back: kept when the operation ended well and the session can serve another call, closed otherwise.</summary>
	/// <remarks>A call that the session write gate refused before it wrote anything (the refusal reports
	/// <see cref="DeviceStateImpact.None"/> and left a denial on the context of the call) ended well as far as the session
	/// is concerned: nothing was sent, so the session is kept, and a stream of refused writes is not a stream of logins. A
	/// command of a batch that is refused after earlier commands ran (the session notes the commands it sent, see
	/// <see cref="DeviceSession.HasSentCommands"/>) reports <see cref="DeviceStateImpact.Unknown"/> and is kept as well:
	/// the commands that ran ended at their prompt, as those of a batch that completes do, and the refused one wrote
	/// nothing. The pool still closes a session that cannot serve another call.</remarks>
	private async Task<T> RunPooledAsync<T>(
		IPooledSessions pool,
		DeviceOperationContext context,
		ResolvedDevice device,
		DeviceConnectionOptions connection,
		bool enable,
		Func<DeviceSession, CancellationToken, Task<T>> body,
		CancellationToken cancellationToken)
	{
		PoolKey key = pool.KeyOf(device, connection);
		PooledSession pooled = await pool.AcquireAsync(key, token => AcquireAndConnectAsync(context, device, connection, token), cancellationToken).ConfigureAwait(false);
		bool succeeded = false;
		try
		{
			T result = await RunOnSessionAsync(pooled.Session, connection, context, enable, body, cancellationToken).ConfigureAwait(false);
			succeeded = true;
			return result;
		}
		catch (DeviceUnsupportedException refusal) when (context.DenialReasonCode is not null && (refusal.DeviceStateImpact == DeviceStateImpact.None || pooled.Session.HasSentCommands))
		{
			succeeded = true;
			throw;
		}
		finally
		{
			await pool.ReleaseAsync(pooled, succeeded).ConfigureAwait(false);
		}
	}

	/// <summary>Closes a pooled session and releases its device slot: the close delegate of the pool.</summary>
	private ValueTask ClosePooledAsync(PooledSession pooled) => ReleaseAsync(pooled.Lease, pooled.Session, pooled.Key.DeviceType);

	private async Task<DeviceProbeResult> ProbeAsync(DeviceOperationContext context, ResolvedDevice device, DeviceConnectionOptions connection, long start, CancellationToken cancellationToken)
	{
		(DeviceLease lease, DeviceSession session) = await AcquireAndConnectAsync(context, device, connection, cancellationToken).ConfigureAwait(false);
		try
		{
			string prompt = await session.FindPromptAsync(cancellationToken).ConfigureAwait(false);
			DeviceConnectionDetails? details = session.ConnectionDetails;
			if (_logger is not null)
			{
				NetTillerLog.ProbeCompleted(_logger, NetTillerTagValues.DeviceType(device.DeviceType), connected: true, NetTillerTelemetryNames.OUTCOME_SUCCESS);
			}

			return new DeviceProbeResult
			{
				Connected = true,
				Host = device.Host,
				Port = device.Port,
				DeviceType = device.DeviceType,
				Prompt = session.Emit(prompt),
				ServerVersion = details?.ServerVersion,
				HostKeyName = details?.HostKeyName,
				HostKeyFingerprintSha256 = details?.HostKeyFingerprintSha256,
				Duration = _timeProvider.GetElapsedTime(start),
			};
		}
		finally
		{
			await ReleaseAsync(lease, session, device.DeviceType).ConfigureAwait(false);
		}
	}

	/// <summary>Takes the lease of the device and opens the session, as one connect operation of the telemetry (a probe and an open are a connect as a whole, so they add none of their own).</summary>
	private async Task<(DeviceLease Lease, DeviceSession Session)> AcquireAndConnectAsync(DeviceOperationContext context, ResolvedDevice device, DeviceConnectionOptions connection, CancellationToken cancellationToken, TimeSpan? leaseTtl = null)
	{
		using NetTillerOperationScope? scope = context.Kind is DeviceOperationKind.TestConnection or DeviceOperationKind.Open
			? null
			: _telemetry.StartOperation(NetTillerOperation.Connect, ConnectContext(device), _logger);
		DeviceLease? lease = null;
		try
		{
			lease = await AcquireLeaseAsync(context.Kind, device, slots: 1, leaseTtl, cancellationToken).ConfigureAwait(false);
			DeviceSession session = await ConnectAsync(context, device, connection, scope, cancellationToken).ConfigureAwait(false);
			_telemetry.SessionOpened(device.DeviceType);
			if (session.TranscriptSessionId is { } sessionId)
			{
				scope?.SessionOpened(sessionId);
			}

			scope?.Succeeded();
			return (lease, session);
		}
		catch (Exception ex)
		{
			scope?.Failed(ex, _failureClassifier);
			if (lease is not null)
			{
				await lease.DisposeAsync().ConfigureAwait(false);
			}

			throw;
		}
	}

	/// <summary>Opens the session: one plain call by default, repeated after a transient failure when <see cref="IConnectRetryPolicy.MaxAttempts"/> is above one. Every attempt is asked of the connection guards first.</summary>
	private Task<DeviceSession> ConnectAsync(DeviceOperationContext context, ResolvedDevice device, DeviceConnectionOptions connection, NetTillerOperationScope? scope, CancellationToken cancellationToken)
	{
		Func<CancellationToken, Task<DeviceSession>> attempt = Guarded(context, device, connection, ConnectionPurpose.Session, Math.Max(_connectRetry.MaxAttempts, 1), token => ConnectSessionAsync(connection, token));
		return _connectRetry.MaxAttempts <= 1
			? attempt(cancellationToken)
			: ConnectRetryLoop.RunAsync(_connectRetry, _timeProvider, attempt, ConnectRetryLoop.CreateObserver(_connectRetry, _telemetry, device.DeviceType, scope?.Activity, _logger, cancellationToken), cancellationToken);
	}

	// The redaction of the output is put on the session itself as well as on the options, so that a session factory that makes options of its own still gives sessions that hand out redacted text.
	private Task<DeviceSession> ConnectSessionAsync(DeviceConnectionOptions connection, CancellationToken cancellationToken) =>
		_outputRedaction is { } redaction ? ConnectRedactedAsync(connection, redaction, cancellationToken) : _sessions.ConnectAsync(connection, cancellationToken);

	private async Task<DeviceSession> ConnectRedactedAsync(DeviceConnectionOptions connection, ConfigRedaction redaction, CancellationToken cancellationToken)
	{
		DeviceSession session = await _sessions.ConnectAsync(connection, cancellationToken).ConfigureAwait(false);

		// A factory that makes options of its own can give the session a recording, which gets the text as printed: such a session is closed and not handed out.
		if (session.TranscriptSessionId is not null)
		{
			await session.DisposeAsync().ConfigureAwait(false);
			throw new DeviceUnsupportedException(NetTillerOptionsValidator.RECORDING_WITH_REDACTION_MESSAGE);
		}

		session.RedactOutputWith(redaction);
		return session;
	}

	// The connection guards of the container run here, in the client and not in the session factory, so that they also guard a factory that the application replaced, and see what the factory never sees: the device key, the credential
	// domain, the actor and the number of the attempt. The delegate that comes back makes one attempt each time it is called (the connect retry calls it once for every attempt, and the number counts them); without a guard it is the
	// connect itself, and nothing is allocated for the guards.
	private Func<CancellationToken, Task<T>> Guarded<T>(DeviceOperationContext context, ResolvedDevice device, DeviceConnectionOptions connection, ConnectionPurpose purpose, int maxAttempts, Func<CancellationToken, Task<T>> connect)
	{
		if (_connectionGuards is not { } guards)
		{
			return connect;
		}

		PolicyContext operation = PolicyContext.From(context);
		string fingerprint = CredentialFingerprints.Of(device, connection);
		int number = 0;
		return token => guards.ConnectAsync(new ConnectionAttempt { Operation = operation, Number = ++number, MaxAttempts = maxAttempts, Purpose = purpose, CredentialFingerprint = fingerprint }, connect, token);
	}

	// A connect that is not repeated: attempt 1 of 1, as the connection of a transfer is.
	private Task<T> ConnectOnceAsync<T>(DeviceOperationContext context, ResolvedDevice device, DeviceConnectionOptions connection, ConnectionPurpose purpose, Func<CancellationToken, Task<T>> connect, CancellationToken cancellationToken) =>
		Guarded(context, device, connection, purpose, maxAttempts: 1, connect)(cancellationToken);

	// The session serves the operation for the duration of the body: the slot shows it the context of this call (the actor above all), and is cleared on every path, including a failure and a cancellation, before a pooled session
	// is given back, so a pooled session never shows the next call the actor of this one.
	private static async Task<T> RunOnSessionAsync<T>(
		DeviceSession session,
		DeviceConnectionOptions connection,
		DeviceOperationContext context,
		bool enable,
		Func<DeviceSession, CancellationToken, Task<T>> body,
		CancellationToken cancellationToken)
	{
		session.BeginOperation(context);
		try
		{
			if (enable && !string.IsNullOrEmpty(connection.PrivilegedModeSecret) && session.SupportsEnableMode)
			{
				_ = await session.EnableAsync(cancellationToken).ConfigureAwait(false);
			}

			return await body(session, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			// A cancelled or failed operation may have interrupted a command: the session decides (see DeviceSession.IsShellStateKnown) whether its disposal still logs out gracefully or closes the
			// connection at once.
			session.NoteOperationFailure(ex);
			throw;
		}
		finally
		{
			session.EndOperation(context);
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
