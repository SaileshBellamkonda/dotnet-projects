// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>The kind of an instrument of the catalogue.</summary>
internal enum NetTillerInstrumentKind
{
	/// <summary>A monotonically increasing count.</summary>
	Counter = 0,

	/// <summary>A count that can go up and down.</summary>
	UpDownCounter = 1,

	/// <summary>A distribution of measurements.</summary>
	Histogram = 2,
}

/// <summary>
/// One instrument of the catalogue: what <see cref="NetTillerMetrics"/> creates and what a dashboard or an alert rule may read.
/// </summary>
/// <param name="Name">The instrument name, one of the <c>Metric</c> constants of <see cref="NetTillerTelemetryNames"/>.</param>
/// <param name="Kind">The kind of the instrument.</param>
/// <param name="Unit">The unit, or <see langword="null"/> for an instrument that has none (the counters that existed before units were applied).</param>
/// <param name="TagKeys">The tag keys of every measurement, a subset of <see cref="NetTillerTelemetryCatalog.MetricTagKeys"/>.</param>
/// <param name="Description">The description the instrument is created with.</param>
internal sealed record NetTillerInstrumentInfo(string Name, NetTillerInstrumentKind Kind, string? Unit, IReadOnlyList<string> TagKeys, string Description);

/// <summary>
/// One span of the catalogue.
/// </summary>
/// <param name="Name">The span name, one of the <c>Span</c> constants of <see cref="NetTillerTelemetryNames"/>.</param>
/// <param name="Kind">The span kind: <see cref="ActivityKind.Client"/> for device I/O.</param>
/// <param name="Description">What the span covers.</param>
internal sealed record NetTillerSpanInfo(string Name, ActivityKind Kind, string Description);

/// <summary>
/// One event a span can carry.
/// </summary>
/// <param name="Name">The event name, one of the <c>Event</c> constants of <see cref="NetTillerTelemetryNames"/>.</param>
/// <param name="AttributeKeys">The attribute keys of the event, each one of the <c>Attribute</c> constants of <see cref="NetTillerTelemetryNames"/>.</param>
/// <param name="Description">What the event says.</param>
internal sealed record NetTillerEventInfo(string Name, IReadOnlyList<string> AttributeKeys, string Description);

/// <summary>
/// The span and instrument catalogue: one list that the code creates its telemetry from and that the tests, the dashboards pack and the documentation read, so the three cannot drift apart.
/// </summary>
/// <remarks>
/// <para>
/// The catalogue holds what the client and the operation runner record. An operation that neither runs (a remote procedure call of another protocol, a getter) gets its entries together with the code that records them.
/// A typed operation of the runner is recorded by the command family like every operation, and by the operation family, which splits it by protocol and access; the command family keeps its tag keys.
/// A commit runs inside the <c>nettiller.config.send</c> span and has no span of its own.
/// There is no span for closing a session: a close is bounded and its only observable is the <c>nettiller.session.dispose.abandoned</c> counter. Opening a session lease is a connect span (the lease adds no span of its own: what
/// the caller does with the session afterwards is the caller's work), and the lease and the capability providers have a counter each: <c>nettiller.lease.held</c>, <c>nettiller.lease.lost</c> and <c>nettiller.capability.failures</c>.
/// None of them carries more than the device type, so no device, lease or package identity can become a series; the registration of features records nothing at run time, because it is configuration-time work done once, at start-up.
/// </para>
/// </remarks>
internal static class NetTillerTelemetryCatalog
{
	/// <summary>The tag keys a metric may carry. A host, a port, a user, a command, and an identifier of a session or an execution are not among them, whatever a plugin proposes.</summary>
	internal static readonly IReadOnlySet<string> MetricTagKeys = FrozenSet.ToFrozenSet<string>(
		[NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTelemetryNames.TAG_OUTCOME, NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME, NetTillerTelemetryNames.ATTRIBUTE_OPERATION_ACCESS],
		StringComparer.Ordinal);

	/// <summary>The attribute keys a span may carry, in the order the operation scope sets them. The attributes of its events are listed with <see cref="Events"/>.</summary>
	internal static readonly IReadOnlySet<string> SpanAttributeKeys = FrozenSet.ToFrozenSet<string>(
		[
			NetTillerTelemetryNames.ATTRIBUTE_SERVER_ADDRESS,
			NetTillerTelemetryNames.ATTRIBUTE_SERVER_PORT,
			NetTillerTelemetryNames.ATTRIBUTE_NETWORK_TRANSPORT,
			NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME,
			NetTillerTelemetryNames.ATTRIBUTE_DEVICE_TYPE,
			NetTillerTelemetryNames.ATTRIBUTE_SESSION_ID,
			NetTillerTelemetryNames.ATTRIBUTE_OUTCOME,
			NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE,
			NetTillerTelemetryNames.ATTRIBUTE_OPERATION_NAME,
			NetTillerTelemetryNames.ATTRIBUTE_OPERATION_ACCESS,
		],
		StringComparer.Ordinal);

	/// <summary>The attribute keys whose values are not bounded by a set (a host, a port, an identifier, and a name that only its grammar bounds): allowed on a span, forbidden on a metric.</summary>
	internal static readonly IReadOnlySet<string> UnboundedAttributeKeys = FrozenSet.ToFrozenSet<string>(
		[
			NetTillerTelemetryNames.ATTRIBUTE_SERVER_ADDRESS,
			NetTillerTelemetryNames.ATTRIBUTE_SERVER_PORT,
			NetTillerTelemetryNames.ATTRIBUTE_SESSION_ID,
			NetTillerTelemetryNames.ATTRIBUTE_OPERATION_NAME,
		],
		StringComparer.Ordinal);

	/// <summary>The tags and attributes whose values come from a closed set, with that set.</summary>
	internal static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> ClosedValueSets = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
	{
		[NetTillerTelemetryNames.TAG_OUTCOME] = NetTillerTelemetryNames.Outcomes,
		[NetTillerTelemetryNames.ATTRIBUTE_OUTCOME] = NetTillerTelemetryNames.Outcomes,
		[NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE] = NetTillerTelemetryNames.ErrorTypes,
#pragma warning disable GBNP0003 // the UDP transport value is experimental
		[NetTillerTelemetryNames.ATTRIBUTE_NETWORK_TRANSPORT] = FrozenSet.ToFrozenSet<string>([NetTillerTelemetryNames.NETWORK_TRANSPORT_TCP, NetTillerTelemetryNames.NETWORK_TRANSPORT_UDP], StringComparer.Ordinal),
#pragma warning restore GBNP0003
		[NetTillerTelemetryNames.ATTRIBUTE_OPERATION_ACCESS] = NetTillerTagValues.AccessValues,
	}.ToFrozenDictionary(StringComparer.Ordinal);

	/// <summary>The connection attempts counter.</summary>
	internal static readonly NetTillerInstrumentInfo ConnectAttempts = new(
		NetTillerTelemetryNames.METRIC_CONNECT_ATTEMPTS,
		NetTillerInstrumentKind.Counter,
		Unit: null,
		[NetTillerTelemetryNames.TAG_DEVICE_TYPE],
		"Calls that connected a device session; the repeats of one call are counted by nettiller.session.connect.retries.");

	/// <summary>The failed connection attempts counter.</summary>
	internal static readonly NetTillerInstrumentInfo ConnectFailures = new(
		NetTillerTelemetryNames.METRIC_CONNECT_FAILURES,
		NetTillerInstrumentKind.Counter,
		Unit: null,
		[NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTelemetryNames.TAG_OUTCOME],
		"Failed device session connection attempts.");

	/// <summary>The repeated connection attempts counter.</summary>
	internal static readonly NetTillerInstrumentInfo ConnectRetries = new(
		NetTillerTelemetryNames.METRIC_CONNECT_RETRIES,
		NetTillerInstrumentKind.Counter,
		Unit: null,
		[NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTelemetryNames.TAG_OUTCOME],
		"Device session connection attempts that were repeated after a transient failure.");

	/// <summary>The connection duration histogram.</summary>
	internal static readonly NetTillerInstrumentInfo ConnectDuration = new(
		NetTillerTelemetryNames.METRIC_CONNECT_DURATION,
		NetTillerInstrumentKind.Histogram,
		NetTillerTelemetryNames.UNIT_MILLISECONDS,
		[NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTelemetryNames.TAG_OUTCOME],
		"Time to open and prepare a device session.");

	/// <summary>The operation runs counter.</summary>
	internal static readonly NetTillerInstrumentInfo CommandRuns = new(
		NetTillerTelemetryNames.METRIC_COMMAND_RUNS,
		NetTillerInstrumentKind.Counter,
		Unit: null,
		[NetTillerTelemetryNames.TAG_DEVICE_TYPE],
		"Device operations run through the client.");

	/// <summary>The failed operations counter.</summary>
	internal static readonly NetTillerInstrumentInfo CommandFailures = new(
		NetTillerTelemetryNames.METRIC_COMMAND_FAILURES,
		NetTillerInstrumentKind.Counter,
		Unit: null,
		[NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTelemetryNames.TAG_OUTCOME],
		"Failed device operations.");

	/// <summary>The operation duration histogram.</summary>
	internal static readonly NetTillerInstrumentInfo CommandDuration = new(
		NetTillerTelemetryNames.METRIC_COMMAND_DURATION,
		NetTillerInstrumentKind.Histogram,
		NetTillerTelemetryNames.UNIT_MILLISECONDS,
		[NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTelemetryNames.TAG_OUTCOME],
		"Duration of a client operation, including the wait for a device slot, the connection, the operation and the close.");

	/// <summary>The abandoned closes counter.</summary>
	internal static readonly NetTillerInstrumentInfo SessionDisposeAbandoned = new(
		NetTillerTelemetryNames.METRIC_SESSION_DISPOSE_ABANDONED,
		NetTillerInstrumentKind.Counter,
		Unit: null,
		[NetTillerTelemetryNames.TAG_DEVICE_TYPE],
		"Session closes abandoned because they did not finish within the close timeout.");

	/// <summary>The open sessions up-down counter.</summary>
	internal static readonly NetTillerInstrumentInfo SessionActive = new(
		NetTillerTelemetryNames.METRIC_SESSION_ACTIVE,
		NetTillerInstrumentKind.UpDownCounter,
		NetTillerTelemetryNames.UNIT_SESSION,
		[NetTillerTelemetryNames.TAG_DEVICE_TYPE],
		"Device sessions that are open now.");

	/// <summary>The session pool hits counter.</summary>
	internal static readonly NetTillerInstrumentInfo PoolHits = new(
		NetTillerTelemetryNames.METRIC_POOL_HITS,
		NetTillerInstrumentKind.Counter,
		Unit: null,
		[NetTillerTelemetryNames.TAG_DEVICE_TYPE],
		"Calls that took a session from the session pool.");

	/// <summary>The session pool misses counter.</summary>
	internal static readonly NetTillerInstrumentInfo PoolMisses = new(
		NetTillerTelemetryNames.METRIC_POOL_MISSES,
		NetTillerInstrumentKind.Counter,
		Unit: null,
		[NetTillerTelemetryNames.TAG_DEVICE_TYPE],
		"Calls that found no usable pooled session and connected anew.");

	/// <summary>The session pool evictions counter.</summary>
	internal static readonly NetTillerInstrumentInfo PoolEvictions = new(
		NetTillerTelemetryNames.METRIC_POOL_EVICTIONS,
		NetTillerInstrumentKind.Counter,
		Unit: null,
		[NetTillerTelemetryNames.TAG_DEVICE_TYPE],
		"Idle pooled sessions the pool closed on its own.");

	/// <summary>The session pool discards counter.</summary>
	internal static readonly NetTillerInstrumentInfo PoolDiscards = new(
		NetTillerTelemetryNames.METRIC_POOL_DISCARDS,
		NetTillerInstrumentKind.Counter,
		Unit: null,
		[NetTillerTelemetryNames.TAG_DEVICE_TYPE],
		"Sessions a call gave back that the pool closed instead of keeping.");

	/// <summary>The held leases up-down counter.</summary>
	internal static readonly NetTillerInstrumentInfo LeaseHeld = new(
		NetTillerTelemetryNames.METRIC_LEASE_HELD,
		NetTillerInstrumentKind.UpDownCounter,
		NetTillerTelemetryNames.UNIT_LEASE,
		[NetTillerTelemetryNames.TAG_DEVICE_TYPE],
		"Session leases that callers hold now.");

	/// <summary>The lost leases counter.</summary>
	internal static readonly NetTillerInstrumentInfo LeaseLost = new(
		NetTillerTelemetryNames.METRIC_LEASE_LOST,
		NetTillerInstrumentKind.Counter,
		NetTillerTelemetryNames.UNIT_LEASE,
		[NetTillerTelemetryNames.TAG_DEVICE_TYPE],
		"Session leases the lease coordinator lost while a caller held them.");

	/// <summary>The capability provider failures counter.</summary>
	internal static readonly NetTillerInstrumentInfo CapabilityFailures = new(
		NetTillerTelemetryNames.METRIC_CAPABILITY_FAILURES,
		NetTillerInstrumentKind.Counter,
		NetTillerTelemetryNames.UNIT_FAILURE,
		[NetTillerTelemetryNames.TAG_DEVICE_TYPE],
		"Capability providers that failed while a lease asked them for a facility.");

	/// <summary>The typed operation runs counter.</summary>
	internal static readonly NetTillerInstrumentInfo OperationRuns = new(
		NetTillerTelemetryNames.METRIC_OPERATION_RUNS,
		NetTillerInstrumentKind.Counter,
		Unit: null,
		[NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME, NetTillerTelemetryNames.ATTRIBUTE_OPERATION_ACCESS],
		"Typed operations run through the operation runner; nettiller.command.runs counts them too.");

	/// <summary>The failed typed operations counter.</summary>
	internal static readonly NetTillerInstrumentInfo OperationFailures = new(
		NetTillerTelemetryNames.METRIC_OPERATION_FAILURES,
		NetTillerInstrumentKind.Counter,
		Unit: null,
		[NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME, NetTillerTelemetryNames.ATTRIBUTE_OPERATION_ACCESS, NetTillerTelemetryNames.TAG_OUTCOME],
		"Failed typed operations.");

	/// <summary>The typed operation duration histogram.</summary>
	internal static readonly NetTillerInstrumentInfo OperationDuration = new(
		NetTillerTelemetryNames.METRIC_OPERATION_DURATION,
		NetTillerInstrumentKind.Histogram,
		NetTillerTelemetryNames.UNIT_MILLISECONDS,
		[NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME, NetTillerTelemetryNames.ATTRIBUTE_OPERATION_ACCESS, NetTillerTelemetryNames.TAG_OUTCOME],
		"Duration of a typed operation, including the wait for a device slot and the connect when the call makes them.");

	/// <summary>The open endpoint leases up-down counter.</summary>
	internal static readonly NetTillerInstrumentInfo EndpointActive = new(
		NetTillerTelemetryNames.METRIC_ENDPOINT_ACTIVE,
		NetTillerInstrumentKind.UpDownCounter,
		NetTillerTelemetryNames.UNIT_LEASE,
		[NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME],
		"Endpoint leases that are lent now.");

	/// <summary>The open event streams up-down counter.</summary>
	internal static readonly NetTillerInstrumentInfo StreamActive = new(
		NetTillerTelemetryNames.METRIC_STREAM_ACTIVE,
		NetTillerInstrumentKind.UpDownCounter,
		NetTillerTelemetryNames.UNIT_STREAM,
		[NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME],
		"Event streams that are open now.");

	/// <summary>The delivered stream events counter.</summary>
	internal static readonly NetTillerInstrumentInfo StreamEvents = new(
		NetTillerTelemetryNames.METRIC_STREAM_EVENTS,
		NetTillerInstrumentKind.Counter,
		NetTillerTelemetryNames.UNIT_EVENT,
		[NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME],
		"Events that streams gave to their consumers.");

	/// <summary>Every instrument, in the order <see cref="NetTillerMetrics"/> creates them.</summary>
	internal static readonly IReadOnlyList<NetTillerInstrumentInfo> Instruments =
	[
		ConnectAttempts,
		ConnectFailures,
		ConnectRetries,
		ConnectDuration,
		CommandRuns,
		CommandFailures,
		CommandDuration,
		SessionDisposeAbandoned,
		SessionActive,
		PoolHits,
		PoolMisses,
		PoolEvictions,
		PoolDiscards,
		LeaseHeld,
		LeaseLost,
		CapabilityFailures,
		OperationRuns,
		OperationFailures,
		OperationDuration,
		EndpointActive,
		StreamActive,
		StreamEvents,
	];

	/// <summary>Every span, in the order of <see cref="NetTillerOperation"/>.</summary>
	internal static readonly IReadOnlyList<NetTillerSpanInfo> Spans =
	[
		new(NetTillerTelemetryNames.SPAN_CONNECT, ActivityKind.Client, "Opening a device session, or probing a connection."),
		new(NetTillerTelemetryNames.SPAN_COMMAND, ActivityKind.Client, "Sending a command, or a batch of commands, on a session."),
		new(NetTillerTelemetryNames.SPAN_CONFIG_SEND, ActivityKind.Client, "Sending configuration lines."),
		new(NetTillerTelemetryNames.SPAN_CONFIG_GET, ActivityKind.Client, "Retrieving a configuration."),
		new(NetTillerTelemetryNames.SPAN_FILE_TRANSFER, ActivityKind.Client, "Transferring a file to or from a device."),
		new(NetTillerTelemetryNames.SPAN_DETECT, ActivityKind.Client, "Detecting the device type of a device."),
		new(NetTillerTelemetryNames.SPAN_OPERATION, ActivityKind.Client, "Running a typed operation of a management protocol."),
	];

	/// <summary>Every event a span can carry. The attribute keys of an event are not attributes of the span itself.</summary>
	internal static readonly IReadOnlyList<NetTillerEventInfo> Events =
	[
		new(NetTillerTelemetryNames.EVENT_EXCEPTION, [NetTillerTelemetryNames.ATTRIBUTE_EXCEPTION_TYPE], "A failed span: the sanitized type name of the failure."),
		new(
			NetTillerTelemetryNames.EVENT_CONNECT_RETRY,
			[NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE, NetTillerTelemetryNames.ATTRIBUTE_RETRY_ATTEMPT, NetTillerTelemetryNames.ATTRIBUTE_RETRY_DELAY_MS],
			"A connect span: the connect step failed with a transient failure and will be repeated after a wait."),
	];

	/// <summary>Gets the span of an operation.</summary>
	/// <param name="operation">The operation.</param>
	/// <returns>The entry of <see cref="Spans"/> for the operation.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="operation"/> is not a defined operation.</exception>
	internal static NetTillerSpanInfo SpanOf(NetTillerOperation operation) =>
		(int)operation >= 0 && (int)operation < Spans.Count
			? Spans[(int)operation]
			: throw new ArgumentOutOfRangeException(nameof(operation), operation, "The operation has no span.");

	/// <summary>Gets the short name of an operation: its span name without the product prefix, for example <c>config.send</c>.</summary>
	/// <param name="operation">The operation.</param>
	/// <returns>The short name, a fixed string.</returns>
	internal static string ShortNameOf(NetTillerOperation operation) => SpanOf(operation).Name["nettiller.".Length..];
}
