// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps.Internal;

/// <summary>
/// Runs one step invocation under the overall step timeout, with telemetry, failure mapping, and secret scrubbing.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="StepFailureException"/> raised by the operation passes through unchanged and is never re-wrapped. Every
/// other exception is classified (see <see cref="NetTillerFailureMapper"/>) and re-raised as a
/// <see cref="StepFailureException"/> whose reason is <c>[NT:Code] message</c>. The raw exception is never attached as the
/// inner exception: Core exceptions can carry device output, which must not reach the workflow history unscrubbed.
/// </para>
/// <para>
/// This class owns the failure log of a step (see <see cref="NetTillerStepLog"/>): one line per failed attempt, at Warning
/// for a classified failure (code, operation, device type, and the device's host and port when the call site passes the target; no exception
/// object, no stack trace, no failure message) and at Error with the
/// exception for <see cref="DeviceErrorCodes.UNKNOWN"/>. The Core client logs the failures it throws at Debug only, so nothing is
/// reported twice. A <see cref="StepFailureException"/> the operation raised itself (request validation, policy) is not logged
/// here: it is a deterministic answer to a malformed request, not an attempt that failed.
/// </para>
/// <para>
/// <b>Failure data.</b> A classified failure carries more than its code (see <see cref="NetTillerFailureInfo"/>): the category (<see cref="DeviceFailureKind"/>), whether repeating can succeed, and what the
/// failure did to the device, read from the data the NetTiller library puts on its own exceptions (<see cref="NetTillerFailureMapper.DataFor"/>). A result that reports a transport failure carries the
/// category and the retry flag, and a failure that is raised carries the code, the non-retriable flag of its code, and, for an operation that can change the device, the rollback token that
/// <c>rollbackFor</c> of <see cref="RunAsync{T}"/> chooses (<see cref="DefaultRollbackFor"/> when none is given): <see cref="NetTillerRollbackOutcome.Unknown"/> unless the library says that the failure
/// left the device untouched.
/// </para>
/// <para>
/// <b>Tracing.</b> Each run is wrapped in a span from <see cref="NetTillerTelemetry.ActivitySource"/> (see <see cref="NetTillerStepTracing"/>). The span carries the workflow instance id and the execution id as
/// attributes; the metrics of <see cref="NetTillerStepTelemetry"/> never do, because their cardinality is unbounded.
/// </para>
/// <para>
/// <b>Two cancellation sources, not one.</b> An engine that dispatches steps with <see cref="CancellationToken.None"/> leaves the step's own timeout as the only protection
/// against a hung device call. The Workflow engine injects a real <c>cancellationToken</c>-typed parameter into every step: it observes a lost
/// lease or a worker shutdown, cooperatively — it is not itself a deadline. <see cref="RunAsync{T}"/> links that
/// token with its own <see cref="NetTillerStepOptions.StepTimeout"/> deadline and, when the call then ends as cancelled or is abandoned,
/// checks the engine token first: if <em>it</em> has fired (also after the step's own limit passed, while the call was still closing), the failure is not a NetTiller classification
/// at all — it is rethrown as a fresh <see cref="OperationCanceledException"/> carrying the engine's own token, so
/// <c>StepDispatcher</c> recognizes it as an aborted work item to redeliver rather than a real step failure. Only a
/// timeout that fired with the engine token still healthy is classified: as <c>[NT:Timeout]</c> or <c>[NT:CommitOutcomeUnknown]</c>, and as <c>[NT:TimeoutAfterChange]</c> where the commands may change the device (below).
/// </para>
/// <para>
/// <b>A body that does not let go.</b> The deadline cancels the token that the body is given, and a body that observes it ends at once. A body that never looks at its token (a blocked synchronous call)
/// would keep the step for ever, so the executor stops waiting for it once the time that a cancelled Core operation needs to close its connection
/// (<see cref="NetTillerOptions.SessionCloseTimeout"/>) has passed since the deadline, and reports the timeout as for any other body. The body is abandoned, not stopped: it may still hold its session, and a failure
/// it raises later is observed and dropped.
/// </para>
/// <para>
/// The timeout is <see cref="NetTillerStepOptions.StepTimeout"/>, except for file steps, which use
/// <see cref="FileStepTimeout"/> so that it never undercuts the Core file transfer and connection timeouts. When the timeout
/// elapses during an operation that requested a commit, the commit may already have been sent, so the failure is
/// <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/> (non-retriable) instead of <see cref="DeviceErrorCodes.TIMEOUT"/>. An operation that knows how far it got
/// says so itself (<see cref="CreateLoggedTimeoutFailure"/>): a configuration push that is cut off before its last line, or before its session is open, cannot
/// have committed anything and is a plain <see cref="DeviceErrorCodes.TIMEOUT"/>.
/// </para>
/// <para>
/// <b>Commands that may change the device.</b> A retry policy reads only the code, and neither the step's own limit nor an unrecognized failure says how much was sent. So where the caller says that its commands may change the device
/// (<c>commandMayChange</c> of <see cref="RunAsync{T}"/>, which only the command steps set), the limit of the step (also on a body that never let go) and a failure that is not the library's take codes that are not repeated:
/// <see cref="DeviceErrorCodes.TIMEOUT_AFTER_CHANGE"/> for a timeout and <see cref="DeviceErrorCodes.UNKNOWN_AFTER_CHANGE"/> for an unknown failure. A failure of the library keeps the code that the state of its session gave it, except an unknown one that the library neither calls retriable nor says left the device untouched.
/// Nothing records whether anything was sent, so a limit or an unknown failure before the first command is not repeated either. A connection that is too slow stays the library's retriable <see cref="DeviceErrorCodes.TIMEOUT"/>: with the defaults, the waits for a session and for a connection end well before the step limit.
/// </para>
/// </remarks>
internal sealed class NetTillerStepExecutor
{
	internal const int MAX_FAILURE_MESSAGE_LENGTH = 1_024;

	private const string NO_EXCEPTION = "None";

	private const string NO_REGISTRY_MESSAGE = "The step executor needs a driver registry, and none was given. Register the drivers of the host through the driver configuration (ConfigureDrivers) of the NetTiller builder.";

	// CancellationTokenSource accepts at most uint.MaxValue - 1 milliseconds; int.MaxValue (about 24.8 days) stays well inside it.
	private static readonly TimeSpan _maxStepTimeout = TimeSpan.FromMilliseconds(int.MaxValue);

	// Task.WaitAsync accepts at most uint.MaxValue - 1 milliseconds too; the time to stop waiting for a body is the timeout plus the time it needs to let go.
	private static readonly TimeSpan _maxAbandonAfter = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

	private readonly NetTillerStepTelemetry _telemetry;
	private readonly TimeProvider _timeProvider;
	private readonly ILogger? _logger;
	private readonly IFailureClassifier? _classifier;
	private readonly IDeviceEndpointResolver? _endpoints;

	/// <summary>
	/// Initializes a new instance of the <see cref="NetTillerStepExecutor"/> class.
	/// </summary>
	/// <param name="options">The step options.</param>
	/// <param name="coreOptions">The Core options, whose secrets are scrubbed from every returned text.</param>
	/// <param name="telemetry">The telemetry recorder. <see langword="null"/> to use <see cref="NetTillerStepTelemetry.Default"/>.</param>
	/// <param name="timeProvider">The time provider that drives the step timeout. <see langword="null"/> to use <see cref="TimeProvider.System"/>.</param>
	/// <param name="logger">The optional logger.</param>
	/// <param name="registry">The driver registry the Core client resolves drivers with. It is required: the executor has no registry of its own to fall back to.</param>
	/// <param name="secretsContributors">The secrets contributors of the same credential domain, whose secrets (those of the SSH jump host, for example) are scrubbed too. They are asked once, here. <see langword="null"/> when the domain has none.</param>
	/// <param name="classifier">The classifiers of failures of the container (<see cref="IFailureClassifier"/>), which give the code and the data of an exception that the failure mapper does not know by type, or <see langword="null"/> for none.</param>
	/// <param name="endpoints">The endpoint resolver of the same credential domain, which says the port of a call that names none and the port the request policy compares a request with, or <see langword="null"/> when there is none, in which case no port is resolved.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="coreOptions"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException"><paramref name="registry"/> is <see langword="null"/>; the message is fixed.</exception>
	public NetTillerStepExecutor(
		NetTillerStepOptions options,
		NetTillerOptions coreOptions,
		NetTillerStepTelemetry? telemetry = null,
		TimeProvider? timeProvider = null,
		ILogger? logger = null,
		DeviceDriverRegistry? registry = null,
		IEnumerable<ISecretsContributor>? secretsContributors = null,
		IFailureClassifier? classifier = null,
		IDeviceEndpointResolver? endpoints = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(coreOptions);
		Registry = registry ?? throw new InvalidOperationException(NO_REGISTRY_MESSAGE);

		Options = options;
		CoreOptions = coreOptions;
		Scrubber = SecretScrubber.FromCredentialDomain(coreOptions, secretsContributors);
		_telemetry = telemetry ?? NetTillerStepTelemetry.Default;
		_timeProvider = timeProvider ?? TimeProvider.System;
		_logger = logger;
		_classifier = classifier;
		_endpoints = endpoints;
	}

	/// <summary>
	/// Gets the step options.
	/// </summary>
	/// <value>The options this executor was created with.</value>
	public NetTillerStepOptions Options { get; }

	/// <summary>
	/// Gets the Core options.
	/// </summary>
	/// <value>The Core options this executor was created with.</value>
	public NetTillerOptions CoreOptions { get; }

	/// <summary>
	/// Gets the driver registry.
	/// </summary>
	/// <value>The registry the Core client resolves drivers with, so that every decision the step layer takes about a device type sees the table Core will use.</value>
	public DeviceDriverRegistry Registry { get; }

	/// <summary>
	/// Gets the time provider.
	/// </summary>
	/// <value>
	/// The provider that drives the step timeout and that the step classes and the telemetry read for every duration they report, so one clock times an operation out and
	/// measures it, and a fake clock drives both.
	/// </value>
	public TimeProvider TimeProvider => _timeProvider;

	/// <summary>
	/// Gets the scrubber for the secrets of the credential domain's Core options and secrets contributors.
	/// </summary>
	/// <value>The scrubber.</value>
	public SecretScrubber Scrubber { get; }

	/// <summary>
	/// Gets the overall timeout of the file steps (upload and download).
	/// </summary>
	/// <value>
	/// The greater of <see cref="NetTillerStepOptions.StepTimeout"/> and the time a transfer can legitimately take: the wait for a
	/// session slot (when finite), the connection, the transfer itself, and what a transfer that hits its timeout still spends
	/// (<see cref="NetTillerOptions.SessionAcquireTimeout"/> + <see cref="NetTillerOptions.ConnectionTimeout"/> + <see cref="NetTillerOptions.FileTransferTimeout"/>
	/// + <see cref="NetTillerOptions.SessionCloseTimeout"/> for the bounded close of the transfer's connection + <see cref="NetTillerOptions.FileTransferCleanupTimeout"/> for the cleanup of a
	/// partial file), at most 24.8 days. It is never below the Core timeouts, so a transfer that Core would still allow, and its report of
	/// a timeout or a cancelled transfer, is not cut short by the step timeout, whatever <see cref="NetTillerStepOptions.StepTimeout"/> is.
	/// </value>
	public TimeSpan FileStepTimeout
	{
		get
		{
			// A transfer that reaches FileTransferTimeout still closes its connection (bounded by SessionCloseTimeout) and removes a partial file
			// (bounded cleanup) before it reports the timeout; the margin keeps the step timeout from replacing that report.
			TimeSpan transfer = CoreOptions.FileTransferTimeout + CoreOptions.ConnectionTimeout + CoreOptions.SessionCloseTimeout + NetTillerOptions.FileTransferCleanupTimeout;

			// Zero means "do not wait" and Timeout.InfiniteTimeSpan (-1 ms) means "without a limit": neither adds a finite wait.
			if (CoreOptions.SessionAcquireTimeout > TimeSpan.Zero)
			{
				transfer += CoreOptions.SessionAcquireTimeout;
			}

			TimeSpan effective = transfer > Options.StepTimeout ? transfer : Options.StepTimeout;
			return effective > _maxStepTimeout ? _maxStepTimeout : effective;
		}
	}

	/// <summary>
	/// Resolves the target of a request, enforcing the override policy.
	/// </summary>
	/// <param name="connection">The request's optional connection override.</param>
	/// <returns>The credential-free target (see <see cref="NetTillerRequestPolicy.ResolveTarget"/>), resolved against the registry the Core client uses.</returns>
	/// <exception cref="StepFailureException">Thrown with the <c>Unsupported</c> error code when the policy refuses the override or no host can be resolved.</exception>
	public DeviceTarget ResolveTarget(DeviceConnectionOverrideV2? connection)
		=> NetTillerRequestPolicy.ResolveTarget(connection, Options, CoreOptions, _endpoints);

	/// <summary>
	/// Resolves the device type that an operation against <paramref name="target"/> uses.
	/// </summary>
	/// <param name="target">The target.</param>
	/// <returns>The target's device type, else the configured one, else <see langword="null"/>.</returns>
	public string? ResolveDeviceType(DeviceTarget target)
	{
		ArgumentNullException.ThrowIfNull(target);
		return target.DeviceType ?? CoreOptions.DeviceType;
	}

	/// <summary>
	/// Gets the port that an operation against <paramref name="target"/> uses, as the results and the logs of the layer report it.
	/// </summary>
	/// <param name="target">The target.</param>
	/// <returns>
	/// The port that the <see cref="IDeviceEndpointResolver"/> of the credential domain resolves for <paramref name="target"/> &#8212; the port of the target, else <see cref="NetTillerOptions.Port"/>, else the default port of the session protocol of the credential domain, the
	/// same value Core itself connects on &#8212; or zero when the port is not resolved (the domain selected no protocol, or its protocol has no default port and no port is named). The layer knows no port number of its own.
	/// </returns>
	public int ReportedPort(DeviceTarget target)
	{
		ArgumentNullException.ThrowIfNull(target);
		return _endpoints is not null && _endpoints.TryResolve(target, out DeviceEndpoint? endpoint) ? endpoint.Port : 0;
	}

	/// <summary>
	/// Removes the configured secrets from <paramref name="text"/>.
	/// </summary>
	/// <param name="text">The text, or <see langword="null"/>.</param>
	/// <returns>The scrubbed text; <see langword="null"/> when <paramref name="text"/> is <see langword="null"/>.</returns>
	[return: NotNullIfNotNull(nameof(text))]
	public string? Scrub(string? text) => Scrubber.Scrub(text);

	/// <summary>
	/// Scrubs and bounds a diagnostic message for inclusion in a result or failure.
	/// </summary>
	/// <param name="message">The raw message, or <see langword="null"/>.</param>
	/// <returns>A scrubbed, single-line message of printable text and at most <see cref="MAX_FAILURE_MESSAGE_LENGTH"/> characters.</returns>
	/// <remarks>
	/// <para>
	/// A <c>[NT:</c> in the text is rewritten to <c>[NT.</c>, so text that came from a device cannot pass for the code or a token that the failure
	/// reason carries (see <see cref="NetTillerFailure"/>); the reason's own prefix is added after this call.
	/// </para>
	/// <para>
	/// Every control character is replaced by a space (see <see cref="NetTillerOutputPolicy.Bound"/>): C0 (NUL, BEL, ESC, tab, CR, LF), DEL, C1, and the Unicode
	/// line and paragraph separators. The text is device-derived (a matched error, a rejected line, a parser message), and a message travels into failure
	/// reasons, results, and logs, where an escape or OSC sequence would be interpreted by a terminal or a viewer and a line break would forge a log line.
	/// </para>
	/// </remarks>
	public string SafeMessage(string? message)
		=> NetTillerOutputPolicy.Bound(NetTillerFailure.NeutralizeMarkers(Scrubber.Scrub(message)), MAX_FAILURE_MESSAGE_LENGTH);

	/// <summary>
	/// Classifies an exception into a code and a scrubbed, bounded message.
	/// </summary>
	/// <param name="exception">The exception.</param>
	/// <param name="classify">An optional operation-specific classifier consulted before the default mapping. It returns <see langword="null"/> to defer.</param>
	/// <returns>The classified failure: the code, the scrubbed and bounded message, and the failure data (category, retry flag, impact on the device) that <see cref="NetTillerFailureMapper.DataFor"/> reads.</returns>
	public NetTillerFailureInfo Describe(Exception exception, Func<Exception, string?>? classify = null)
	{
		ArgumentNullException.ThrowIfNull(exception);

		string code = classify?.Invoke(exception) ?? NetTillerFailureMapper.CodeFor(exception, _classifier);
		NetTillerFailureMapper.FailureData data = NetTillerFailureMapper.DataFor(exception, code, _classifier);
		return new(code, SafeMessage(NetTillerFailureMapper.MessageFor(exception)), data.Kind, data.IsRetriable, data.Impact);
	}

	// A task that nobody waits for any more must not leave a failure unobserved: the failure is read, and that is all that is done with it.
	private static void ObserveLaterFault(Task abandoned) =>
		_ = abandoned.ContinueWith(
			static task => _ = task.Exception,
			CancellationToken.None,
			TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);

	private void LogFailure(string operation, string? deviceType, DeviceTarget? target, string code, Exception? exception)
	{
		if (_logger is null)
		{
			return;
		}

		string deviceTypeTag = NetTillerStepTelemetry.NormalizeDeviceType(deviceType);
		string device = target is null ? "unspecified" : $"{target.Host}:{ReportedPort(target)}";
		if ((code is DeviceErrorCodes.UNKNOWN or DeviceErrorCodes.UNKNOWN_AFTER_CHANGE) && exception is not null)
		{
			NetTillerStepLog.UnclassifiedFailure(_logger, StepLogExceptionSanitizer.ForLog(exception, Scrubber), operation, code, deviceTypeTag, device);
		}
		else
		{
			NetTillerStepLog.ClassifiedFailure(_logger, operation, code, deviceTypeTag, device, exception?.GetType().Name ?? NO_EXCEPTION);
		}
	}

	// The step abandons the call, so what it did to the device is unknown. A commit that may have been sent is not retriable until the configuration is read back;
	// a plain timeout is retriable (ForCommandsThatMayChange takes that back for commands that may change the device), and its category is the step's own (the library did not time out, the step did).
	private static NetTillerFailureInfo TimedOut(TimeSpan limit, bool commitRequested) => commitRequested
		? new(
			DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN,
			$"The step exceeded its timeout of {limit} while a commit was requested, so the commit may or may not have been applied. Verify the device configuration before retrying.",
			DeviceFailureKind.CommitOutcomeUnknown,
			IsRetriable: false,
			DeviceStateImpact.Unknown)
		: new(
			DeviceErrorCodes.TIMEOUT,
			$"The step exceeded its timeout of {limit}.",
			DeviceFailureKind.StepTimeout,
			IsRetriable: true,
			DeviceStateImpact.Unknown);

	// A retry policy reads only the code, and neither the limit of this layer nor an unrecognized failure says how much of the commands was sent, so for commands that may change the device a timeout and an unknown failure take
	// the codes that are not repeated. A failure of the library keeps its code where the library calls it retriable or says that the device was not touched.
	private static NetTillerFailureInfo ForCommandsThatMayChange(NetTillerFailureInfo info, Exception failure)
	{
		if (failure is NetTillerException library && (library.IsRetriable || library.DeviceStateImpact == DeviceStateImpact.None))
		{
			return info;
		}

		return info.Code switch
		{
			DeviceErrorCodes.TIMEOUT => info with { Code = DeviceErrorCodes.TIMEOUT_AFTER_CHANGE, IsRetriable = false },
			DeviceErrorCodes.UNKNOWN => info with { Code = DeviceErrorCodes.UNKNOWN_AFTER_CHANGE, IsRetriable = false },
			_ => info,
		};
	}

	/// <summary>
	/// Gets the rule that says what is left on the device after a failure that <see cref="RunAsync{T}"/> raises, for an operation that does not account for it itself.
	/// </summary>
	/// <param name="operation">The operation name, one of <see cref="NetTillerOperations"/>.</param>
	/// <returns>
	/// A rule that answers <see cref="NetTillerRollbackOutcome.Unknown"/> when the operation can change the device (<see cref="NetTillerOperations.OperationInfo.ChangesDevice"/>) and the library
	/// did not say that the failure left the device untouched (<see cref="DeviceStateImpact.None"/>), and <see cref="NetTillerRollbackOutcome.NotNeeded"/> otherwise. A failed save or commit therefore
	/// never reads as one that left the device alone unless the library says so; the answer comes from the failure data, never from message text.
	/// </returns>
	public static Func<NetTillerFailureInfo, NetTillerRollbackOutcome> DefaultRollbackFor(string operation)
	{
		bool changesDevice = NetTillerOperations.Find(operation) is { ChangesDevice: true };
		return info => changesDevice && info.Impact != DeviceStateImpact.None ? NetTillerRollbackOutcome.Unknown : NetTillerRollbackOutcome.NotNeeded;
	}

	/// <summary>
	/// Creates the failure that a step raises for a classified problem.
	/// </summary>
	/// <param name="code">The error code.</param>
	/// <param name="message">The raw message; it is scrubbed and bounded.</param>
	/// <param name="exceptionTypeName">The optional type name of the originating exception, attached as the failure's details.</param>
	/// <returns>A <see cref="StepFailureException"/> with a <c>[NT:Code] message</c> reason and no inner exception.</returns>
	public StepFailureException CreateFailure(string code, string? message, string? exceptionTypeName = null)
		=> NetTillerFailure.Create(code, SafeMessage(message), exceptionTypeName);

	/// <summary>
	/// Creates the failure that a step raises from inside its operation for a problem that <see cref="RunAsync{T}"/> would not see as an
	/// exception, and reports it in the failure log like every other failed attempt.
	/// </summary>
	/// <param name="operation">The operation name, one of <see cref="NetTillerOperations"/>.</param>
	/// <param name="deviceType">The device type used for the log tag, or <see langword="null"/>.</param>
	/// <param name="target">The device the operation addresses; its host and port are named in the log line.</param>
	/// <param name="code">The error code.</param>
	/// <param name="message">The raw message; it is scrubbed and bounded.</param>
	/// <param name="cause">The exception that led to the failure, or <see langword="null"/> when there is none (a rejection the device reported in a result).</param>
	/// <param name="rollback">Whether the device is back in the state it was in before the change (see <see cref="NetTillerRollbackOutcome"/>); anything but <see cref="NetTillerRollbackOutcome.NotNeeded"/> is written into the reason as a token a workflow reads.</param>
	/// <param name="rollbackAttempted">Whether rollback lines were sent. With <see cref="NetTillerRollbackOutcome.Unknown"/> it is written as the token for a rollback that was sent and did not succeed.</param>
	/// <param name="partiallyApplied">
	/// Whether the device may hold part of the change: it still holds configuration lines that it accepted and no rollback is confirmed. It is written into the reason as a token a
	/// workflow reads (see <see cref="NetTillerFailure.IsPartiallyApplied"/>).
	/// </param>
	/// <returns>A <see cref="StepFailureException"/> with a <c>[NT:Code] message</c> reason and no inner exception.</returns>
	/// <remarks>
	/// A <see cref="StepFailureException"/> that an operation raises passes through <see cref="RunAsync{T}"/> unlogged, because it
	/// normally answers a malformed request. A failure of a push that was under way (a rejected line, a lost prompt) is an attempt that failed,
	/// so the operation raises it through this method to get the one Warning line (Error and the exception for <see cref="DeviceErrorCodes.UNKNOWN"/>)
	/// that <see cref="RunAsync{T}"/> writes for every other failed attempt.
	/// </remarks>
	public StepFailureException CreateLoggedFailure(
		string operation,
		string? deviceType,
		DeviceTarget? target,
		string code,
		string? message,
		Exception? cause = null,
		NetTillerRollbackOutcome rollback = NetTillerRollbackOutcome.NotNeeded,
		bool rollbackAttempted = false,
		bool partiallyApplied = false)
	{
		LogFailure(operation, deviceType, target, code, cause);

		// A device that may hold part of the change is not in the state it was in before: the outcome can be Unknown or RolledBack, never NotNeeded.
		NetTillerRollbackOutcome outcome = partiallyApplied && rollback == NetTillerRollbackOutcome.NotNeeded ? NetTillerRollbackOutcome.Unknown : rollback;
		return NetTillerFailure.Create(code, SafeMessage(message), outcome, partiallyApplied, rollbackAttempted, cause?.GetType().FullName);
	}

	/// <summary>
	/// Creates the failure that an operation raises when the step timeout elapsed while it was running, for an operation that has to say
	/// whether the device may hold part of a change, and reports it in the failure log like <see cref="RunAsync{T}"/> does for a timeout.
	/// </summary>
	/// <param name="operation">The operation name, one of <see cref="NetTillerOperations"/>.</param>
	/// <param name="deviceType">The device type used for the log tag, or <see langword="null"/>.</param>
	/// <param name="target">The device the operation addresses; its host and port are named in the log line.</param>
	/// <param name="commitRequested">
	/// <see langword="true"/> when the operation may have sent a commit: the failure is then <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/>, exactly as
	/// <see cref="RunAsync{T}"/> reports it, and otherwise <see cref="DeviceErrorCodes.TIMEOUT"/>.
	/// </param>
	/// <param name="cause">The cancellation that the elapsed timeout caused.</param>
	/// <param name="partiallyApplied">Whether configuration lines had been accepted, so that the device may hold part of the change (see <see cref="NetTillerFailure.IsPartiallyApplied"/>).</param>
	/// <param name="note">Optional. What else the caller knows (for example that requested rollback commands could not run); it is appended to the message and scrubbed with it.</param>
	/// <param name="timeout">Optional. The timeout the operation ran under. Defaults to <see cref="NetTillerStepOptions.StepTimeout"/>.</param>
	/// <returns>
	/// A <see cref="StepFailureException"/> with the same code and message as the timeout <see cref="RunAsync{T}"/> reports, the partial token when <paramref name="partiallyApplied"/> is set, and the rollback
	/// token <see cref="NetTillerRollbackOutcome.Unknown"/> when lines were accepted or a commit may have been sent.
	/// </returns>
	/// <remarks>
	/// The timeout of the step is what cuts a push short, and the exception it leaves is a cancellation, which is not a <see cref="NetTillerException"/> and so
	/// reaches <see cref="RunAsync{T}"/> as a plain timeout that cannot know how many lines were sent. An operation that can read that count raises the timeout through
	/// this method instead, so the failure is not mistaken for one that left the device untouched. No rollback is run past the deadline, so none is claimed as having happened.
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="cause"/> is <see langword="null"/>.</exception>
	public StepFailureException CreateLoggedTimeoutFailure(
		string operation,
		string? deviceType,
		DeviceTarget? target,
		bool commitRequested,
		OperationCanceledException cause,
		bool partiallyApplied,
		string? note = null,
		TimeSpan? timeout = null)
	{
		ArgumentNullException.ThrowIfNull(cause);

		NetTillerFailureInfo info = TimedOut(timeout ?? Options.StepTimeout, commitRequested);
		LogFailure(operation, deviceType, target, info.Code, cause);

		// A push that was cut off after it wrote a line, or whose commit may have been sent, left the device in a state nobody confirmed; no rollback runs past the deadline.
		NetTillerRollbackOutcome rollback = partiallyApplied || commitRequested ? NetTillerRollbackOutcome.Unknown : NetTillerRollbackOutcome.NotNeeded;
		return NetTillerFailure.Create(info.Code, SafeMessage(info.Message + note), rollback, partiallyApplied, cause.GetType().FullName);
	}

	/// <summary>
	/// Runs an operation under the step timeout, with telemetry and failure mapping.
	/// </summary>
	/// <typeparam name="T">The result type.</typeparam>
	/// <param name="operation">The operation name, one of <see cref="NetTillerOperations"/>.</param>
	/// <param name="deviceType">The device type used for the metric tag, or <see langword="null"/>.</param>
	/// <param name="body">The operation. It receives a token that is cancelled when the step timeout elapses, or the engine cancels <paramref name="cancellationToken"/>.</param>
	/// <param name="cancellationToken">
	/// The engine-injected token: cancelled on a lost lease or a worker shutdown, never as a per-attempt deadline. When
	/// <em>this</em> token is what stopped the operation, the failure is rethrown as a fresh <see cref="OperationCanceledException"/>
	/// carrying it, not classified as a NetTiller failure — see the type remarks.
	/// </param>
	/// <param name="onTransportFailure">
	/// Optional. When supplied, a transport-level failure (see <see cref="NetTillerFailureMapper.IsTransportFailure"/>) is
	/// converted into a result by this delegate instead of being raised. A failure raised as a
	/// <see cref="StepFailureException"/>, and any non-transport failure, always raises.
	/// </param>
	/// <param name="classify">Optional operation-specific classifier consulted before the default mapping.</param>
	/// <param name="isSuccess">Optional. Decides whether a returned result counts as a success in telemetry. Defaults to always.</param>
	/// <param name="timeout">Optional. The overall timeout of this operation. Defaults to <see cref="NetTillerStepOptions.StepTimeout"/>.</param>
	/// <param name="commitRequested">
	/// Optional. <see langword="true"/> when the operation may send a commit. An elapsed step timeout is then reported as
	/// <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/>, because the commit may have been sent and completed after the step was abandoned.
	/// </param>
	/// <param name="target">Optional. The device the operation addresses; its host and port are named in the failure log line (never in a metric tag).</param>
	/// <param name="rollbackFor">
	/// Optional. Says what is left on the device after a failure that is raised (a rollback token is written into the reason unless the answer is <see cref="NetTillerRollbackOutcome.NotNeeded"/>).
	/// Defaults to <see cref="DefaultRollbackFor"/> of <paramref name="operation"/>.
	/// </param>
	/// <param name="commandMayChange">
	/// Optional. <see langword="true"/> when the operation sends commands of the caller that are not declared as only reading. The limit of the step, and a timeout or an unknown failure that is not one the library calls retriable or harmless,
	/// then take the non-retriable <see cref="DeviceErrorCodes.TIMEOUT_AFTER_CHANGE"/> and <see cref="DeviceErrorCodes.UNKNOWN_AFTER_CHANGE"/>; see the type remarks.
	/// </param>
	/// <returns>The operation's result, or the result of <paramref name="onTransportFailure"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="body"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="operation"/> is <see langword="null"/> or whitespace.</exception>
	/// <exception cref="StepFailureException">Thrown, with a <c>[NT:Code]</c> reason, when the operation fails or times out.</exception>
	/// <exception cref="OperationCanceledException">Thrown, carrying <paramref name="cancellationToken"/>, when the engine — not the step timeout — stopped the operation.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Every failure mode of the Core client and the runtime must be classified and re-raised as a StepFailureException with an [NT:Code] reason so workflows can branch on it; a StepFailureException from the operation itself is never caught.")]
	public async Task<T> RunAsync<T>(
		string operation,
		string? deviceType,
		Func<CancellationToken, Task<T>> body,
		CancellationToken cancellationToken,
		Func<NetTillerFailureInfo, T>? onTransportFailure = null,
		Func<Exception, string?>? classify = null,
		Func<T, bool>? isSuccess = null,
		TimeSpan? timeout = null,
		bool commitRequested = false,
		DeviceTarget? target = null,
		Func<NetTillerFailureInfo, NetTillerRollbackOutcome>? rollbackFor = null,
		bool commandMayChange = false)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(operation);
		ArgumentNullException.ThrowIfNull(body);

		TimeSpan limit = timeout ?? Options.StepTimeout;
		if (limit > _maxStepTimeout)
		{
			limit = _maxStepTimeout;
		}

		TimeSpan abandonAfter = limit + CoreOptions.SessionCloseTimeout;
		if (abandonAfter > _maxAbandonAfter)
		{
			abandonAfter = _maxAbandonAfter;
		}

		bool abandoned = false;
		using Activity? span = NetTillerStepTracing.Start(operation, deviceType);
		long startTimestamp = _telemetry.Begin(operation, deviceType, _timeProvider);
		bool success = false;
		try
		{
			// Linked, not standalone: the engine's own token (a lost lease or a worker shutdown) must be able to
			// stop the operation too, since the worker gives up waiting for a step that never observes it. There is
			// no CancelAfter(TimeSpan, TimeProvider) overload, so the deadline is built from the TimeProvider
			// constructor and the engine token is linked in via a registration instead of CreateLinkedTokenSource.
			using CancellationTokenSource deadline = new(limit, _timeProvider);
			using CancellationTokenRegistration registration = cancellationToken.Register(
				static state => ((CancellationTokenSource)state!).Cancel(),
				deadline);
			try
			{
				Task<T> running = body(deadline.Token);
				T result;
				try
				{
					result = await running.WaitAsync(abandonAfter, _timeProvider).ConfigureAwait(false);
				}
				catch (TimeoutException)
				{
					if (!running.IsCompleted)
					{
						// The body did not let go, although its token has been cancelled since the deadline: stop waiting for it. A later failure of it is observed and dropped.
						abandoned = true;
						ObserveLaterFault(running);
						throw;
					}

					// The body ended in the instant the wait ran out, or ended with a TimeoutException of its own: what it did counts.
					result = await running.ConfigureAwait(false);
				}

				success = isSuccess?.Invoke(result) ?? true;
				return result;
			}
			catch (StepFailureException ex)
			{
				// Raised by the operation itself (a refused request, a push that reports its own rollback): not logged here, but the span says that the step failed.
				NetTillerStepTracing.Fail(span, NetTillerFailure.TryGetCode(ex, out string? raisedCode) ? raisedCode : DeviceErrorCodes.UNKNOWN);
				throw;
			}
			catch (Exception ex)
			{
				if ((ex is OperationCanceledException || abandoned) && cancellationToken.IsCancellationRequested)
				{
					// The engine's own token fired -- a lost lease or a worker shutdown, not a hung device. This is
					// never a NetTiller classification: it must reach StepDispatcher as a genuine OperationCanceledException
					// carrying the engine's token, so the work item is redelivered rather than recorded as a real
					// step failure. Telemetry still records it as unsuccessful in the finally block below, and the span ends in error without a NetTiller code.
					_ = span?.SetStatus(ActivityStatusCode.Error, "The step was canceled by the engine.");
					throw new OperationCanceledException(
						"The step was canceled by the engine (a lost lease or a worker shutdown), not by its own timeout.",
						ex,
						cancellationToken);
				}

				NetTillerFailureInfo info = abandoned || (ex is OperationCanceledException && deadline.IsCancellationRequested)
					? TimedOut(limit, commitRequested)
					: Describe(ex, classify);
				if (commandMayChange)
				{
					info = ForCommandsThatMayChange(info, ex);
				}

				LogFailure(operation, deviceType, target, info.Code, ex);
				NetTillerStepTracing.Fail(span, info.Code);

				if (onTransportFailure is not null && NetTillerFailureMapper.IsTransportFailure(info.Code))
				{
					return onTransportFailure(info);
				}

				NetTillerRollbackOutcome rollback = (rollbackFor ?? DefaultRollbackFor(operation)).Invoke(info);
				throw NetTillerFailure.Create(info.Code, info.Message, rollback, ex.GetType().FullName);
			}
		}
		finally
		{
			_telemetry.End(operation, deviceType, startTimestamp, _timeProvider, success);
		}
	}
}
