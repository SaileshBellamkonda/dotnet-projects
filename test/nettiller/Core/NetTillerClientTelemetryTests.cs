// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what a <see cref="NetTillerClient"/> call leaves in the telemetry: the span of the operation with the nested span of the connection, the metrics of both, the count of open sessions, and that nothing
/// of a device reaches them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientTelemetryTests
{
	private const string HOSTILE = "HOSTILE-DEVICE-TEXT-77b2";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static string NewHost() => $"tele-{Guid.NewGuid():N}.example.test";

	private static string? Tag(Activity span, string name) => span.GetTagItem(name) as string;

	private static Activity SpanNamed(SpanCapture spans, string name) => Assert.Single(spans.Spans, span => span.OperationName == name);

	/// <summary>
	/// Verifies that a command leaves one command span that contains one connect span, both successful, with the endpoint and the device type on the span and nothing but the device type and the outcome on the metrics.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_RecordsACommandSpanWithANestedConnectSpan()
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		using ClientRig rig = new();

		// Act
		_ = await rig.Client.SendCommandAsync(new DeviceTarget(host, Port: 2200), "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal([NetTillerTelemetryNames.SPAN_CONNECT, NetTillerTelemetryNames.SPAN_COMMAND], [.. spans.Spans.Select(static span => span.OperationName)]);
		Activity command = SpanNamed(spans, NetTillerTelemetryNames.SPAN_COMMAND);
		Activity connect = SpanNamed(spans, NetTillerTelemetryNames.SPAN_CONNECT);
		Assert.Equal(command.Id, connect.ParentId);
		Assert.Equal(ActivityKind.Client, command.Kind);
		foreach (Activity span in spans.Spans)
		{
			Assert.Equal(host, Tag(span, NetTillerTelemetryNames.ATTRIBUTE_SERVER_ADDRESS));
			Assert.Equal(2200, span.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_SERVER_PORT));
			Assert.Equal("linux", Tag(span, NetTillerTelemetryNames.ATTRIBUTE_DEVICE_TYPE));
			Assert.Equal(NetTillerTelemetryNames.OUTCOME_SUCCESS, Tag(span, NetTillerTelemetryNames.ATTRIBUTE_OUTCOME));
		}

		Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_COMMAND_RUNS));
		Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_COMMAND_DURATION));
		Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_ATTEMPTS));
		Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_DURATION));
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_COMMAND_FAILURES));
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_FAILURES));
		foreach (ObservedMeasurement measurement in rig.Observation.Measurements)
		{
			Assert.All(measurement.Tags.Keys, static key => Assert.Contains(key, (string[])[NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTelemetryNames.TAG_OUTCOME]));
			Assert.DoesNotContain(host, string.Join(';', measurement.Tags.Values.Select(static value => value?.ToString())), StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that the protocol attribute of the spans of a call is the telemetry name of the descriptor of the protocol of the credential domain, and not a name derived from the device type: the wire values <c>ssh</c>, <c>telnet</c> and
	/// <c>other</c> are unchanged, and a name of the grammar of a protocol key that a package declares is reported as it is.
	/// </summary>
	/// <param name="telemetryName">The telemetry name the descriptor declares.</param>
	[Theory]
	[InlineData("ssh")]
	[InlineData("telnet")]
	[InlineData("other")]
	[InlineData("acme-link")]
	public async Task SendCommandAsync_TagsTheProtocolWithTheTelemetryNameOfTheDescriptor(string telemetryName)
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		using ClientRig rig = new(transport: TransportDescriptor.ForSshLike() with { TelemetryName = telemetryName });

		// Act
		_ = await rig.Client.SendCommandAsync(new DeviceTarget(host, Port: 2200), "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(2, spans.Spans.Count);
		Assert.All(spans.Spans, span => Assert.Equal(telemetryName, Tag(span, NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME)));
	}

	/// <summary>
	/// Verifies that the count of open sessions goes up when the session is open and back to zero when it is closed, on success and on a failed operation.
	/// </summary>
	/// <param name="fail">Whether the operation fails.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ExecuteAsync_CountsTheOpenSession_AndBringsItBackToZero(bool fail)
	{
		// Arrange
		using ClientRig rig = new();

		// Act
		Task<int> call = rig.Client.ExecuteAsync(ClientRig.Target, (_, _) => fail ? throw new InvalidOperationException("failed") : Task.FromResult(1), Ct);
		if (fail)
		{
			_ = await Assert.ThrowsAsync<InvalidOperationException>(() => call);
		}
		else
		{
			_ = await call;
		}

		// Assert
		IReadOnlyList<ObservedMeasurement> active = rig.Observation.Of(NetTillerTelemetryNames.METRIC_SESSION_ACTIVE);
		Assert.Equal([1d, -1d], [.. active.Select(static measurement => measurement.Value)]);
		Assert.All(active, static measurement => Assert.Equal("linux", measurement.Tags[NetTillerTelemetryNames.TAG_DEVICE_TYPE]));
	}

	/// <summary>
	/// Verifies that a connection that fails is a failed connect span and a failed command span, counted once each with the outcome of the failure, and that no session is counted as open.
	/// </summary>
	/// <param name="scenario">The failure.</param>
	/// <param name="expectedOutcome">The outcome the telemetry reports.</param>
	[Theory]
	[InlineData("authentication", NetTillerTelemetryNames.OUTCOME_AUTH)]
	[InlineData("connection", NetTillerTelemetryNames.OUTCOME_CONNECT)]
	[InlineData("busy", NetTillerTelemetryNames.OUTCOME_BUSY)]
	public async Task SendCommandAsync_WhenConnectingFails_RecordsFailedSpansAndMetrics(string scenario, string expectedOutcome)
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		using ClientRig rig = new(leases: scenario == "busy" ? new BusyCoordinator() : null);
		if (scenario == "authentication")
		{
			rig.Transports.FailNext(new DeviceAuthenticationException("Authentication failed."));
		}
		else if (scenario == "connection")
		{
			rig.Transports.FailNext(new DeviceConnectionException("The device refused the connection."));
		}

		// Act
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => rig.Client.SendCommandAsync(new DeviceTarget(host), "uname -r", cancellationToken: Ct));

		// Assert
		foreach (string name in (string[])[NetTillerTelemetryNames.SPAN_CONNECT, NetTillerTelemetryNames.SPAN_COMMAND])
		{
			Activity span = SpanNamed(spans, name);
			Assert.Equal(expectedOutcome, Tag(span, NetTillerTelemetryNames.ATTRIBUTE_OUTCOME));
			Assert.NotNull(Tag(span, NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE));
		}

		ObservedMeasurement connectFailure = Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_FAILURES));
		Assert.Equal(expectedOutcome, connectFailure.Tags[NetTillerTelemetryNames.TAG_OUTCOME]);
		ObservedMeasurement commandFailure = Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_COMMAND_FAILURES));
		Assert.Equal(expectedOutcome, commandFailure.Tags[NetTillerTelemetryNames.TAG_OUTCOME]);
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_SESSION_ACTIVE));
	}

	/// <summary>
	/// Verifies that an operation that fails after the connection succeeded is a successful connect span inside a failed command span.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WhenTheOperationFails_TheConnectSucceededAndTheCommandFailed()
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		using ClientRig rig = new();

		// Act
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.ExecuteAsync<int>(new DeviceTarget(host), static (_, _) => throw new InvalidOperationException("failed"), Ct));

		// Assert
		Assert.Equal(NetTillerTelemetryNames.OUTCOME_SUCCESS, Tag(SpanNamed(spans, NetTillerTelemetryNames.SPAN_CONNECT), NetTillerTelemetryNames.ATTRIBUTE_OUTCOME));
		Assert.Equal(NetTillerTelemetryNames.OUTCOME_ERROR, Tag(SpanNamed(spans, NetTillerTelemetryNames.SPAN_COMMAND), NetTillerTelemetryNames.ATTRIBUTE_OUTCOME));
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_FAILURES));
		Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_COMMAND_FAILURES));
	}

	/// <summary>
	/// Verifies that a cancelled operation is reported with the canceled outcome and not as a failure of the device.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WhenCancelled_ReportsTheCanceledOutcome()
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		using ClientRig rig = new();
		using CancellationTokenSource cancel = new();

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Client.ExecuteAsync<int>(new DeviceTarget(host), async (_, token) =>
		{
			await cancel.CancelAsync();
			token.ThrowIfCancellationRequested();
			return 1;
		}, cancel.Token));

		// Assert
		Assert.Equal(NetTillerTelemetryNames.OUTCOME_CANCELED, Tag(SpanNamed(spans, NetTillerTelemetryNames.SPAN_COMMAND), NetTillerTelemetryNames.ATTRIBUTE_OUTCOME));
	}

	/// <summary>
	/// Verifies that a probe is a single connect span with the connection metrics and no command metrics, whether it succeeds or the device fails it.
	/// </summary>
	/// <param name="fail">Whether the connection fails.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TestConnectionAsync_IsOneConnectOperation(bool fail)
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		using ClientRig rig = new();
		if (fail)
		{
			rig.Transports.FailNext(new DeviceConnectionException("The device refused the connection."));
		}

		// Act
		DeviceProbeResult result = await rig.Client.TestConnectionAsync(new DeviceTarget(host), Ct);

		// Assert
		Assert.Equal(!fail, result.Connected);
		Activity span = Assert.Single(spans.Spans);
		Assert.Equal(NetTillerTelemetryNames.SPAN_CONNECT, span.OperationName);
		Assert.Equal(fail ? NetTillerTelemetryNames.OUTCOME_CONNECT : NetTillerTelemetryNames.OUTCOME_SUCCESS, Tag(span, NetTillerTelemetryNames.ATTRIBUTE_OUTCOME));
		Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_ATTEMPTS));
		Assert.Equal(fail ? 1 : 0, rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_FAILURES).Count);
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_COMMAND_RUNS));
	}

	/// <summary>
	/// Verifies that a request that is refused before anything is sent leaves no span and no metric: it never reached the device.
	/// </summary>
	[Fact]
	public async Task ARefusedRequest_LeavesNoTelemetry()
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		using ClientRig rig = new();

		// Act
		_ = await Assert.ThrowsAsync<ArgumentException>(() => rig.Client.SendCommandAsync(new DeviceTarget(host), "uname -r\nwhoami", cancellationToken: Ct));

		// Assert
		Assert.Empty(spans.Spans);
		Assert.Empty(rig.Observation.Measurements);
	}

	/// <summary>
	/// Verifies that the telemetry filter is outermost: a refusal by a filter of the host is a failed command span, and no connect span exists because nothing was connected.
	/// </summary>
	[Fact]
	public async Task WhenAFilterRefuses_TheCommandSpanFailsAndThereIsNoConnectSpan()
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		EventLog events = new();
		RecordingOperationFilter refusing = new("gov", events) { Refuse = new InvalidOperationException("refused by policy") };
		using ClientRig rig = new(filters: [refusing], eventLog: events);

		// Act
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.SendCommandAsync(new DeviceTarget(host), "uname -r", cancellationToken: Ct));

		// Assert
		Activity span = Assert.Single(spans.Spans);
		Assert.Equal(NetTillerTelemetryNames.SPAN_COMMAND, span.OperationName);
		Assert.Equal(NetTillerTelemetryNames.OUTCOME_ERROR, Tag(span, NetTillerTelemetryNames.ATTRIBUTE_OUTCOME));
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_ATTEMPTS));
	}

	/// <summary>
	/// Verifies that the text of a failure that came from the device reaches neither a span nor a metric nor a log.
	/// </summary>
	[Fact]
	public async Task AFailureThatCarriesDeviceText_ReachesNoSpanNoMetricAndNoLog()
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		EventLogger logger = new();
		using ClientRig rig = new(logger: logger);

		// Act
		_ = await Assert.ThrowsAsync<IOException>(() => rig.Client.ExecuteAsync<int>(new DeviceTarget(host), static (_, _) => throw new IOException(HOSTILE), Ct));

		// Assert
		foreach (Activity span in spans.Spans)
		{
			string everything = string.Join(';', span.TagObjects.Select(static tag => tag.Key + "=" + tag.Value)) + string.Join(';', span.Events.SelectMany(static e => e.Tags.Select(static tag => tag.Key + "=" + tag.Value))) + span.StatusDescription;
			Assert.DoesNotContain(HOSTILE, everything, StringComparison.Ordinal);
		}

		Assert.DoesNotContain(HOSTILE, string.Join(';', rig.Observation.Measurements.SelectMany(static m => m.Tags.Values).Select(static value => value?.ToString())), StringComparison.Ordinal);
		Assert.DoesNotContain(HOSTILE, logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the health of the client counts a command that ran and one that failed.
	/// </summary>
	[Fact]
	public async Task TheHealthSnapshot_CountsRunsAndFailures()
	{
		// Arrange
		using ClientRig rig = new();

		// Act
		_ = await rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct);
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.ExecuteAsync<int>(ClientRig.Target, static (_, _) => throw new InvalidOperationException("failed"), Ct));

		// Assert
		NetTillerHealthSnapshot health = rig.Telemetry.Health.GetSnapshot();
		Assert.Equal(2, health.CommandRuns);
		Assert.Equal(1, health.CommandFailures);
	}

	private sealed class BusyCoordinator : IDeviceLeaseCoordinator
	{
		public ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default) =>
			throw new DeviceBusyException("The device is busy.");
	}
}
