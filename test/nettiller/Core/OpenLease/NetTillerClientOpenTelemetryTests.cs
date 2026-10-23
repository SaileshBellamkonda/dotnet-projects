// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what <see cref="INetTillerDeviceClient.OpenAsync"/> leaves in the telemetry: one connect, no command, the count of open sessions held until the lease ends, and nothing of a device in the tags.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The leases are disposed by the tests; the rig disposes the client.")]
public sealed class NetTillerClientOpenTelemetryTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static string NewHost() => $"open-{Guid.NewGuid():N}.example.test";

	private static string? Tag(Activity span, string name) => span.GetTagItem(name) as string;

	/// <summary>
	/// Verifies that an open is one connect span and one connect in the metrics, with the endpoint and the device type on the span, and that it records no command, even when the caller runs commands on the session.
	/// </summary>
	[Fact]
	public async Task OpenAsync_RecordsOneConnect_AndNoCommand()
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		using ClientRig rig = new();

		// Act
		await using DeviceSessionLease lease = await rig.Client.OpenAsync(new DeviceTarget(host, Port: 2200), cancellationToken: Ct);
		_ = await lease.Session.SendCommandAsync("uname -r", cancellationToken: Ct);

		// Assert
		Activity connect = Assert.Single(spans.Spans);
		Assert.Equal(NetTillerTelemetryNames.SPAN_CONNECT, connect.OperationName);
		Assert.Equal(host, Tag(connect, NetTillerTelemetryNames.ATTRIBUTE_SERVER_ADDRESS));
		Assert.Equal(2200, connect.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_SERVER_PORT));
		Assert.Equal("linux", Tag(connect, NetTillerTelemetryNames.ATTRIBUTE_DEVICE_TYPE));
		Assert.Equal(NetTillerTelemetryNames.OUTCOME_SUCCESS, Tag(connect, NetTillerTelemetryNames.ATTRIBUTE_OUTCOME));
		_ = Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_ATTEMPTS));
		_ = Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_DURATION));
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_FAILURES));
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_COMMAND_RUNS));
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_COMMAND_DURATION));
	}

	/// <summary>
	/// Verifies that the open session counts as active from the open until the lease ends, not until the call returns.
	/// </summary>
	[Fact]
	public async Task OpenAsync_CountsTheSessionAsActive_UntilTheLeaseEnds()
	{
		// Arrange
		using ClientRig rig = new();

		// Act
		DeviceSessionLease lease = await rig.Client.OpenAsync(ClientRig.Target, cancellationToken: Ct);
		double[] whileOpen = [.. rig.Observation.Of(NetTillerTelemetryNames.METRIC_SESSION_ACTIVE).Select(static measurement => measurement.Value)];
		await lease.DisposeAsync();
		IReadOnlyList<ObservedMeasurement> active = rig.Observation.Of(NetTillerTelemetryNames.METRIC_SESSION_ACTIVE);

		// Assert
		Assert.Equal([1d], whileOpen);
		Assert.Equal([1d, -1d], [.. active.Select(static measurement => measurement.Value)]);
		Assert.All(active, static measurement => Assert.Equal("linux", measurement.Tags[NetTillerTelemetryNames.TAG_DEVICE_TYPE]));
	}

	/// <summary>
	/// Verifies that a second disposal does not count the session as closed twice.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_Twice_CountsTheSessionAsClosedOnce()
	{
		// Arrange
		using ClientRig rig = new();
		DeviceSessionLease lease = await rig.Client.OpenAsync(ClientRig.Target, cancellationToken: Ct);

		// Act
		await lease.DisposeAsync();
		await lease.DisposeAsync();

		// Assert
		Assert.Equal([1d, -1d], [.. rig.Observation.Of(NetTillerTelemetryNames.METRIC_SESSION_ACTIVE).Select(static measurement => measurement.Value)]);
	}

	/// <summary>
	/// Verifies that a connection that fails is one failed connect, with the outcome of the failure, and that no session is counted as active.
	/// </summary>
	/// <param name="scenario">The failure.</param>
	/// <param name="expectedOutcome">The outcome the telemetry reports.</param>
	[Theory]
	[InlineData("authentication", NetTillerTelemetryNames.OUTCOME_AUTH)]
	[InlineData("connection", NetTillerTelemetryNames.OUTCOME_CONNECT)]
	public async Task OpenAsync_WhenConnectingFails_RecordsOneFailedConnect(string scenario, string expectedOutcome)
	{
		// Arrange
		string host = NewHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		using ClientRig rig = new();
		rig.Transports.FailNext(scenario == "authentication"
			? new DeviceAuthenticationException("Authentication failed.")
			: new DeviceConnectionException("The device refused the connection."));

		// Act
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => rig.Client.OpenAsync(new DeviceTarget(host), cancellationToken: Ct));

		// Assert
		Activity connect = Assert.Single(spans.Spans);
		Assert.Equal(NetTillerTelemetryNames.SPAN_CONNECT, connect.OperationName);
		Assert.Equal(expectedOutcome, Tag(connect, NetTillerTelemetryNames.ATTRIBUTE_OUTCOME));
		ObservedMeasurement failure = Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_FAILURES));
		Assert.Equal(expectedOutcome, failure.Tags[NetTillerTelemetryNames.TAG_OUTCOME]);
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_SESSION_ACTIVE));
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_COMMAND_FAILURES));
	}

	/// <summary>
	/// Verifies that nothing of a device reaches a tag of a metric: the tags of an open are the device type and the outcome, whatever the device key and the host.
	/// </summary>
	[Fact]
	public async Task OpenAsync_PutsNoDeviceInTheTagsOfAnyMetric()
	{
		// Arrange
		string host = NewHost();
		using ClientRig rig = new();

		// Act
		DeviceSessionLease lease = await rig.Client.OpenAsync(new DeviceTarget(host, DeviceKey: "rack-7-leaf-3"), cancellationToken: Ct);
		await lease.DisposeAsync();

		// Assert
		Assert.NotEmpty(rig.Observation.Measurements);
		foreach (ObservedMeasurement measurement in rig.Observation.Measurements)
		{
			Assert.All(measurement.Tags.Keys, static key => Assert.Contains(key, (string[])[NetTillerTelemetryNames.TAG_DEVICE_TYPE, NetTillerTelemetryNames.TAG_OUTCOME]));
			string tags = string.Join(';', measurement.Tags.Values.Select(static value => value?.ToString()));
			Assert.DoesNotContain(host, tags, StringComparison.Ordinal);
			Assert.DoesNotContain("rack-7-leaf-3", tags, StringComparison.Ordinal);
		}
	}
}
