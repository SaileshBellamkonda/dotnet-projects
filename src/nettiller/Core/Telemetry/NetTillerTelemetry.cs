// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// The telemetry of NetTiller: the one activity source its spans start from, the one meter its instruments live on, and the counters the health snapshot reads.
/// </summary>
/// <remarks>
/// <para>
/// <b>For a host.</b> Subscribe to <see cref="NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME"/> and <see cref="NetTillerTelemetryNames.METER_NAME"/> (for example <c>AddSource</c> and <c>AddMeter</c> of OpenTelemetry). Nothing
/// is recorded for a span nobody listens to: <see cref="ActivitySource.StartActivity(string, ActivityKind)"/> returns <see langword="null"/> without a listener, and the attributes of a span are set only when the listener asked
/// for data.
/// </para>
/// <para>
/// <b>For a plugin.</b> Start spans from <see cref="ActivitySource"/> and create instruments on <see cref="GetMeter"/> (or on <see cref="Meter"/> when the service is resolved from the container), so that they land on
/// the same meter as the instruments of the engine, and bound every tag value with <see cref="BoundDeviceType"/> or a closed set of the plugin's own. A plugin never tags a metric with a host, a port, a user, a command or an
/// identifier of a session: those are attributes of a span only (see <see cref="NetTillerTelemetryNames"/>).
/// </para>
/// <para>
/// One instance is shared by every client of a service provider, so the instruments are created once per meter. The meter is created by the optional <see cref="IMeterFactory"/>; without one, a process-wide meter of the same
/// name and version is used.
/// </para>
/// </remarks>
public sealed class NetTillerTelemetry
{
	private static readonly ActivitySource _activitySource = new(NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME, NetTillerTelemetryNames.VERSION);

	private static readonly Meter _fallbackMeter = new(NetTillerTelemetryNames.METER_NAME, NetTillerTelemetryNames.VERSION);

	/// <summary>Initializes a new instance of the <see cref="NetTillerTelemetry"/> class.</summary>
	/// <param name="meterFactory">The optional meter factory; <see langword="null"/> selects the process-wide meter.</param>
	/// <param name="timeProvider">The clock of durations and of the health snapshot.</param>
	internal NetTillerTelemetry(IMeterFactory? meterFactory, TimeProvider timeProvider)
	{
		ArgumentNullException.ThrowIfNull(timeProvider);

		TimeProvider = timeProvider;
		HealthCounters = new NetTillerHealthCounters(timeProvider);
		Metrics = new NetTillerMetrics(meterFactory, HealthCounters);
		Health = new NetTillerHealth(HealthCounters, timeProvider);
	}

	/// <summary>Gets the activity source that every NetTiller span is started from.</summary>
	/// <value>The process-wide source named <see cref="NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME"/>.</value>
	public static ActivitySource ActivitySource => _activitySource;

	/// <summary>Gets the meter that the instruments of this instance are created on.</summary>
	/// <value>The meter named <see cref="NetTillerTelemetryNames.METER_NAME"/>.</value>
	public Meter Meter => Metrics.Meter;

	/// <summary>Gets the health of NetTiller, read from the counters this telemetry updates.</summary>
	/// <value>The health service of this instance.</value>
	public NetTillerHealth Health { get; }

	/// <summary>Gets the instruments of the engine.</summary>
	internal NetTillerMetrics Metrics { get; }

	/// <summary>Gets the counters behind <see cref="Health"/>.</summary>
	internal NetTillerHealthCounters HealthCounters { get; }

	/// <summary>Gets the clock of durations.</summary>
	internal TimeProvider TimeProvider { get; }

	/// <summary>Starts the telemetry of one operation: its span, its metrics, its health counters and its log scope.</summary>
	/// <param name="operation">The operation.</param>
	/// <param name="context">What may be said about the device.</param>
	/// <param name="logger">The logger of the Debug lines and of the log scope, or <see langword="null"/> for none.</param>
	/// <returns>The scope; dispose it when the operation is over.</returns>
	internal NetTillerOperationScope StartOperation(NetTillerOperation operation, in NetTillerOperationContext context, ILogger? logger = null) =>
		new(this, operation, context, logger);

	/// <summary>Records that a session is open now; pair every call with one <see cref="SessionClosed"/>.</summary>
	/// <param name="deviceType">The device type.</param>
	internal void SessionOpened(string? deviceType) => Metrics.SessionOpened(NetTillerTagValues.DeviceType(deviceType));

	/// <summary>Records that a session that was open is closed.</summary>
	/// <param name="deviceType">The device type.</param>
	internal void SessionClosed(string? deviceType) => Metrics.SessionClosed(NetTillerTagValues.DeviceType(deviceType));

	/// <summary>Records that a session lease is held by a caller now; pair every call with one <see cref="LeaseReleased"/>.</summary>
	/// <param name="deviceType">The device type.</param>
	internal void LeaseHeld(string? deviceType) => Metrics.LeaseHeld(NetTillerTagValues.DeviceType(deviceType));

	/// <summary>Records that a session lease that a caller held is disposed.</summary>
	/// <param name="deviceType">The device type.</param>
	internal void LeaseReleased(string? deviceType) => Metrics.LeaseReleased(NetTillerTagValues.DeviceType(deviceType));

	/// <summary>Records that the lease coordinator lost a lease while a caller held it.</summary>
	/// <param name="deviceType">The device type.</param>
	internal void LeaseLost(string? deviceType) => Metrics.LeaseLost(NetTillerTagValues.DeviceType(deviceType));

	/// <summary>Records that an endpoint lease is lent now; pair every call with one <see cref="EndpointClosed"/>.</summary>
	/// <param name="protocol">The telemetry name of the protocol, which is bounded before it is used as a tag.</param>
	internal void EndpointOpened(string? protocol) => Metrics.EndpointOpened(protocol);

	/// <summary>Records that an endpoint lease that was lent is disposed.</summary>
	/// <param name="protocol">The telemetry name of the protocol, which is bounded before it is used as a tag.</param>
	internal void EndpointClosed(string? protocol) => Metrics.EndpointClosed(protocol);

	/// <summary>Records that an event stream is open now; pair every call with one <see cref="StreamClosed"/>.</summary>
	/// <param name="deviceType">The device type, which is bounded before it is used as a tag.</param>
	/// <param name="protocol">The telemetry name of the protocol, which is bounded before it is used as a tag.</param>
	internal void StreamOpened(string deviceType, string? protocol) => Metrics.StreamOpened(deviceType, protocol);

	/// <summary>Records that an event stream has ended.</summary>
	/// <param name="deviceType">The device type, which is bounded before it is used as a tag.</param>
	/// <param name="protocol">The telemetry name of the protocol, which is bounded before it is used as a tag.</param>
	internal void StreamClosed(string deviceType, string? protocol) => Metrics.StreamClosed(deviceType, protocol);

	/// <summary>Records that a stream gave one event to its consumer.</summary>
	/// <param name="deviceType">The device type, which is bounded before it is used as a tag.</param>
	/// <param name="protocol">The telemetry name of the protocol, which is bounded before it is used as a tag.</param>
	internal void StreamEventDelivered(string deviceType, string? protocol) => Metrics.StreamEventDelivered(deviceType, protocol);

	/// <summary>Records that a capability provider failed while a lease asked it for a facility.</summary>
	/// <param name="deviceType">The device type.</param>
	internal void CapabilityFailed(string? deviceType) => Metrics.CapabilityFailed(NetTillerTagValues.DeviceType(deviceType));

	/// <summary>Counts one repeat of a connect step, in the retry counter of the engine and in the health counters behind <see cref="Health"/>.</summary>
	/// <param name="deviceType">The device type of the call; it is bounded as <see cref="BoundDeviceType"/> does before it is a tag.</param>
	/// <param name="failure">The failure of the attempt that will be repeated; only its outcome category (a closed set, see <see cref="NetTillerTelemetryNames.Outcomes"/>) is recorded, never its type name, its text or its data.</param>
	/// <exception cref="ArgumentNullException"><paramref name="failure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The retry policy of a package calls this once for each repeat, so the counter <see cref="NetTillerTelemetryNames.METRIC_CONNECT_RETRIES"/> stays on the one meter of NetTiller and the repeats show in the health snapshot. The tags are the bounded
	/// device type and the outcome of the failed attempt; there is no per-device series.
	/// </remarks>
	public void ConnectRetried(string deviceType, Exception failure)
	{
		ArgumentNullException.ThrowIfNull(failure);

		Metrics.ConnectRetried(NetTillerTagValues.DeviceType(deviceType), NetTillerTagValues.OutcomeOf(failure));
	}

	/// <summary>Gets the meter NetTiller publishes on, so that an instrument of a plugin lands next to the instruments of the engine.</summary>
	/// <param name="meterFactory">The meter factory of the host, or <see langword="null"/> when there is none.</param>
	/// <returns>The meter created by <paramref name="meterFactory"/> (which returns the same meter for the same name and version), or the process-wide meter when there is no factory. It is owned by the factory or by the process; do not dispose it.</returns>
	public static Meter GetMeter(IMeterFactory? meterFactory) =>
		meterFactory is null
			? _fallbackMeter
			: meterFactory.Create(new MeterOptions(NetTillerTelemetryNames.METER_NAME) { Version = NetTillerTelemetryNames.VERSION });

	/// <summary>Bounds a device type to the value a metric tag or a span attribute may take.</summary>
	/// <param name="deviceType">The device type as the registry knows it.</param>
	/// <returns>
	/// <see cref="NetTillerTelemetryNames.DEVICE_TYPE_UNKNOWN"/> for a missing or blank device type; the device type (letters folded to lower case) when it has at most
	/// <see cref="NetTillerTelemetryNames.DEVICE_TYPE_MAX_LENGTH"/> characters and only letters, digits, <c>_</c> and <c>-</c>; otherwise <see cref="NetTillerTelemetryNames.VALUE_OTHER"/>.
	/// </returns>
	public static string BoundDeviceType(string? deviceType) => NetTillerTagValues.DeviceType(deviceType);

	/// <summary>Bounds a failure kind to the value of the <c>error.type</c> attribute of a span event or a log argument.</summary>
	/// <param name="kind">The failure kind of a classified failure.</param>
	/// <returns>The value of the kind, one of <see cref="NetTillerTelemetryNames.ErrorTypes"/>; <see cref="NetTillerTelemetryNames.ERROR_TYPE_OTHER"/> for a kind this version does not know.</returns>
	public static string BoundErrorType(NetTillerFailureKind kind) => NetTillerTagValues.ErrorType(kind);
}
