// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Records each repeat of a connect step: an event on the connect span, the repeats counter, and a Debug line.
/// </summary>
/// <remarks>
/// <para>
/// Only bounded values leave this class: the device type, the outcome and the error type of the failed attempt (closed sets), the number of the attempt and the wait. The host, the port, the message of the failure
/// and the session are never recorded, so the counter has no per-device series. Nothing here fails the connect step: whatever a listener or a logger throws is swallowed.
/// </para>
/// <para>
/// The package creates no meter and no activity source: the counter is the one of the telemetry of the client (<see cref="NetTillerTelemetry.ConnectRetried"/>), and the event is added to the connect span the client hands over,
/// with the attribute keys of <see cref="NetTillerTelemetryNames"/>. The Debug line is the log message of this package (<see cref="ResilienceLogBlock"/>).
/// </para>
/// </remarks>
/// <param name="telemetry">The telemetry the repeat is counted in.</param>
/// <param name="deviceType">The device type of the call.</param>
/// <param name="span">The connect span of the call, or <see langword="null"/> when the call has none of its own; a probe runs inside the connect span that its filter started, which is then taken from <see cref="Activity.Current"/>.</param>
/// <param name="logger">The logger of the Debug line, or <see langword="null"/>.</param>
internal sealed partial class ConnectRetryTelemetry(NetTillerTelemetry telemetry, string deviceType, Activity? span, ILogger? logger) : IConnectRetryObserver
{
	private readonly string _deviceType = NetTillerTelemetry.BoundDeviceType(deviceType);

	private readonly Activity? _span = span ?? CurrentNetTillerSpan();

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Telemetry must never fail the connect step it observes.")]
	public void Retrying(ConnectRetry retry)
	{
		try
		{
			DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(retry.Failure);
			string errorType = diagnostic.IsClassified ? NetTillerTelemetry.BoundErrorType(diagnostic.FailureKind) : NetTillerTelemetryNames.ERROR_TYPE_OTHER;
			telemetry.ConnectRetried(_deviceType, retry.Failure);

			if (_span is { IsAllDataRequested: true })
			{
				_ = _span.AddEvent(new ActivityEvent(
					NetTillerTelemetryNames.EVENT_CONNECT_RETRY,
					tags: new ActivityTagsCollection
					{
						{ NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE, errorType },
						{ NetTillerTelemetryNames.ATTRIBUTE_RETRY_ATTEMPT, retry.Attempt },
						{ NetTillerTelemetryNames.ATTRIBUTE_RETRY_DELAY_MS, retry.Delay.TotalMilliseconds },
					}));
			}

			if (logger is not null)
			{
				ConnectRetrying(logger, _deviceType, retry.Attempt, retry.MaxAttempts, retry.Delay.TotalMilliseconds, errorType);
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	/// <summary>Logs that the connect step of a call failed with a transient failure and will be repeated after a wait.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="deviceType">The device type (bounded).</param>
	/// <param name="attempt">The number of the attempt that failed, from 1.</param>
	/// <param name="maxAttempts">The most attempts the connect step makes.</param>
	/// <param name="delayMs">The wait before the next attempt, in milliseconds.</param>
	/// <param name="errorType">The category of the failure (bounded, see <see cref="NetTillerTelemetryNames.ErrorTypes"/>).</param>
	[LoggerMessage(EventId = ResilienceLogBlock.CONNECT_RETRYING, EventName = "ConnectRetrying", Level = LogLevel.Debug, Message = "The connect step failed and will be repeated. DeviceType={DeviceType}, Attempt={Attempt}, MaxAttempts={MaxAttempts}, DelayMs={DelayMs}, ErrorType={ErrorType}.")]
	private static partial void ConnectRetrying(ILogger logger, string deviceType, int attempt, int maxAttempts, double delayMs, string errorType);

	private static Activity? CurrentNetTillerSpan() =>
		Activity.Current is { } current && ReferenceEquals(current.Source, NetTillerTelemetry.ActivitySource) ? current : null;
}
