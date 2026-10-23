// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of <see cref="NetTillerOperationScope"/>, which the telemetry filter of the client calls around every operation: the shape and the contents of the span, the metrics, the health counters and the log lines it produces
/// together, and the guarantee that none of it carries device text or fails the operation.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerOperationScopeTests : IDisposable
{
	private const string HOSTILE = "HOSTILE-DEVICE-TEXT-7f3a";

	private readonly TelemetryMeterFactory _factory = new();

	private readonly ManualTimeProvider _time = new();

	private readonly NetTillerTelemetry _telemetry;

	private readonly MeterObservation _observation;

	private readonly string _host = $"scope-{Guid.NewGuid():N}.example.test";

	public NetTillerOperationScopeTests()
	{
		_telemetry = new NetTillerTelemetry(_factory, _time);
		_observation = MeterObservation.Of(_factory);
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		_observation.Dispose();
		_factory.Dispose();
	}

	private NetTillerOperationContext Context(string? deviceType = "linux", string? transport = "ssh", Guid? session = null, string? domain = null, string? host = null, int port = 22) =>
		new(host ?? _host, port, deviceType, transport, session, domain);

	private static object? Tag(Activity span, string key) => span.GetTagItem(key);

	/// <summary>
	/// Verifies the span, the metrics and the health of a connection that succeeds.
	/// </summary>
	[Fact]
	public void Connect_WhenItSucceeds_RecordsAClientSpanTheConnectionMetricsAndTheHealth()
	{
		// Arrange
		using SpanCapture spans = SpanCapture.ForHost(_host);
		Guid session = Guid.CreateVersion7();

		// Act
		using (NetTillerOperationScope scope = _telemetry.StartOperation(NetTillerOperation.Connect, Context(session: session, domain: "lab")))
		{
			_time.Advance(TimeSpan.FromMilliseconds(250));
			scope.Succeeded();
		}

		// Assert
		Activity span = Assert.Single(spans.Spans);
		Assert.Equal("nettiller.connect", span.OperationName);
		Assert.Equal(ActivityKind.Client, span.Kind);
		Assert.Equal(ActivityStatusCode.Unset, span.Status);
		Assert.Equal(NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME, span.Source.Name);
		Assert.Equal(_host, Tag(span, "server.address"));
		Assert.Equal(22, Tag(span, "server.port"));
		Assert.Equal("tcp", Tag(span, "network.transport"));
		Assert.Equal("ssh", Tag(span, "network.protocol.name"));
		Assert.Equal("linux", Tag(span, "goldbull.nettiller.device_type"));
		Assert.Equal(session.ToString("N"), Tag(span, "goldbull.nettiller.session.id"));
		Assert.Equal("success", Tag(span, "goldbull.nettiller.outcome"));
		Assert.Null(Tag(span, "error.type"));
		Assert.Empty(span.Events);

		Assert.Single(_observation.Of("nettiller.session.connect.attempts"));
		Assert.Equal(250, Assert.Single(_observation.Of("nettiller.session.connect.duration")).Value);
		Assert.Empty(_observation.Of("nettiller.session.connect.failures"));
		Assert.Empty(_observation.Of("nettiller.command.runs"));

		NetTillerHealthSnapshot health = _telemetry.Health.GetSnapshot();
		Assert.Equal(1, health.ConnectAttempts);
		Assert.Equal(0, health.ConnectFailures);
		Assert.Equal(_time.GetUtcNow(), health.LastSuccessAt);
		Assert.Contains("lab", health.LastSuccessByDomain.Keys);
	}

	/// <summary>
	/// Verifies that a failure the library does not raise gets the error type of the category that the classifier of the container gives it, and that the message of the foreign exception is not recorded.
	/// </summary>
	[Fact]
	public void Command_WhenItFailsWithAForeignFailureThatAClassifierKnows_RecordsTheErrorTypeOfTheCategory()
	{
		// Arrange
		using SpanCapture spans = SpanCapture.ForHost(_host);
		FailureClassifierChain classifiers = new([new ForeignReadClassifier()]);

		// Act
		using (NetTillerOperationScope scope = _telemetry.StartOperation(NetTillerOperation.Command, Context()))
		{
			scope.Failed(new InvalidOperationException(HOSTILE), classifiers);
		}

		// Assert
		Activity span = Assert.Single(spans.Spans);
		Assert.Equal("read_failed", Tag(span, "error.type"));
		Assert.Equal("read_failed", span.StatusDescription);
		Assert.DoesNotContain(HOSTILE, string.Join('|', span.TagObjects.Select(static tag => tag.Value)), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that without a classifier the same foreign failure keeps the other error type, so the classifier is what changes it.
	/// </summary>
	[Fact]
	public void Command_WhenItFailsWithAForeignFailureAndNoClassifier_RecordsTheOtherErrorType()
	{
		// Arrange
		using SpanCapture spans = SpanCapture.ForHost(_host);

		// Act
		using (NetTillerOperationScope scope = _telemetry.StartOperation(NetTillerOperation.Command, Context()))
		{
			scope.Failed(new InvalidOperationException(HOSTILE));
		}

		// Assert
		Assert.Equal(NetTillerTelemetryNames.ERROR_TYPE_OTHER, Tag(Assert.Single(spans.Spans), "error.type"));
	}

	/// <summary>
	/// Verifies the span, the metrics and the health of a command that fails with a NetTiller failure, and that the failure shows as bounded values and a type name only.
	/// </summary>
	[Fact]
	public void Command_WhenItFailsWithANetTillerFailure_RecordsBoundedFailureData()
	{
		// Arrange
		using SpanCapture spans = SpanCapture.ForHost(_host);
		DeviceReadTimeoutException failure = new("The device did not answer in time.", new IOException(HOSTILE));

		// Act
		using (NetTillerOperationScope scope = _telemetry.StartOperation(NetTillerOperation.Command, Context()))
		{
			_time.Advance(TimeSpan.FromSeconds(30));
			scope.Failed(failure);
		}

		// Assert
		Activity span = Assert.Single(spans.Spans);
		Assert.Equal("nettiller.command", span.OperationName);
		Assert.Equal(ActivityStatusCode.Error, span.Status);
		Assert.Equal("read_timeout", span.StatusDescription);
		Assert.Equal("read_timeout", Tag(span, "error.type"));
		Assert.Equal("read_timeout", Tag(span, "goldbull.nettiller.outcome"));
		ActivityEvent exceptionEvent = Assert.Single(span.Events);
		Assert.Equal("exception", exceptionEvent.Name);
		KeyValuePair<string, object?> eventTag = Assert.Single(exceptionEvent.Tags);
		Assert.Equal(("exception.type", "DeviceReadTimeoutException"), (eventTag.Key, eventTag.Value));

		Assert.Single(_observation.Of("nettiller.command.runs"));
		ObservedMeasurement failureMeasurement = Assert.Single(_observation.Of("nettiller.command.failures"));
		Assert.Equal("read_timeout", failureMeasurement.Tags["outcome"]);
		Assert.Equal(30000, Assert.Single(_observation.Of("nettiller.command.duration")).Value);
		Assert.Empty(_observation.Of("nettiller.session.connect.attempts"));

		NetTillerHealthSnapshot health = _telemetry.Health.GetSnapshot();
		Assert.Equal(1, health.CommandFailures);
		Assert.Null(health.LastSuccessAt);
	}

	/// <summary>
	/// Verifies that no hostile text reaches a span (tags, status, events), a metric tag, or a log line, however the exception carries it.
	/// </summary>
	[Fact]
	public void Failed_WithHostileText_NeverReachesASpanAMetricOrALog()
	{
		// Arrange
		using SpanCapture spans = SpanCapture.ForHost(_host);
		EventLogger logger = new();
		Exception failure = new AggregateException(
			HOSTILE,
			new InvalidOperationException(HOSTILE, new IOException(HOSTILE)),
			new DeviceConnectionException("Connecting failed.", new TimeoutException(HOSTILE)));
		failure.Data["peer"] = HOSTILE;

		// Act
		using (NetTillerOperationScope scope = _telemetry.StartOperation(NetTillerOperation.Connect, Context(deviceType: HOSTILE + " not a device type"), logger))
		{
			scope.Failed(failure);
		}

		// Assert
		Activity span = Assert.Single(spans.Spans);
		string everything = string.Join(
			'|',
			span.TagObjects.Select(static tag => $"{tag.Key}={tag.Value}")
				.Concat(span.Events.SelectMany(static e => e.Tags.Select(static tag => $"{tag.Key}={tag.Value}")))
				.Append(span.StatusDescription)
				.Append(span.DisplayName));
		Assert.DoesNotContain(HOSTILE, everything, StringComparison.Ordinal);
		Assert.DoesNotContain(HOSTILE, string.Join('|', _observation.Measurements.SelectMany(static m => m.Tags.Values).Select(static v => v?.ToString())), StringComparison.Ordinal);
		Assert.DoesNotContain(HOSTILE, logger.AllText, StringComparison.Ordinal);
		Assert.Equal("other", Tag(span, "goldbull.nettiller.device_type"));
		Assert.Equal("error", Tag(span, "goldbull.nettiller.outcome"));
		Assert.Equal("connect_failed", Tag(span, "error.type"));
	}

	/// <summary>
	/// Verifies that a failure which is not a NetTiller failure maps to the fallback values, and a cancellation to its own.
	/// </summary>
	/// <param name="kind">Which failure.</param>
	/// <param name="outcome">The expected outcome.</param>
	/// <param name="errorType">The expected error type.</param>
	[Theory]
	[InlineData("plain", "error", "_OTHER")]
	[InlineData("canceled", "canceled", "canceled")]
	[InlineData("unclassified", "nettiller", "unknown")]
	public void Failed_MapsTheKindOfFailureToBoundedValues(string kind, string outcome, string errorType)
	{
		// Arrange
		using SpanCapture spans = SpanCapture.ForHost(_host);
		Exception failure = kind switch
		{
			"plain" => new InvalidOperationException(HOSTILE),
			"canceled" => new OperationCanceledException(HOSTILE),
			_ => new NetTillerException("An unclassified failure."),
		};

		// Act
		using (NetTillerOperationScope scope = _telemetry.StartOperation(NetTillerOperation.Command, Context()))
		{
			scope.Failed(failure);
		}

		// Assert
		Activity span = Assert.Single(spans.Spans);
		Assert.Equal(outcome, Tag(span, "goldbull.nettiller.outcome"));
		Assert.Equal(errorType, Tag(span, "error.type"));
		Assert.Equal(ActivityStatusCode.Error, span.Status);
		Assert.Equal(outcome, Assert.Single(_observation.Of("nettiller.command.failures")).Tags["outcome"]);
	}

	/// <summary>
	/// Verifies that a scope disposed without an outcome is recorded as a failure, because an exception that escaped is the likelier reason.
	/// </summary>
	[Fact]
	public void Dispose_WithoutAnOutcome_RecordsAFailure()
	{
		// Arrange
		using SpanCapture spans = SpanCapture.ForHost(_host);

		// Act
		NetTillerOperationScope scope = _telemetry.StartOperation(NetTillerOperation.Command, Context());
		scope.Dispose();
		scope.Dispose();

		// Assert
		Activity span = Assert.Single(spans.Spans);
		Assert.Equal(ActivityStatusCode.Error, span.Status);
		Assert.Equal("error", Tag(span, "goldbull.nettiller.outcome"));
		Assert.Single(_observation.Of("nettiller.command.failures"));
		Assert.Single(_observation.Of("nettiller.command.runs"));
	}

	/// <summary>
	/// Verifies that only the first outcome counts, so a success followed by a late failure (or the reverse) is not recorded twice.
	/// </summary>
	[Fact]
	public void SucceededAndFailed_OnlyTheFirstOutcomeCounts()
	{
		// Arrange
		using SpanCapture spans = SpanCapture.ForHost(_host);

		// Act
		using (NetTillerOperationScope scope = _telemetry.StartOperation(NetTillerOperation.Command, Context()))
		{
			scope.Succeeded();
			scope.Failed(new InvalidOperationException("late"));
			scope.Succeeded();
		}

		// Assert
		Activity span = Assert.Single(spans.Spans);
		Assert.Equal(ActivityStatusCode.Unset, span.Status);
		Assert.Single(_observation.Of("nettiller.command.duration"));
		Assert.Empty(_observation.Of("nettiller.command.failures"));
	}

	/// <summary>
	/// Verifies, for every operation, the name and the kind of its span and which family of instruments it records: the connection instruments for a connect, the operation instruments for the rest.
	/// </summary>
	/// <param name="operationName">The name of the operation.</param>
	/// <param name="spanName">The expected span name.</param>
	/// <param name="connection">Whether the connection instruments are expected.</param>
	[Theory]
	[InlineData(nameof(NetTillerOperation.Connect), "nettiller.connect", true)]
	[InlineData(nameof(NetTillerOperation.Command), "nettiller.command", false)]
	[InlineData(nameof(NetTillerOperation.ConfigSend), "nettiller.config.send", false)]
	[InlineData(nameof(NetTillerOperation.ConfigGet), "nettiller.config.get", false)]
	[InlineData(nameof(NetTillerOperation.FileTransfer), "nettiller.file.transfer", false)]
	[InlineData(nameof(NetTillerOperation.Detect), "nettiller.detect", false)]
	public void EveryOperation_HasItsSpanAndItsFamilyOfInstruments(string operationName, string spanName, bool connection)
	{
		// Arrange
		NetTillerOperation operation = Enum.Parse<NetTillerOperation>(operationName);
		using SpanCapture spans = SpanCapture.ForHost(_host);

		// Act
		using (NetTillerOperationScope scope = _telemetry.StartOperation(operation, Context()))
		{
			scope.Succeeded();
		}

		// Assert
		Activity span = Assert.Single(spans.Spans);
		Assert.Equal(spanName, span.OperationName);
		Assert.Equal(ActivityKind.Client, span.Kind);
		Assert.Equal(connection ? 1 : 0, _observation.Of("nettiller.session.connect.attempts").Count);
		Assert.Equal(connection ? 0 : 1, _observation.Of("nettiller.command.runs").Count);
		Assert.Contains(NetTillerTelemetryCatalog.Spans, info => info.Name == spanName);
	}

	/// <summary>
	/// Verifies that the catalogue and the enumeration agree: every operation has exactly one span, in order.
	/// </summary>
	[Fact]
	public void Operations_MapOneToOneOntoTheSpansOfTheCatalogue()
	{
		// Arrange
		NetTillerOperation[] operations = Enum.GetValues<NetTillerOperation>();

		// Act
		List<string> names = [.. operations.Select(static operation => NetTillerTelemetryCatalog.SpanOf(operation).Name)];

		// Assert
		Assert.Equal(NetTillerTelemetryCatalog.Spans.Count, operations.Length);
		Assert.Equal(NetTillerTelemetryCatalog.Spans.Select(static span => span.Name), names);
		Assert.Throws<ArgumentOutOfRangeException>(() => NetTillerTelemetryCatalog.SpanOf((NetTillerOperation)99));
		Assert.Equal("config.send", NetTillerTelemetryCatalog.ShortNameOf(NetTillerOperation.ConfigSend));
	}

	/// <summary>
	/// Verifies that a span started inside another activity is its child, so a span of an orchestration activity and the device spans form one trace.
	/// </summary>
	[Fact]
	public void Span_StartedInsideAnActivity_IsItsChild()
	{
		// Arrange
		using SpanCapture spans = SpanCapture.ForHost(_host);
		using ActivitySource caller = new("NetTiller.Tests.Caller");
		using ActivityListener callerListener = new()
		{
			ShouldListenTo = static source => source.Name == "NetTiller.Tests.Caller",
			Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
		};
		ActivitySource.AddActivityListener(callerListener);
		using Activity root = caller.StartActivity("caller")!;

		// Act
		using (NetTillerOperationScope scope = _telemetry.StartOperation(NetTillerOperation.Command, Context()))
		{
			scope.Succeeded();
		}

		// Assert
		Activity span = Assert.Single(spans.Spans);
		Assert.Equal(root.TraceId, span.TraceId);
		Assert.Equal(root.SpanId, span.ParentSpanId);
		Assert.Same(root, Activity.Current);
	}

	/// <summary>
	/// Verifies that a missing host or port leaves the attributes out instead of inventing a value, and that a device type of another shape is bounded.
	/// </summary>
	[Fact]
	public void Span_WithoutAnEndpoint_OmitsTheEndpointAttributes()
	{
		// Arrange
		using SpanCapture capture = new(static activity => string.Equals(activity.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_DEVICE_TYPE) as string, "other", StringComparison.Ordinal) && activity.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_SERVER_ADDRESS) is null && activity.GetTagItem("goldbull.nettiller.session.id") is null);

		// Act
		using (NetTillerOperationScope scope = _telemetry.StartOperation(NetTillerOperation.Detect, new NetTillerOperationContext(null, 0, "sw01.example.com")))
		{
			scope.Succeeded();
		}

		// Assert
		Activity span = capture.Spans[^1];
		Assert.Null(Tag(span, "server.address"));
		Assert.Null(Tag(span, "server.port"));
		Assert.Equal("other", Tag(span, "network.protocol.name"));
		Assert.Equal("other", Tag(span, "goldbull.nettiller.device_type"));
	}

	/// <summary>
	/// Verifies the log lines of an operation that succeeds: Debug only, with the ids of the lifecycle block, a log scope with bounded fields, and nothing that is not bounded.
	/// </summary>
	[Fact]
	public void Logs_OfASuccessfulOperation_AreDebugLinesWithABoundedScope()
	{
		// Arrange
		EventLogger logger = new();

		// Act
		using (NetTillerOperationScope scope = _telemetry.StartOperation(NetTillerOperation.ConfigSend, Context(deviceType: "cisco_ios"), logger))
		{
			_time.Advance(TimeSpan.FromMilliseconds(40));
			scope.Succeeded();
		}

		// Assert
		Assert.Equal([9000, 9001], logger.Events.Select(static e => e.EventId));
		Assert.All(logger.Events, static e => Assert.Equal(LogLevel.Debug, e.Level));
		Assert.Equal(["OperationStarted", "OperationCompleted"], logger.Events.Select(static e => e.EventName));
		Assert.Equal(40, (double)logger.Events[1].State["ElapsedMs"]!);
		Assert.Equal(_host, logger.Events[1].State["Host"]);
		IReadOnlyDictionary<string, object?> scopeFields = Assert.Single(logger.Scopes);
		Assert.Equal(["Operation", "DeviceType", "Protocol"], scopeFields.Keys);
		Assert.Equal("config.send", scopeFields["Operation"]);
		Assert.Equal("cisco_ios", scopeFields["DeviceType"]);
		Assert.Equal("ssh", scopeFields["Protocol"]);
	}

	/// <summary>
	/// Verifies that a context whose domain has no descriptor reports the protocol of its transport name, on the span and in the log scope: a name of the shape of a protocol key is its own value, any other name is the fallback.
	/// The expected values are fixed literals.
	/// </summary>
	/// <param name="transport">The transport name of the context.</param>
	/// <param name="expected">The protocol value on the span and in the log scope.</param>
	[Theory]
	[InlineData("serial", "serial")]
	[InlineData("netconf over carrier pigeon", "other")]
	public void Protocol_WhenTheContextHasNoDescriptor_IsTheBoundedTransportName(string transport, string expected)
	{
		// Arrange
		using SpanCapture spans = SpanCapture.ForHost(_host);
		EventLogger logger = new();

		// Act
		using (NetTillerOperationScope scope = _telemetry.StartOperation(NetTillerOperation.Connect, Context(transport: transport), logger))
		{
			scope.Succeeded();
		}

		// Assert
		Assert.Equal(expected, Tag(Assert.Single(spans.Spans), "network.protocol.name"));
		Assert.Equal(expected, Assert.Single(logger.Scopes)["Protocol"]);
	}

	/// <summary>
	/// Verifies the log line of an operation that fails: one Debug line with the failure fields, the fixed message of the NetTiller failure as its reason, and no exception object.
	/// </summary>
	[Fact]
	public void Logs_OfAFailedOperation_AreOneDebugLineWithTheFailureFields()
	{
		// Arrange
		EventLogger logger = new();

		// Act
		using (NetTillerOperationScope scope = _telemetry.StartOperation(NetTillerOperation.Command, Context(), logger))
		{
			scope.Failed(new DeviceBusyException("The device is busy.", new IOException(HOSTILE)));
		}

		// Assert
		LoggedEvent failed = Assert.Single(logger.Events, static e => e.EventId == 9002);
		Assert.Equal(LogLevel.Debug, failed.Level);
		Assert.Null(failed.Exception);
		Assert.Equal("busy", failed.State["Outcome"]);
		Assert.Equal(NetTillerFailureKind.DeviceBusy, failed.State["FailureKind"]);
		Assert.Equal(true, failed.State["Retriable"]);
		Assert.Equal(DeviceStateImpact.None, failed.State["StateImpact"]);
		Assert.Equal("DeviceBusyException", failed.State["ExceptionType"]);
		Assert.Equal("The device is busy.", failed.State["Reason"]);
		Assert.DoesNotContain(HOSTILE, logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain(logger.Events, static e => e.Level > LogLevel.Debug);
	}

	/// <summary>
	/// Verifies that telemetry never fails the operation it observes: a logger that throws from every member, and a span listener that throws when a span of this test stops, change nothing for the caller, the metrics are
	/// still recorded, and the log scope is still closed.
	/// </summary>
	[Fact]
	public void Telemetry_WhenALoggerAndAListenerThrow_NeverFailsTheOperation()
	{
		// Arrange
		string host = _host;
		using SpanCapture broken = new(
			static _ => false,
			onStopped: activity =>
			{
				if (string.Equals(activity.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_SERVER_ADDRESS) as string, host, StringComparison.Ordinal))
				{
					throw new InvalidOperationException("The listener is broken.");
				}
			});
		ThrowingLogger throwing = new();
		ScopeTrackingLogger tracking = new();

		// Act
		Exception? onLogger = Record.Exception(() =>
		{
			using NetTillerOperationScope scope = _telemetry.StartOperation(NetTillerOperation.Command, Context(), throwing);
			scope.Failed(new DeviceBusyException("busy"));
		});
		Exception? onListener = Record.Exception(() =>
		{
			using NetTillerOperationScope scope = _telemetry.StartOperation(NetTillerOperation.Command, Context(), tracking);
			scope.Succeeded();
		});

		// Assert
		Assert.Null(onLogger);
		Assert.Null(onListener);
		Assert.Equal(2, _observation.Of("nettiller.command.runs").Count);
		Assert.Single(_observation.Of("nettiller.command.failures"));
		Assert.Equal(1, tracking.Begun);
		Assert.Equal(1, tracking.Ended);
	}

	/// <summary>
	/// Verifies the argument check of <see cref="NetTillerOperationScope.Failed"/>.
	/// </summary>
	[Fact]
	public void Failed_WithANullException_Throws()
	{
		// Arrange
		using NetTillerOperationScope scope = _telemetry.StartOperation(NetTillerOperation.Command, Context());

		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => scope.Failed(null!));
	}

	/// <summary>
	/// Verifies that the explicit session calls feed the gauge and the health.
	/// </summary>
	[Fact]
	public void SessionOpenedAndClosed_FeedTheGaugeAndTheHealth()
	{
		// Arrange and Act
		_telemetry.SessionOpened("linux");
		_telemetry.SessionOpened("sw01.example.com");
		_telemetry.SessionClosed("linux");

		// Assert
		Assert.Equal([1d, 1d, -1d], _observation.Of("nettiller.session.active").Select(static m => m.Value));
		Assert.Equal(["linux", "other", "linux"], _observation.Of("nettiller.session.active").Select(static m => (string)m.Tags["device.type"]!));
		Assert.Equal(1, _telemetry.Health.GetSnapshot().ActiveSessions);
	}

	private sealed class ForeignReadClassifier : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) => new FailureClassification(NetTillerFailureKind.ReadFailed, IsRetriable: true, DeviceStateImpact.Unknown);
	}
}
