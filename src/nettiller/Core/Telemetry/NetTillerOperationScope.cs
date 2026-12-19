// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// The telemetry of one operation: a span, the metrics, the health counters and the Debug log lines, started and finished together so that the four cannot disagree. The telemetry operation filter of the client calls it
/// around every operation.
/// </summary>
/// <remarks>
/// <para>
/// <b>Use.</b> <c>using NetTillerOperationScope scope = telemetry.StartOperation(...)</c>, then <see cref="Succeeded"/> on the success path, and <see cref="Failed"/> in the <see langword="catch"/> that rethrows. A scope that is
/// disposed without either is recorded as a failure with the outcome <c>error</c>, because an exception that escaped is the likelier reason. The first call to <see cref="Succeeded"/> or <see cref="Failed"/> wins.
/// </para>
/// <para>
/// <b>What it records.</b> A <see cref="NetTillerOperation.Connect"/> operation records the connection instruments, every other operation the operation instruments (the instruments of the client have always been split that way, so a probe
/// records the connection instruments only). A <see cref="NetTillerOperation.Management"/> operation records the instruments of the typed operations besides. The span is a client span named after the operation; its attributes
/// are the endpoint, the transport, the device type, the session id, the name and access of a typed operation, and on failure the outcome and the bounded <c>error.type</c>. A failed span has the status <see cref="ActivityStatusCode.Error"/> with the bounded error type as its description and one <c>exception</c> event that carries the sanitized type name only: never the
/// message, the stack trace, a command, output or a credential. The attributes are set only when a listener asked for data.
/// </para>
/// <para>
/// <b>Never fails the operation.</b> Whatever a listener, a meter provider or a logger throws is swallowed, because <see cref="Failed"/> runs inside a <see langword="catch"/> block and must not replace the exception it
/// reports. The scope records time with the <see cref="TimeProvider"/> of the telemetry, so it is deterministic under a fake clock; the duration of the span itself is the real one of the activity.
/// </para>
/// </remarks>
internal sealed class NetTillerOperationScope : IDisposable
{
	private readonly NetTillerTelemetry _telemetry;

	private readonly NetTillerOperation _operation;

	private readonly string _operationName;

	private readonly NetTillerOperationContext _context;

	private readonly string _deviceType;

	private readonly ILogger? _logger;

	private readonly Activity? _activity;

	private readonly IDisposable? _logScope;

	private readonly long _startTimestamp;

	private int _finished;

	private int _disposed;

	/// <summary>Initializes a new instance of the <see cref="NetTillerOperationScope"/> class and starts the span, the metrics and the log scope.</summary>
	/// <param name="telemetry">The telemetry the scope records into.</param>
	/// <param name="operation">The operation.</param>
	/// <param name="context">What the scope may say about the device.</param>
	/// <param name="logger">The logger of the Debug lines and of the log scope, or <see langword="null"/> for none.</param>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Telemetry must never fail the operation it observes.")]
	internal NetTillerOperationScope(NetTillerTelemetry telemetry, NetTillerOperation operation, in NetTillerOperationContext context, ILogger? logger)
	{
		ArgumentNullException.ThrowIfNull(telemetry);

		_telemetry = telemetry;
		_operation = operation;
		_operationName = NetTillerTelemetryCatalog.ShortNameOf(operation);
		_context = context;
		_deviceType = NetTillerTagValues.DeviceType(context.DeviceType);
		_logger = logger;
		_startTimestamp = telemetry.TimeProvider.GetTimestamp();

		try
		{
			_activity = NetTillerTelemetry.ActivitySource.StartActivity(NetTillerTelemetryCatalog.SpanOf(operation).Name, ActivityKind.Client);
			if (_activity is { IsAllDataRequested: true })
			{
				SetStartAttributes(_activity);
			}

			if (operation == NetTillerOperation.Connect)
			{
				telemetry.Metrics.ConnectStarted(_deviceType);
			}
			else
			{
				telemetry.Metrics.CommandStarted(_deviceType);
				if (operation == NetTillerOperation.Management)
				{
					telemetry.Metrics.OperationStarted(context.TelemetryName ?? context.TransportName, context.Access);
				}
			}

			if (logger is not null)
			{
				_logScope = logger.BeginScope<KeyValuePair<string, object?>[]>(
					[
						new("Operation", _operationName),
						new("DeviceType", _deviceType),
						new("Protocol", NetTillerTagValues.Protocol(context.TelemetryName ?? context.TransportName)),
					]);
				TelemetryLog.OperationStarted(logger, _operationName, context.Host ?? string.Empty, context.Port, _deviceType);
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	/// <summary>Gets the span of the operation.</summary>
	/// <value>The activity, or <see langword="null"/> when no listener is subscribed to the activity source.</value>
	internal Activity? Activity => _activity;

	/// <summary>Records the identifier of the session this operation opened, on the span, so that the transcript of the session can be matched to the trace.</summary>
	/// <param name="sessionId">The identifier of the session, which names its transcript.</param>
	/// <remarks>Does nothing without a listener. It never fails the operation.</remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Telemetry must never fail the operation it observes.")]
	internal void SessionOpened(Guid sessionId)
	{
		try
		{
			if (_activity is { IsAllDataRequested: true })
			{
				_ = _activity.SetTag(NetTillerTelemetryNames.ATTRIBUTE_SESSION_ID, sessionId.ToString("N", CultureInfo.InvariantCulture));
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	/// <summary>Records that the operation succeeded.</summary>
	/// <remarks>Only the first call to this method or to <see cref="Failed"/> has an effect.</remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Telemetry must never fail the operation it observes.")]
	internal void Succeeded()
	{
		if (Interlocked.Exchange(ref _finished, 1) != 0)
		{
			return;
		}

		try
		{
			TimeSpan elapsed = _telemetry.TimeProvider.GetElapsedTime(_startTimestamp);
			string outcome = NetTillerTelemetryNames.OUTCOME_SUCCESS;
			RecordMetrics(outcome, elapsed);
			_telemetry.HealthCounters.NoteSuccess(_context.CredentialDomain);

			if (_activity is { IsAllDataRequested: true })
			{
				_activity.SetTag(NetTillerTelemetryNames.ATTRIBUTE_OUTCOME, outcome);
			}

			if (_logger is not null)
			{
				TelemetryLog.OperationCompleted(_logger, _operationName, _context.Host ?? string.Empty, _context.Port, _deviceType, elapsed.TotalMilliseconds);
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	/// <summary>Records that the operation failed.</summary>
	/// <param name="exception">The failure. Its stack trace and data are never recorded, and of its message only what <see cref="DeviceExceptionSanitizer"/> keeps, with the secrets masked.</param>
	/// <param name="classifier">The classifiers of failures of the container, which give the error type of a failure that is not an exception of NetTiller, or <see langword="null"/> for none.</param>
	/// <param name="secrets">What makes the masker of the secrets of the call, or <see langword="null"/> for none.</param>
	/// <remarks>Only the first call to this method or to <see cref="Succeeded"/> has an effect.</remarks>
	/// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
	internal void Failed(Exception exception, IFailureClassifier? classifier = null, Func<SecretMasker>? secrets = null)
	{
		ArgumentNullException.ThrowIfNull(exception);

		if (Interlocked.Exchange(ref _finished, 1) != 0)
		{
			return;
		}

		TryRecordFailure(exception, classifier, secrets);
	}

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Telemetry must never fail the operation it observes.")]
	public void Dispose()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		if (Interlocked.Exchange(ref _finished, 1) == 0)
		{
			TryRecordFailure(new InvalidOperationException("The operation scope was disposed before the outcome of the operation was recorded."), classifier: null, secrets: null);
		}

		// Each step is guarded on its own: a listener that throws when the span stops must not leave the log scope open.
		try
		{
			_activity?.Dispose();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}

		try
		{
			_logScope?.Dispose();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Telemetry must never fail the operation it observes.")]
	private void TryRecordFailure(Exception exception, IFailureClassifier? classifier, Func<SecretMasker>? secrets)
	{
		try
		{
			RecordFailure(exception, classifier, secrets);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	private void RecordFailure(Exception exception, IFailureClassifier? classifier, Func<SecretMasker>? secrets)
	{
		TimeSpan elapsed = _telemetry.TimeProvider.GetElapsedTime(_startTimestamp);
		string outcome = NetTillerTagValues.OutcomeOf(exception);
		_telemetry.HealthCounters.NoteFailure(_context.CredentialDomain, outcome);
		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.DescribeMasked(exception, classifier, secrets is null ? null : text => secrets().Mask(text));
		string errorType = diagnostic.IsCanceled
			? NetTillerTelemetryNames.ERROR_TYPE_CANCELED
			: diagnostic.IsClassified
				? NetTillerTagValues.ErrorType(diagnostic.FailureKind)
				: NetTillerTelemetryNames.ERROR_TYPE_OTHER;
		RecordMetrics(outcome, elapsed);

		if (_activity is { IsAllDataRequested: true })
		{
			_activity.SetTag(NetTillerTelemetryNames.ATTRIBUTE_OUTCOME, outcome);
			_activity.SetTag(NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE, errorType);
			_activity.SetStatus(ActivityStatusCode.Error, errorType);
			_ = _activity.AddEvent(new ActivityEvent(
				NetTillerTelemetryNames.EVENT_EXCEPTION,
				tags: new ActivityTagsCollection { { NetTillerTelemetryNames.ATTRIBUTE_EXCEPTION_TYPE, diagnostic.ExceptionType } }));
		}

		if (_logger is not null)
		{
			TelemetryLog.OperationFailed(
				_logger,
				_operationName,
				_context.Host ?? string.Empty,
				_context.Port,
				_deviceType,
				outcome,
				diagnostic.FailureKind,
				diagnostic.IsRetriable,
				diagnostic.StateImpact,
				diagnostic.ExceptionType,
				elapsed.TotalMilliseconds,
				diagnostic.Message ?? string.Empty);
		}
	}

	private void RecordMetrics(string outcome, TimeSpan elapsed)
	{
		// The health of an endpoint protocol: only the scopes of the operation runner name one.
		if (_context.EndpointProtocol is { } protocol)
		{
			_telemetry.HealthCounters.Protocols.Finished(protocol, _operation, outcome, _context.ConnectStepOfAnOperation);
		}

		if (_operation == NetTillerOperation.Connect)
		{
			_telemetry.Metrics.ConnectFinished(_deviceType, outcome, elapsed);
		}
		else
		{
			_telemetry.Metrics.CommandFinished(_deviceType, outcome, elapsed);
			if (_operation == NetTillerOperation.Management)
			{
				_telemetry.Metrics.OperationFinished(_context.TelemetryName ?? _context.TransportName, _context.Access, outcome, elapsed);
			}
		}
	}

	private void SetStartAttributes(Activity activity)
	{
		if (!string.IsNullOrWhiteSpace(_context.Host))
		{
			_ = activity.SetTag(NetTillerTelemetryNames.ATTRIBUTE_SERVER_ADDRESS, _context.Host);
		}

		if (_context.Port > 0)
		{
			_ = activity.SetTag(NetTillerTelemetryNames.ATTRIBUTE_SERVER_PORT, _context.Port);
		}

		_ = activity.SetTag(NetTillerTelemetryNames.ATTRIBUTE_NETWORK_TRANSPORT, NetTillerTagValues.Transport(_context.NetworkTransport));
		_ = activity.SetTag(NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME, NetTillerTagValues.Protocol(_context.TelemetryName ?? _context.TransportName));
		_ = activity.SetTag(NetTillerTelemetryNames.ATTRIBUTE_DEVICE_TYPE, _deviceType);
		if (_operation == NetTillerOperation.Management)
		{
			_ = activity.SetTag(NetTillerTelemetryNames.ATTRIBUTE_OPERATION_NAME, NetTillerTagValues.OperationName(_context.OperationName));
			_ = activity.SetTag(NetTillerTelemetryNames.ATTRIBUTE_OPERATION_ACCESS, NetTillerTagValues.Access(_context.Access));
		}

		if (_context.SessionId is { } sessionId)
		{
			_ = activity.SetTag(NetTillerTelemetryNames.ATTRIBUTE_SESSION_ID, sessionId.ToString("N", CultureInfo.InvariantCulture));
		}
	}
}
