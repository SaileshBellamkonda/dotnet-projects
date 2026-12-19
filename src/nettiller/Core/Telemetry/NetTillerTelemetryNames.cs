// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// The names NetTiller publishes its telemetry under: the activity source and the meter, the spans, the instruments, the tag and attribute keys, and the closed sets of values a tag can take.
/// </summary>
/// <remarks>
/// <para>
/// A host subscribes with <c>AddSource(NetTillerTelemetryNames.ActivitySourceName)</c> and <c>AddMeter(NetTillerTelemetryNames.MeterName)</c>; no OpenTelemetry package is needed in NetTiller itself. The constants are the
/// contract that dashboards, alert rules and tests read, so a name here is never reused for something else and never changed without a new <see cref="VERSION"/>.
/// </para>
/// <para>
/// <b>Cardinality.</b> A tag of a metric takes a value from a closed set (<see cref="Outcomes"/>, <see cref="ErrorTypes"/>) or from a set that is bounded by shape and length
/// (<see cref="TAG_DEVICE_TYPE"/>: at most <see cref="DEVICE_TYPE_MAX_LENGTH"/> characters of lower-case letters, digits, <c>_</c> and <c>-</c>). The protocol attribute (<see cref="ATTRIBUTE_NETWORK_PROTOCOL_NAME"/>) is
/// bounded by shape and length too: it takes the key of the protocol that the host registered, at most 32 characters of lower-case letters, digits and <c>-</c>. It is an attribute of a span and a field of a log, and a tag
/// of the instruments of the operation runner only (<c>nettiller.operation.*</c> and <c>nettiller.endpoint.active</c>), never of another instrument. A value outside its set or shape is replaced by the fixed fallback of that tag
/// (<see cref="DEVICE_TYPE_UNKNOWN"/>, <see cref="OUTCOME_ERROR"/>, <see cref="ERROR_TYPE_OTHER"/>, <see cref="PROTOCOL_OTHER"/>), so a free string can never become a series. The host name, the port, the user, a
/// command, device text and every identifier of a session or an execution are never tags of a metric; the host, the port and the session id are attributes of a span only
/// (<see cref="ATTRIBUTE_SERVER_ADDRESS"/>, <see cref="ATTRIBUTE_SERVER_PORT"/>, <see cref="ATTRIBUTE_SESSION_ID"/>).
/// </para>
/// <para>
/// Durations are recorded in milliseconds (<see cref="UNIT_MILLISECONDS"/>), not in the seconds of the OpenTelemetry conventions, because the instruments existed before the conventions were applied and dashboards read them as
/// they are. Only the instruments added after that carry UCUM annotations (<see cref="UNIT_SESSION"/>).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class NetTillerTelemetryNames
{
	/// <summary>The name of the activity source that every NetTiller span is started from.</summary>
	public const string ACTIVITY_SOURCE_NAME = "GoldBull.NetTiller";

	/// <summary>The name of the meter that every NetTiller instrument is created on, including the instruments of the protocol packages.</summary>
	public const string METER_NAME = "GoldBull.NetTiller";

	/// <summary>The version of the activity source and of the meter. It changes when a name, a unit or a tag key of this class changes meaning.</summary>
	public const string VERSION = "V2";

	/// <summary>The root category of the loggers of NetTiller; a log category of an area appends <c>.Area</c>.</summary>
	public const string LOG_CATEGORY = "GoldBull.NetTiller";

	/// <summary>The unit of the duration histograms: milliseconds.</summary>
	public const string UNIT_MILLISECONDS = "ms";

	/// <summary>The UCUM annotation of the session up-down counter.</summary>
	public const string UNIT_SESSION = "{session}";

	/// <summary>The UCUM annotation of the instruments that count device leases.</summary>
	public const string UNIT_LEASE = "{lease}";

	/// <summary>The UCUM annotation of the instrument that counts failures of capability providers.</summary>
	public const string UNIT_FAILURE = "{failure}";

	// ------------------------------------------------------------------ spans

	/// <summary>The span of opening a device session (the connection and the preparation of the session), or of a connection probe.</summary>
	public const string SPAN_CONNECT = "nettiller.connect";

	/// <summary>The span of sending one command, or a batch of commands, on a session.</summary>
	public const string SPAN_COMMAND = "nettiller.command";

	/// <summary>The span of sending configuration lines.</summary>
	public const string SPAN_CONFIG_SEND = "nettiller.config.send";

	/// <summary>The span of retrieving a configuration.</summary>
	public const string SPAN_CONFIG_GET = "nettiller.config.get";

	/// <summary>The span of transferring a file to or from a device.</summary>
	public const string SPAN_FILE_TRANSFER = "nettiller.file.transfer";

	/// <summary>The span of detecting the device type of a device.</summary>
	public const string SPAN_DETECT = "nettiller.detect";

	/// <summary>The span of running a typed operation of a management protocol.</summary>
	public const string SPAN_OPERATION = "nettiller.operation";

	// ------------------------------------------------------------------ instruments

	/// <summary>
	/// Counter of connect operations: the connect step of a call, a probe or an open counts once, however many tries its repeats make (the repeats are <see cref="METRIC_CONNECT_RETRIES"/>). Tags:
	/// <see cref="TAG_DEVICE_TYPE"/>.
	/// </summary>
	public const string METRIC_CONNECT_ATTEMPTS = "nettiller.session.connect.attempts";

	/// <summary>Counter of failed device session connection attempts. Tags: <see cref="TAG_DEVICE_TYPE"/>, <see cref="TAG_OUTCOME"/>.</summary>
	public const string METRIC_CONNECT_FAILURES = "nettiller.session.connect.failures";

	/// <summary>
	/// Counter of the connect attempts that were repeated after a transient failure (one per repeat, so a call that connects at the third try adds two). Tags: <see cref="TAG_DEVICE_TYPE"/>, <see cref="TAG_OUTCOME"/>
	/// (the outcome of the attempt that failed). Counted only by a connect retry policy that reports its repeats (the one of NetTiller.Resilience does), so it stays zero while the policy allows one attempt.
	/// </summary>
	public const string METRIC_CONNECT_RETRIES = "nettiller.session.connect.retries";

	/// <summary>Histogram, in milliseconds, of the time to open and prepare a device session. Tags: <see cref="TAG_DEVICE_TYPE"/>, <see cref="TAG_OUTCOME"/>.</summary>
	public const string METRIC_CONNECT_DURATION = "nettiller.session.connect.duration";

	/// <summary>Counter of device operations run through the client. Tags: <see cref="TAG_DEVICE_TYPE"/>.</summary>
	public const string METRIC_COMMAND_RUNS = "nettiller.command.runs";

	/// <summary>Counter of failed device operations. Tags: <see cref="TAG_DEVICE_TYPE"/>, <see cref="TAG_OUTCOME"/>.</summary>
	public const string METRIC_COMMAND_FAILURES = "nettiller.command.failures";

	/// <summary>
	/// Histogram, in milliseconds, of the time of a whole client call: the operation filters, the wait for a device slot, the connect, the operation and the close. Tags: <see cref="TAG_DEVICE_TYPE"/>,
	/// <see cref="TAG_OUTCOME"/>.
	/// </summary>
	public const string METRIC_COMMAND_DURATION = "nettiller.command.duration";

	/// <summary>Counter of session closes that were abandoned because they did not finish within the close timeout. Tags: <see cref="TAG_DEVICE_TYPE"/>.</summary>
	public const string METRIC_SESSION_DISPOSE_ABANDONED = "nettiller.session.dispose.abandoned";

	/// <summary>Up-down counter, in sessions, of the sessions that are open now (the idle sessions of the session pool included). Tags: <see cref="TAG_DEVICE_TYPE"/>.</summary>
	public const string METRIC_SESSION_ACTIVE = "nettiller.session.active";

	/// <summary>Counter of calls that took a session from the session pool after it passed the health check. Tags: <see cref="TAG_DEVICE_TYPE"/>. Zero while the pool is off.</summary>
	public const string METRIC_POOL_HITS = "nettiller.session.pool.hits";

	/// <summary>Counter of calls that found no usable pooled session and connected anew. Tags: <see cref="TAG_DEVICE_TYPE"/>. Zero while the pool is off.</summary>
	public const string METRIC_POOL_MISSES = "nettiller.session.pool.misses";

	/// <summary>Counter of the idle sessions the pool closed on its own: too old, idle too long, closed by the device, in the way of another call, over capacity, or failed the health check. Tags: <see cref="TAG_DEVICE_TYPE"/>. Zero while the pool is off.</summary>
	public const string METRIC_POOL_EVICTIONS = "nettiller.session.pool.evictions";

	/// <summary>Counter of the sessions a call gave back that the pool closed instead of keeping (the call failed, the session was not reusable, too old, or a call was waiting for its slot). Tags: <see cref="TAG_DEVICE_TYPE"/>. Zero while the pool is off.</summary>
	public const string METRIC_POOL_DISCARDS = "nettiller.session.pool.discards";

	/// <summary>Up-down counter, in leases, of the session leases that callers hold now: opened with <c>OpenAsync</c> and not yet disposed. Tags: <see cref="TAG_DEVICE_TYPE"/>.</summary>
	public const string METRIC_LEASE_HELD = "nettiller.lease.held";

	/// <summary>Counter of the session leases that the lease coordinator lost while a caller held them (the connection is cut at once). Tags: <see cref="TAG_DEVICE_TYPE"/>. Always zero for the in-process coordinator.</summary>
	public const string METRIC_LEASE_LOST = "nettiller.lease.lost";

	/// <summary>Counter of the capability providers that failed while a lease asked them for a facility. Tags: <see cref="TAG_DEVICE_TYPE"/>.</summary>
	public const string METRIC_CAPABILITY_FAILURES = "nettiller.capability.failures";

	/// <summary>
	/// Counter of the typed operations run through the operation runner. Each is counted by <see cref="METRIC_COMMAND_RUNS"/> too. Tags: <see cref="ATTRIBUTE_NETWORK_PROTOCOL_NAME"/>,
	/// <see cref="ATTRIBUTE_OPERATION_ACCESS"/>.
	/// </summary>
	[Experimental("GBNP0003", Message = "The telemetry of the operation runner is experimental: it has no protocol package yet and may change in a minor release.")]
	public const string METRIC_OPERATION_RUNS = "nettiller.operation.runs";

	/// <summary>Counter of the failed typed operations. Tags: <see cref="ATTRIBUTE_NETWORK_PROTOCOL_NAME"/>, <see cref="ATTRIBUTE_OPERATION_ACCESS"/>, <see cref="TAG_OUTCOME"/>.</summary>
	[Experimental("GBNP0003", Message = "The telemetry of the operation runner is experimental: it has no protocol package yet and may change in a minor release.")]
	public const string METRIC_OPERATION_FAILURES = "nettiller.operation.failures";

	/// <summary>
	/// Histogram, in milliseconds, of the time of a typed operation: the operation filters, the wait for a device slot and the connect when the call makes them, and the work. Tags:
	/// <see cref="ATTRIBUTE_NETWORK_PROTOCOL_NAME"/>, <see cref="ATTRIBUTE_OPERATION_ACCESS"/>, <see cref="TAG_OUTCOME"/>.
	/// </summary>
	[Experimental("GBNP0003", Message = "The telemetry of the operation runner is experimental: it has no protocol package yet and may change in a minor release.")]
	public const string METRIC_OPERATION_DURATION = "nettiller.operation.duration";

	/// <summary>Up-down counter, in leases, of the endpoint leases that are lent now: to a caller of <c>OpenEndpointAsync</c>, or to a one-shot operation or a connection test while it runs. Tags: <see cref="ATTRIBUTE_NETWORK_PROTOCOL_NAME"/>.</summary>
	[Experimental("GBNP0003", Message = "The telemetry of the operation runner is experimental: it has no protocol package yet and may change in a minor release.")]
	public const string METRIC_ENDPOINT_ACTIVE = "nettiller.endpoint.active";

	// ------------------------------------------------------------------ keys of the tags of a metric

	/// <summary>The tag key of the device type: a registered device type, <see cref="DEVICE_TYPE_UNKNOWN"/>, or <see cref="VALUE_OTHER"/>.</summary>
	public const string TAG_DEVICE_TYPE = "device.type";

	/// <summary>The tag key of the outcome of an operation: one of <see cref="Outcomes"/>.</summary>
	public const string TAG_OUTCOME = "outcome";

	// ------------------------------------------------------------------ keys of the attributes of a span

	/// <summary>The attribute key of the host of the device (a stable OpenTelemetry convention). Spans only, never a tag of a metric.</summary>
	public const string ATTRIBUTE_SERVER_ADDRESS = "server.address";

	/// <summary>The attribute key of the port of the device (a stable OpenTelemetry convention). Spans only, never a tag of a metric.</summary>
	public const string ATTRIBUTE_SERVER_PORT = "server.port";

	/// <summary>The attribute key of the transport protocol: <see cref="NETWORK_TRANSPORT_TCP"/>, or <c>udp</c> for a protocol whose endpoint declares it (a stable OpenTelemetry convention).</summary>
	public const string ATTRIBUTE_NETWORK_TRANSPORT = "network.transport";

	/// <summary>
	/// The attribute key of the application protocol: the key of the protocol that the host registered, or <see cref="PROTOCOL_OTHER"/> (a stable OpenTelemetry convention). It is also a tag of the instruments of the
	/// operation runner.
	/// </summary>
	public const string ATTRIBUTE_NETWORK_PROTOCOL_NAME = "network.protocol.name";

	/// <summary>The attribute key of the category of a failure: one of <see cref="ErrorTypes"/> (a stable OpenTelemetry convention). Present only on a failed span.</summary>
	public const string ATTRIBUTE_ERROR_TYPE = "error.type";

	/// <summary>The attribute key of the device type, with the same values as <see cref="TAG_DEVICE_TYPE"/>.</summary>
	public const string ATTRIBUTE_DEVICE_TYPE = "goldbull.nettiller.device_type";

	/// <summary>The attribute key of the outcome, with the same values as <see cref="TAG_OUTCOME"/>.</summary>
	public const string ATTRIBUTE_OUTCOME = "goldbull.nettiller.outcome";

	/// <summary>The attribute key of the identifier of the session (a version 7 GUID in the <c>N</c> format), set on the connect span of a session that keeps a transcript; it names the transcript. Spans only, never a tag of a metric.</summary>
	public const string ATTRIBUTE_SESSION_ID = "goldbull.nettiller.session.id";

	/// <summary>
	/// The attribute key of the name of a typed operation, a constant of the package of the protocol in the grammar of an operation name. Spans only, never a tag of a metric.
	/// </summary>
	[Experimental("GBNP0003", Message = "The telemetry of the operation runner is experimental: it has no protocol package yet and may change in a minor release.")]
	public const string ATTRIBUTE_OPERATION_NAME = "goldbull.nettiller.operation.name";

	/// <summary>
	/// The attribute key, and the tag key of the operation instruments, of the access of a typed operation: <c>read</c>, <c>write</c>, <c>control</c>, <c>subscribe</c> or <c>unspecified</c>.
	/// </summary>
	[Experimental("GBNP0003", Message = "The telemetry of the operation runner is experimental: it has no protocol package yet and may change in a minor release.")]
	public const string ATTRIBUTE_OPERATION_ACCESS = "goldbull.nettiller.operation.access";

	/// <summary>The name of the event a failed span carries; its only attribute is <see cref="ATTRIBUTE_EXCEPTION_TYPE"/>.</summary>
	public const string EVENT_EXCEPTION = "exception";

	/// <summary>The attribute key of the sanitized type name on <see cref="EVENT_EXCEPTION"/> (a stable OpenTelemetry convention). The message and the stack trace are never recorded.</summary>
	public const string ATTRIBUTE_EXCEPTION_TYPE = "exception.type";

	/// <summary>The name of the event a connect span carries for each repeat of the connect step; its attributes are <see cref="ATTRIBUTE_ERROR_TYPE"/> (the category of the failed attempt), <see cref="ATTRIBUTE_RETRY_ATTEMPT"/> and <see cref="ATTRIBUTE_RETRY_DELAY_MS"/>.</summary>
	public const string EVENT_CONNECT_RETRY = "nettiller.connect.retry";

	/// <summary>The attribute key of the number of the attempt that failed, from 1, on <see cref="EVENT_CONNECT_RETRY"/>.</summary>
	public const string ATTRIBUTE_RETRY_ATTEMPT = "goldbull.nettiller.retry.attempt";

	/// <summary>The attribute key of the wait before the next attempt, in milliseconds, on <see cref="EVENT_CONNECT_RETRY"/>.</summary>
	public const string ATTRIBUTE_RETRY_DELAY_MS = "goldbull.nettiller.retry.delay_ms";

	// ------------------------------------------------------------------ values

	/// <summary>The most characters a device type tag value can have.</summary>
	public const int DEVICE_TYPE_MAX_LENGTH = 32;

	/// <summary>The device type tag value used when the device type is missing or blank. A device type of another shape is <see cref="VALUE_OTHER"/>.</summary>
	public const string DEVICE_TYPE_UNKNOWN = "unknown";

	/// <summary>The fallback of every bounded tag whose fallback is not named otherwise: a value outside the set of the tag.</summary>
	public const string VALUE_OTHER = "other";

	/// <summary>The outcome of a successful call.</summary>
	public const string OUTCOME_SUCCESS = "success";

	/// <summary>The outcome of a call that was canceled (<see cref="OperationCanceledException"/>).</summary>
	public const string OUTCOME_CANCELED = "canceled";

	/// <summary>The outcome of a rejected login (<c>DeviceAuthenticationException</c>).</summary>
	public const string OUTCOME_AUTH = "auth";

	/// <summary>The outcome of a rejected host key (<c>DeviceHostKeyException</c>).</summary>
	public const string OUTCOME_HOST_KEY = "host_key";

	/// <summary>The outcome of a connection that was not established in time (<c>DeviceConnectTimeoutException</c>).</summary>
	public const string OUTCOME_CONNECT_TIMEOUT = "connect_timeout";

	/// <summary>The outcome of a connection that failed (<c>DeviceConnectionException</c>).</summary>
	public const string OUTCOME_CONNECT = "connect";

	/// <summary>The outcome of a device or slot that was busy (<c>DeviceBusyException</c>).</summary>
	public const string OUTCOME_BUSY = "busy";

	/// <summary>The outcome of a read that timed out (<c>DeviceReadTimeoutException</c>).</summary>
	public const string OUTCOME_READ_TIMEOUT = "read_timeout";

	/// <summary>The outcome of a prompt that was not found (<c>DevicePromptNotFoundException</c>).</summary>
	public const string OUTCOME_PROMPT = "prompt";

	/// <summary>The outcome of rejected configuration (<c>DeviceConfigException</c>).</summary>
	public const string OUTCOME_CONFIG = "config";

	/// <summary>The outcome of a commit whose result is not known (<c>DeviceCommitOutcomeUnknownException</c>).</summary>
	public const string OUTCOME_COMMIT_UNKNOWN = "commit_unknown";

	/// <summary>The outcome of a mode change that failed (<c>DeviceModeException</c>).</summary>
	public const string OUTCOME_MODE = "mode";

	/// <summary>The outcome of a request the platform cannot carry out (<c>DeviceUnsupportedException</c>).</summary>
	public const string OUTCOME_UNSUPPORTED = "unsupported";

	/// <summary>The outcome of a file transfer that failed (<c>DeviceFileTransferException</c>).</summary>
	public const string OUTCOME_TRANSFER = "transfer";

	/// <summary>The outcome of any other NetTiller failure, for example a read failure that is not a timeout.</summary>
	public const string OUTCOME_NET_TILLER = "nettiller";

	/// <summary>The outcome of a failure that is not a NetTiller failure; also the fallback of the outcome tag.</summary>
	public const string OUTCOME_ERROR = "error";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of a failure NetTiller could not classify (<c>NetTillerFailureKind.Unknown</c>).</summary>
	public const string ERROR_TYPE_UNKNOWN = "unknown";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of <c>NetTillerFailureKind.ConnectFailed</c>.</summary>
	public const string ERROR_TYPE_CONNECT_FAILED = "connect_failed";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of <c>NetTillerFailureKind.ConnectTimeout</c>.</summary>
	public const string ERROR_TYPE_CONNECT_TIMEOUT = "connect_timeout";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of <c>NetTillerFailureKind.AuthenticationFailed</c>.</summary>
	public const string ERROR_TYPE_AUTHENTICATION_FAILED = "authentication_failed";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of <c>NetTillerFailureKind.HostKeyRejected</c>.</summary>
	public const string ERROR_TYPE_HOST_KEY_REJECTED = "host_key_rejected";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of <c>NetTillerFailureKind.ReadFailed</c>.</summary>
	public const string ERROR_TYPE_READ_FAILED = "read_failed";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of <c>NetTillerFailureKind.ReadTimeout</c>.</summary>
	public const string ERROR_TYPE_READ_TIMEOUT = "read_timeout";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of <c>NetTillerFailureKind.OutputLimitExceeded</c>.</summary>
	public const string ERROR_TYPE_OUTPUT_LIMIT_EXCEEDED = "output_limit_exceeded";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of <c>NetTillerFailureKind.PromptNotFound</c>.</summary>
	public const string ERROR_TYPE_PROMPT_NOT_FOUND = "prompt_not_found";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of <c>NetTillerFailureKind.ModeChangeFailed</c>.</summary>
	public const string ERROR_TYPE_MODE_CHANGE_FAILED = "mode_change_failed";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of <c>NetTillerFailureKind.ConfigRejected</c>.</summary>
	public const string ERROR_TYPE_CONFIG_REJECTED = "config_rejected";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of <c>NetTillerFailureKind.CommitOutcomeUnknown</c>.</summary>
	public const string ERROR_TYPE_COMMIT_OUTCOME_UNKNOWN = "commit_outcome_unknown";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of <c>NetTillerFailureKind.DeviceBusy</c>.</summary>
	public const string ERROR_TYPE_DEVICE_BUSY = "device_busy";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of <c>NetTillerFailureKind.Unsupported</c>.</summary>
	public const string ERROR_TYPE_UNSUPPORTED = "unsupported";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of <c>NetTillerFailureKind.FileTransferFailed</c>.</summary>
	public const string ERROR_TYPE_FILE_TRANSFER_FAILED = "file_transfer_failed";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of <c>NetTillerFailureKind.LeaseStoreUnavailable</c>.</summary>
	public const string ERROR_TYPE_LEASE_STORE_UNAVAILABLE = "lease_store_unavailable";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of <c>NetTillerFailureKind.LockoutGuard</c>. The <see cref="ATTRIBUTE_OUTCOME"/> of such a failure stays <see cref="OUTCOME_AUTH"/>, because it is an authentication exception.</summary>
	public const string ERROR_TYPE_LOCKOUT_GUARD = "lockout_guard";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of <c>NetTillerFailureKind.AuthorizationDenied</c>. A package never invents an <c>error.type</c>: it classifies a failure with a kind, and the kind maps to a value of this closed set.</summary>
	public const string ERROR_TYPE_AUTHORIZATION_DENIED = "authorization_denied";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of <c>NetTillerFailureKind.ProtocolError</c>. A package never invents an <c>error.type</c>: it classifies a failure with a kind, and the kind maps to a value of this closed set.</summary>
	public const string ERROR_TYPE_PROTOCOL_ERROR = "protocol_error";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of a canceled operation.</summary>
	public const string ERROR_TYPE_CANCELED = "canceled";

	/// <summary>The <see cref="ATTRIBUTE_ERROR_TYPE"/> value of a failure that is not a NetTiller failure, and the fallback of the tag (the value the OpenTelemetry conventions name for it).</summary>
	public const string ERROR_TYPE_OTHER = "_OTHER";

	/// <summary>The <see cref="ATTRIBUTE_NETWORK_PROTOCOL_NAME"/> value of a protocol whose descriptor declares no name, and the fallback of the attribute.</summary>
	public const string PROTOCOL_OTHER = "other";

	/// <summary>The <see cref="ATTRIBUTE_NETWORK_TRANSPORT"/> value of a TCP connection, which every command-line transport uses, and the fallback of the attribute.</summary>
	public const string NETWORK_TRANSPORT_TCP = "tcp";

	/// <summary>The <see cref="ATTRIBUTE_NETWORK_TRANSPORT"/> value of a protocol whose endpoint runs over UDP.</summary>
	[Experimental("GBNP0003", Message = "The telemetry of the operation runner is experimental: it has no protocol package yet and may change in a minor release.")]
	public const string NETWORK_TRANSPORT_UDP = "udp";

	/// <summary>Gets the closed set of the values of <see cref="TAG_OUTCOME"/> and <see cref="ATTRIBUTE_OUTCOME"/>.</summary>
	/// <value>The sixteen outcomes; <see cref="OUTCOME_ERROR"/> is the fallback.</value>
	public static IReadOnlySet<string> Outcomes { get; } = FrozenSet.ToFrozenSet<string>(
		[
			OUTCOME_SUCCESS,
			OUTCOME_CANCELED,
			OUTCOME_AUTH,
			OUTCOME_HOST_KEY,
			OUTCOME_CONNECT_TIMEOUT,
			OUTCOME_CONNECT,
			OUTCOME_BUSY,
			OUTCOME_READ_TIMEOUT,
			OUTCOME_PROMPT,
			OUTCOME_CONFIG,
			OUTCOME_COMMIT_UNKNOWN,
			OUTCOME_MODE,
			OUTCOME_UNSUPPORTED,
			OUTCOME_TRANSFER,
			OUTCOME_NET_TILLER,
			OUTCOME_ERROR,
		],
		StringComparer.Ordinal);

	/// <summary>Gets the closed set of the values of <see cref="ATTRIBUTE_ERROR_TYPE"/>.</summary>
	/// <value>One value for each <c>NetTillerFailureKind</c>, <see cref="ERROR_TYPE_CANCELED"/>, and <see cref="ERROR_TYPE_OTHER"/> (the fallback).</value>
	public static IReadOnlySet<string> ErrorTypes { get; } = FrozenSet.ToFrozenSet<string>(
		[
			ERROR_TYPE_UNKNOWN,
			ERROR_TYPE_CONNECT_FAILED,
			ERROR_TYPE_CONNECT_TIMEOUT,
			ERROR_TYPE_AUTHENTICATION_FAILED,
			ERROR_TYPE_HOST_KEY_REJECTED,
			ERROR_TYPE_READ_FAILED,
			ERROR_TYPE_READ_TIMEOUT,
			ERROR_TYPE_OUTPUT_LIMIT_EXCEEDED,
			ERROR_TYPE_PROMPT_NOT_FOUND,
			ERROR_TYPE_MODE_CHANGE_FAILED,
			ERROR_TYPE_CONFIG_REJECTED,
			ERROR_TYPE_COMMIT_OUTCOME_UNKNOWN,
			ERROR_TYPE_DEVICE_BUSY,
			ERROR_TYPE_UNSUPPORTED,
			ERROR_TYPE_FILE_TRANSFER_FAILED,
			ERROR_TYPE_LEASE_STORE_UNAVAILABLE,
			ERROR_TYPE_LOCKOUT_GUARD,
			ERROR_TYPE_AUTHORIZATION_DENIED,
			ERROR_TYPE_PROTOCOL_ERROR,
			ERROR_TYPE_CANCELED,
			ERROR_TYPE_OTHER,
		],
		StringComparer.Ordinal);
}
