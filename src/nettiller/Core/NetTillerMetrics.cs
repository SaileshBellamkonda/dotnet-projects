// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The NetTiller instruments: connection attempts, failures, repeats and durations, the same three for client operations, the count of session closes that were abandoned because they did not finish in time, the sessions that are
/// open now, the four counters of the session pool, the three instruments of the session lease and its capability providers (leases held, leases lost, provider failures), and the instruments of the operation runner: the runs,
/// failures and durations of typed operations, the open endpoint leases, and the open event streams with the events they deliver.
/// </summary>
/// <remarks>
/// <para>
/// One instance is shared by every client of a service provider so the instruments are created once per meter. The meter is created through the optional <see cref="IMeterFactory"/>, else it is the process-wide meter of the same
/// name (see <see cref="NetTillerTelemetry.GetMeter"/>). The instruments are described by <see cref="NetTillerTelemetryCatalog"/> and created from it, so their names, units and tag keys cannot drift from the catalogue.
/// </para>
/// <para>
/// Tags are bounded: <c>device.type</c> (a registered device type, or <c>unknown</c>, or <c>other</c> for a value of another shape) and <c>outcome</c> (a fixed set, see <see cref="OutcomeFor"/>); the instruments that count
/// closes, open sessions, the pool, leases and provider failures carry <c>device.type</c> only; the repeats carry both. The instruments of the operation runner carry <c>network.protocol.name</c> (bounded by the grammar of a
/// protocol key) instead of <c>device.type</c>, the access of the operation except for the open endpoints, and <c>outcome</c> on failures and durations; the two instruments of the streams carry both <c>network.protocol.name</c> and <c>device.type</c>. A value that a caller passes is bounded again here, so a free string
/// cannot become a series. The device host, its display name, and any identifier of an execution or a session are never tags.
/// </para>
/// <para>
/// Every measurement also updates the counters of the health snapshot, when the instance was given them (<see cref="NetTillerTelemetry"/> does), so the metrics and the health cannot disagree.
/// </para>
/// </remarks>
internal sealed class NetTillerMetrics
{
	/// <summary>The outcome tag value of a successful call.</summary>
	internal const string OUTCOME_SUCCESS = NetTillerTelemetryNames.OUTCOME_SUCCESS;

	/// <summary>The bucket boundaries, in milliseconds, of the duration histograms: from a local loopback answer to a slow commit.</summary>
	private static readonly double[] _durationBuckets = [5, 10, 25, 50, 100, 250, 500, 1000, 2500, 5000, 10000, 30000, 60000];

	private readonly Counter<long> _connectAttempts;

	private readonly Counter<long> _connectFailures;

	private readonly Counter<long> _connectRetries;

	private readonly Histogram<double> _connectDuration;

	private readonly Counter<long> _commandRuns;

	private readonly Counter<long> _commandFailures;

	private readonly Histogram<double> _commandDuration;

	private readonly Counter<long> _sessionDisposeAbandoned;

	private readonly UpDownCounter<long> _sessionActive;

	private readonly Counter<long> _poolHits;

	private readonly Counter<long> _poolMisses;

	private readonly Counter<long> _poolEvictions;

	private readonly Counter<long> _poolDiscards;

	private readonly UpDownCounter<long> _leaseHeld;

	private readonly Counter<long> _leaseLost;

	private readonly Counter<long> _capabilityFailures;

	private readonly Counter<long> _operationRuns;

	private readonly Counter<long> _operationFailures;

	private readonly Histogram<double> _operationDuration;

	private readonly UpDownCounter<long> _endpointActive;

	private readonly UpDownCounter<long> _streamActive;

	private readonly Counter<long> _streamEvents;

	private readonly NetTillerHealthCounters? _health;

	/// <summary>Initializes a new instance of the <see cref="NetTillerMetrics"/> class.</summary>
	/// <param name="meterFactory">The optional meter factory; <see langword="null"/> selects the process-wide meter.</param>
	/// <param name="health">The counters of the health snapshot to update with every measurement, or <see langword="null"/> for none.</param>
	internal NetTillerMetrics(IMeterFactory? meterFactory, NetTillerHealthCounters? health = null)
	{
		MeterFactory = meterFactory;
		Meter = NetTillerTelemetry.GetMeter(meterFactory);
		_health = health;

		_connectAttempts = CreateCounter(Meter, NetTillerTelemetryCatalog.ConnectAttempts);
		_connectFailures = CreateCounter(Meter, NetTillerTelemetryCatalog.ConnectFailures);
		_connectRetries = CreateCounter(Meter, NetTillerTelemetryCatalog.ConnectRetries);
		_connectDuration = CreateDuration(Meter, NetTillerTelemetryCatalog.ConnectDuration);
		_commandRuns = CreateCounter(Meter, NetTillerTelemetryCatalog.CommandRuns);
		_commandFailures = CreateCounter(Meter, NetTillerTelemetryCatalog.CommandFailures);
		_commandDuration = CreateDuration(Meter, NetTillerTelemetryCatalog.CommandDuration);
		_sessionDisposeAbandoned = CreateCounter(Meter, NetTillerTelemetryCatalog.SessionDisposeAbandoned);
		_sessionActive = Meter.CreateUpDownCounter<long>(
			NetTillerTelemetryCatalog.SessionActive.Name,
			NetTillerTelemetryCatalog.SessionActive.Unit,
			NetTillerTelemetryCatalog.SessionActive.Description);
		_poolHits = CreateCounter(Meter, NetTillerTelemetryCatalog.PoolHits);
		_poolMisses = CreateCounter(Meter, NetTillerTelemetryCatalog.PoolMisses);
		_poolEvictions = CreateCounter(Meter, NetTillerTelemetryCatalog.PoolEvictions);
		_poolDiscards = CreateCounter(Meter, NetTillerTelemetryCatalog.PoolDiscards);
		_leaseHeld = Meter.CreateUpDownCounter<long>(
			NetTillerTelemetryCatalog.LeaseHeld.Name,
			NetTillerTelemetryCatalog.LeaseHeld.Unit,
			NetTillerTelemetryCatalog.LeaseHeld.Description);
		_leaseLost = CreateCounter(Meter, NetTillerTelemetryCatalog.LeaseLost);
		_capabilityFailures = CreateCounter(Meter, NetTillerTelemetryCatalog.CapabilityFailures);
		_operationRuns = CreateCounter(Meter, NetTillerTelemetryCatalog.OperationRuns);
		_operationFailures = CreateCounter(Meter, NetTillerTelemetryCatalog.OperationFailures);
		_operationDuration = CreateDuration(Meter, NetTillerTelemetryCatalog.OperationDuration);
		_endpointActive = Meter.CreateUpDownCounter<long>(
			NetTillerTelemetryCatalog.EndpointActive.Name,
			NetTillerTelemetryCatalog.EndpointActive.Unit,
			NetTillerTelemetryCatalog.EndpointActive.Description);
		_streamActive = Meter.CreateUpDownCounter<long>(
			NetTillerTelemetryCatalog.StreamActive.Name,
			NetTillerTelemetryCatalog.StreamActive.Unit,
			NetTillerTelemetryCatalog.StreamActive.Description);
		_streamEvents = CreateCounter(Meter, NetTillerTelemetryCatalog.StreamEvents);
	}

	/// <summary>Gets the meter factory the instruments were created with.</summary>
	/// <value>The factory, or <see langword="null"/> when the process-wide meter is used.</value>
	internal IMeterFactory? MeterFactory { get; }

	/// <summary>Gets the meter the instruments live on.</summary>
	/// <value>The meter named <see cref="NetTillerTelemetryNames.METER_NAME"/>.</value>
	internal Meter Meter { get; }

	/// <summary>Maps a failure to its bounded outcome tag value.</summary>
	/// <param name="exception">The failure, or <see langword="null"/> for success.</param>
	/// <returns>One of <c>success</c>, <c>canceled</c>, <c>auth</c>, <c>host_key</c>, <c>connect_timeout</c>,
	/// <c>connect</c>, <c>busy</c>, <c>read_timeout</c>, <c>prompt</c>, <c>config</c>, <c>commit_unknown</c>, <c>mode</c>,
	/// <c>unsupported</c>, <c>transfer</c>, <c>nettiller</c>, or <c>error</c>.</returns>
	internal static string OutcomeFor(Exception? exception) => NetTillerTagValues.OutcomeOf(exception);

	/// <summary>Records the start of a connection attempt.</summary>
	/// <param name="deviceType">The device type tag value.</param>
	internal void ConnectStarted(string deviceType)
	{
		_connectAttempts.Add(1, new KeyValuePair<string, object?>(NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTagValues.DeviceType(deviceType)));
		_health?.ConnectStarted();
	}

	/// <summary>Records the end of a connection attempt.</summary>
	/// <param name="deviceType">The device type tag value.</param>
	/// <param name="outcome">The outcome tag value.</param>
	/// <param name="duration">How long the attempt took.</param>
	internal void ConnectFinished(string deviceType, string outcome, TimeSpan duration)
	{
		TagList tags = TagsOf(deviceType, outcome);
		_connectDuration.Record(duration.TotalMilliseconds, tags);
		if (!string.Equals(outcome, OUTCOME_SUCCESS, StringComparison.Ordinal))
		{
			_connectFailures.Add(1, tags);
			_health?.ConnectFailed();
		}
	}

	/// <summary>Records that a connect attempt failed with a transient failure and will be repeated.</summary>
	/// <param name="deviceType">The device type tag value.</param>
	/// <param name="outcome">The outcome tag value of the attempt that failed.</param>
	internal void ConnectRetried(string deviceType, string outcome)
	{
		_connectRetries.Add(1, TagsOf(deviceType, outcome));
		_health?.ConnectRetried();
	}

	/// <summary>Records the start of an operation on an open session.</summary>
	/// <param name="deviceType">The device type tag value.</param>
	internal void CommandStarted(string deviceType)
	{
		_commandRuns.Add(1, new KeyValuePair<string, object?>(NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTagValues.DeviceType(deviceType)));
		_health?.CommandStarted();
	}

	/// <summary>Records the end of an operation on an open session.</summary>
	/// <param name="deviceType">The device type tag value.</param>
	/// <param name="outcome">The outcome tag value.</param>
	/// <param name="duration">How long the operation took.</param>
	internal void CommandFinished(string deviceType, string outcome, TimeSpan duration)
	{
		TagList tags = TagsOf(deviceType, outcome);
		_commandDuration.Record(duration.TotalMilliseconds, tags);
		if (!string.Equals(outcome, OUTCOME_SUCCESS, StringComparison.Ordinal))
		{
			_commandFailures.Add(1, tags);
			_health?.CommandFailed();
		}
	}

	/// <summary>Records the start of a typed operation, which <see cref="CommandStarted"/> records too.</summary>
	/// <param name="protocol">The telemetry name of the protocol.</param>
	/// <param name="access">The access of the operation.</param>
	/// <remarks>The health counters are left to the command instruments, so that an operation counts once there.</remarks>
	internal void OperationStarted(string? protocol, DeviceOperationAccess access) =>
		_operationRuns.Add(
			1,
			new KeyValuePair<string, object?>(NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME, NetTillerTagValues.Protocol(protocol)),
			new KeyValuePair<string, object?>(NetTillerTelemetryNames.ATTRIBUTE_OPERATION_ACCESS, NetTillerTagValues.Access(access)));

	/// <summary>Records the end of a typed operation.</summary>
	/// <param name="protocol">The telemetry name of the protocol.</param>
	/// <param name="access">The access of the operation.</param>
	/// <param name="outcome">The outcome tag value.</param>
	/// <param name="duration">How long the operation took.</param>
	internal void OperationFinished(string? protocol, DeviceOperationAccess access, string outcome, TimeSpan duration)
	{
		TagList tags = new()
		{
			new KeyValuePair<string, object?>(NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME, NetTillerTagValues.Protocol(protocol)),
			new KeyValuePair<string, object?>(NetTillerTelemetryNames.ATTRIBUTE_OPERATION_ACCESS, NetTillerTagValues.Access(access)),
			new KeyValuePair<string, object?>(NetTillerTelemetryNames.TAG_OUTCOME, NetTillerTagValues.Outcome(outcome)),
		};
		_operationDuration.Record(duration.TotalMilliseconds, tags);
		if (!string.Equals(outcome, OUTCOME_SUCCESS, StringComparison.Ordinal))
		{
			_operationFailures.Add(1, tags);
		}
	}

	/// <summary>Records that an endpoint lease is lent now.</summary>
	/// <param name="protocol">The telemetry name of the protocol.</param>
	/// <remarks>Every call is paired with one <see cref="EndpointClosed"/> when the lease is disposed, or the count drifts.</remarks>
	internal void EndpointOpened(string? protocol) =>
		_endpointActive.Add(1, new KeyValuePair<string, object?>(NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME, NetTillerTagValues.Protocol(protocol)));

	/// <summary>Records that an endpoint lease that was lent is disposed.</summary>
	/// <param name="protocol">The telemetry name of the protocol.</param>
	internal void EndpointClosed(string? protocol) =>
		_endpointActive.Add(-1, new KeyValuePair<string, object?>(NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME, NetTillerTagValues.Protocol(protocol)));

	/// <summary>Records that an event stream is open now.</summary>
	/// <param name="deviceType">The device type tag value.</param>
	/// <param name="protocol">The telemetry name of the protocol.</param>
	/// <remarks>Every call is paired with one <see cref="StreamClosed"/> when the stream ends, or the count drifts.</remarks>
	internal void StreamOpened(string deviceType, string? protocol) => _streamActive.Add(1, StreamTags(deviceType, protocol));

	/// <summary>Records that an event stream has ended.</summary>
	/// <param name="deviceType">The device type tag value.</param>
	/// <param name="protocol">The telemetry name of the protocol.</param>
	internal void StreamClosed(string deviceType, string? protocol) => _streamActive.Add(-1, StreamTags(deviceType, protocol));

	/// <summary>Records that a stream gave one event to its consumer.</summary>
	/// <param name="deviceType">The device type tag value.</param>
	/// <param name="protocol">The telemetry name of the protocol.</param>
	internal void StreamEventDelivered(string deviceType, string? protocol) => _streamEvents.Add(1, StreamTags(deviceType, protocol));

	/// <summary>Records a session close that was abandoned because it did not finish within <see cref="NetTillerOptions.SessionCloseTimeout"/>.</summary>
	/// <param name="deviceType">The device type tag value.</param>
	internal void SessionDisposeAbandoned(string deviceType)
	{
		_sessionDisposeAbandoned.Add(1, new KeyValuePair<string, object?>(NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTagValues.DeviceType(deviceType)));
		_health?.CloseAbandoned();
	}

	/// <summary>Records that a session is open now.</summary>
	/// <param name="deviceType">The device type tag value.</param>
	/// <remarks>Every call is paired with one <see cref="SessionClosed"/> when the session is released, or the count drifts.</remarks>
	internal void SessionOpened(string deviceType)
	{
		_sessionActive.Add(1, new KeyValuePair<string, object?>(NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTagValues.DeviceType(deviceType)));
		_health?.SessionOpened();
	}

	/// <summary>Records that a session that was open is closed.</summary>
	/// <param name="deviceType">The device type tag value.</param>
	internal void SessionClosed(string deviceType)
	{
		_sessionActive.Add(-1, new KeyValuePair<string, object?>(NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTagValues.DeviceType(deviceType)));
		_health?.SessionClosed();
	}

	/// <summary>Records that a call took a session from the pool.</summary>
	/// <param name="deviceType">The device type tag value.</param>
	internal void PoolHit(string deviceType)
	{
		_poolHits.Add(1, new KeyValuePair<string, object?>(NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTagValues.DeviceType(deviceType)));
		_health?.PoolHit();
	}

	/// <summary>Records that a call found no usable pooled session.</summary>
	/// <param name="deviceType">The device type tag value.</param>
	internal void PoolMiss(string deviceType)
	{
		_poolMisses.Add(1, new KeyValuePair<string, object?>(NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTagValues.DeviceType(deviceType)));
		_health?.PoolMiss();
	}

	/// <summary>Records that the pool closed an idle session on its own.</summary>
	/// <param name="deviceType">The device type tag value.</param>
	internal void PoolEvicted(string deviceType)
	{
		_poolEvictions.Add(1, new KeyValuePair<string, object?>(NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTagValues.DeviceType(deviceType)));
		_health?.PoolEvicted();
	}

	/// <summary>Records that a call gave a session back and the pool closed it instead of keeping it.</summary>
	/// <param name="deviceType">The device type tag value.</param>
	internal void PoolDiscarded(string deviceType)
	{
		_poolDiscards.Add(1, new KeyValuePair<string, object?>(NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTagValues.DeviceType(deviceType)));
		_health?.PoolDiscarded();
	}

	/// <summary>Records that a session lease is held by a caller now.</summary>
	/// <param name="deviceType">The device type tag value.</param>
	/// <remarks>Every call is paired with one <see cref="LeaseReleased"/> when the lease is disposed, or the count drifts.</remarks>
	internal void LeaseHeld(string deviceType) =>
		_leaseHeld.Add(1, new KeyValuePair<string, object?>(NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTagValues.DeviceType(deviceType)));

	/// <summary>Records that a session lease that a caller held is disposed.</summary>
	/// <param name="deviceType">The device type tag value.</param>
	internal void LeaseReleased(string deviceType) =>
		_leaseHeld.Add(-1, new KeyValuePair<string, object?>(NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTagValues.DeviceType(deviceType)));

	/// <summary>Records that the lease coordinator lost a lease while a caller held it.</summary>
	/// <param name="deviceType">The device type tag value.</param>
	internal void LeaseLost(string deviceType) =>
		_leaseLost.Add(1, new KeyValuePair<string, object?>(NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTagValues.DeviceType(deviceType)));

	/// <summary>Records that a capability provider failed while a lease asked it for a facility.</summary>
	/// <param name="deviceType">The device type tag value.</param>
	internal void CapabilityFailed(string deviceType) =>
		_capabilityFailures.Add(1, new KeyValuePair<string, object?>(NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTagValues.DeviceType(deviceType)));

	/// <summary>Records that a pooled session did not answer the health check of a reuse. Only the health counters see it; the metrics see the eviction that follows.</summary>
	internal void PoolHealthCheckFailed() => _health?.PoolHealthCheckFailed();

	/// <summary>Records that the number of idle pooled sessions changed.</summary>
	/// <param name="delta">Plus one when a session was pooled, minus one when it left the pool.</param>
	internal void PoolIdleChanged(int delta) => _health?.PoolIdleChanged(delta);

	/// <summary>Records that the number of pooled sessions that a call holds changed.</summary>
	/// <param name="delta">Plus one when a call got a session, minus one when it gave it back.</param>
	internal void PoolInUseChanged(int delta) => _health?.PoolInUseChanged(delta);

	private static Counter<long> CreateCounter(Meter meter, NetTillerInstrumentInfo info) =>
		meter.CreateCounter<long>(info.Name, info.Unit, info.Description);

	private static Histogram<double> CreateDuration(Meter meter, NetTillerInstrumentInfo info) =>
		meter.CreateHistogram<double>(
			info.Name,
			info.Unit,
			info.Description,
			tags: null,
			new InstrumentAdvice<double> { HistogramBucketBoundaries = _durationBuckets });

	private static TagList StreamTags(string deviceType, string? protocol) =>
	[
		new KeyValuePair<string, object?>(NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTagValues.DeviceType(deviceType)),
		new KeyValuePair<string, object?>(NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME, NetTillerTagValues.Protocol(protocol)),
	];

	private static TagList TagsOf(string deviceType, string outcome) =>
	[
		new KeyValuePair<string, object?>(NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTagValues.DeviceType(deviceType)),
		new KeyValuePair<string, object?>(NetTillerTelemetryNames.TAG_OUTCOME, NetTillerTagValues.Outcome(outcome)),
	];
}
