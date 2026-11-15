// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of what <see cref="ConnectRetryTelemetry"/> records for each repeat besides the log line: the repeat counter with the bounded device type and the outcome as its only tags, and the event on the
/// connect span with the category of the failure, the number of the attempt and the wait, and nothing that names the device or quotes the failure.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectRetryTelemetryTests : IDisposable
{
	private readonly TelemetryRig _rig = new();

	/// <inheritdoc/>
	public void Dispose() => _rig.Dispose();

	private static string NewHost() => $"retry-{Guid.NewGuid():N}.example.test";

	private static object? Tag(ActivityEvent activityEvent, string key) => activityEvent.Tags.Single(tag => tag.Key == key).Value;

	/// <summary>
	/// Verifies that each repeat is counted once, with the device type and the outcome of the failed attempt as the only tags: no host, port, user or session.
	/// </summary>
	[Fact]
	public void Retrying_CountsTheRepeatOnce_WithOnlyTheDeviceTypeAndTheOutcome()
	{
		// Arrange
		ConnectRetryTelemetry telemetry = _rig.Observer("Linux");

		// Act
		telemetry.Retrying(new ConnectRetry(1, 3, TimeSpan.FromMilliseconds(100), new DeviceConnectionException("refused by 10.9.8.7")));

		// Assert
		ObservedMeasurement measurement = Assert.Single(_rig.Meters.Of(NetTillerTelemetryNames.METRIC_CONNECT_RETRIES));
		Assert.Equal(1, measurement.Value);
		Assert.Equal(["device.type", "outcome"], measurement.Tags.Keys.Order(StringComparer.Ordinal));
		Assert.Equal("linux", measurement.Tags["device.type"]);
		Assert.Equal("connect", measurement.Tags["outcome"]);
	}

	/// <summary>
	/// Verifies that the outcome tag follows the type of the failure: a timed-out connection is counted as such, and a failure that is not a NetTiller failure falls back to the plain error outcome.
	/// </summary>
	/// <param name="failureType">The kind of failure.</param>
	/// <param name="expected">The outcome the counter is tagged with.</param>
	[Theory]
	[InlineData("timeout", "connect_timeout")]
	[InlineData("foreign", "error")]
	public void Retrying_TagsTheCounterWithTheOutcomeOfTheFailure(string failureType, string expected)
	{
		// Arrange
		ConnectRetryTelemetry telemetry = _rig.Observer("linux");
		Exception failure = failureType == "timeout" ? new DeviceConnectTimeoutException("slow") : new InvalidOperationException("foreign");

		// Act
		telemetry.Retrying(new ConnectRetry(1, 2, TimeSpan.Zero, failure));

		// Assert
		Assert.Equal(expected, Assert.Single(_rig.Meters.Of(NetTillerTelemetryNames.METRIC_CONNECT_RETRIES)).Tags["outcome"]);
	}

	/// <summary>
	/// Verifies that each repeat is an event of the span the client handed over, with the category of the failed attempt, its number and the wait, and nothing that names the device or quotes the failure.
	/// </summary>
	[Fact]
	public void Retrying_AddsAnEventToTheSpanOfTheCall()
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		using Activity span = StartSpan(host);
		ConnectRetryTelemetry telemetry = _rig.Observer("linux", span);

		// Act
		telemetry.Retrying(new ConnectRetry(2, 4, TimeSpan.FromMilliseconds(200), new DeviceConnectionException("refused by 10.9.8.7")));

		// Assert
		ActivityEvent retry = Assert.Single(span.Events);
		Assert.Equal("nettiller.connect.retry", retry.Name);
		Assert.Equal(["error.type", "goldbull.nettiller.retry.attempt", "goldbull.nettiller.retry.delay_ms"], retry.Tags.Select(static tag => tag.Key).Order(StringComparer.Ordinal));
		Assert.Equal("connect_failed", Tag(retry, "error.type"));
		Assert.Equal(2, Tag(retry, "goldbull.nettiller.retry.attempt"));
		Assert.Equal(200d, Tag(retry, "goldbull.nettiller.retry.delay_ms"));
		Assert.DoesNotContain("10.9.8.7", string.Join(';', retry.Tags.Select(static tag => tag.Value)), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a failure of a library under NetTiller is recorded on the span with the fallback error type.
	/// </summary>
	[Fact]
	public void Retrying_WithAFailureThatIsNotClassified_RecordsTheFallbackErrorTypeOnTheSpan()
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		using Activity span = StartSpan(host);
		ConnectRetryTelemetry telemetry = _rig.Observer("linux", span);

		// Act
		telemetry.Retrying(new ConnectRetry(1, 2, TimeSpan.Zero, new InvalidOperationException("vendor text")));

		// Assert
		Assert.Equal("_OTHER", Tag(Assert.Single(span.Events), "error.type"));
	}

	/// <summary>
	/// Verifies that a call without a span of its own (a probe runs inside the connect span of its filter) uses the current span of NetTiller, and that a current span of another source is left alone.
	/// </summary>
	[Fact]
	public void Retrying_WithoutASpan_UsesTheCurrentSpanOfNetTillerOnly()
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		using ActivitySource foreign = new("Foreign.Source." + Guid.NewGuid().ToString("N"));
		using ActivityListener foreignListener = new()
		{
			ShouldListenTo = source => ReferenceEquals(source, foreign),
			Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
		};
		ActivitySource.AddActivityListener(foreignListener);
		ConnectRetry retry = new(1, 2, TimeSpan.Zero, new DeviceConnectionException("down"));

		// Act: the observer takes the current span when it is created, as the client creates it at the start of the connect step
		int netTillerEvents;
		using (Activity netTiller = StartSpan(host))
		{
			_rig.Observer("linux").Retrying(retry);
			netTillerEvents = netTiller.Events.Count();
		}

		int foreignEvents;
		using (Activity otherSource = foreign.StartActivity("other")!)
		{
			_rig.Observer("linux").Retrying(retry);
			foreignEvents = otherSource.Events.Count();
		}

		// Assert
		Assert.Equal(1, netTillerEvents);
		Assert.Equal(0, foreignEvents);
	}

	/// <summary>
	/// Verifies that a span that nobody listens to (no data requested) gets no event, and that the repeat is still counted.
	/// </summary>
	[Fact]
	public void Retrying_WhenTheSpanRecordsNoData_AddsNoEvent()
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		using Activity span = StartSpan(host);
		span.IsAllDataRequested = false;
		ConnectRetryTelemetry telemetry = _rig.Observer("linux", span);

		// Act
		telemetry.Retrying(new ConnectRetry(1, 2, TimeSpan.Zero, new DeviceConnectionException("down")));

		// Assert
		Assert.Empty(span.Events);
		Assert.Single(_rig.Meters.Of(NetTillerTelemetryNames.METRIC_CONNECT_RETRIES));
	}

	private static Activity StartSpan(string host)
	{
		Activity span = NetTillerTelemetry.ActivitySource.StartActivity("nettiller.test.connect")!;
		_ = span.SetTag(NetTillerTelemetryNames.ATTRIBUTE_SERVER_ADDRESS, host);
		return span;
	}
}
