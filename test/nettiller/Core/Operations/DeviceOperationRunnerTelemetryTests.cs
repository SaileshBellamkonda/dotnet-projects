// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental operation runner

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// What the runner records: the instruments of the operations and of the open endpoints beside those of the client, and the attributes of its spans.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceOperationRunnerTelemetryTests
{
	private static readonly string[] _runTags = ["goldbull.nettiller.operation.access", "network.protocol.name"];

	private static readonly string[] _resultTags = ["goldbull.nettiller.operation.access", "network.protocol.name", "outcome"];

	/// <summary>
	/// Verifies that a successful operation is one run and one duration of the operation family, with the protocol and the access as tags, and is still counted by the command family with the tags it always had.
	/// </summary>
	[Fact]
	public async Task RunAsync_RecordsTheOperationBesideTheCommandFamily()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		using MeterObservation meters = MeterObservation.Of(rig.Meters);

		// Act
		_ = await rig.Runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Read, OperationRunnerRig.ReadWork, TestContext.Current.CancellationToken);

		// Assert
		ObservedMeasurement run = Assert.Single(meters.Of("nettiller.operation.runs"));
		Assert.Equal(_runTags, run.Tags.Keys.Order(StringComparer.Ordinal));
		Assert.Equal("echo", run.Tags["network.protocol.name"]);
		Assert.Equal("read", run.Tags["goldbull.nettiller.operation.access"]);
		ObservedMeasurement duration = Assert.Single(meters.Of("nettiller.operation.duration"));
		Assert.Equal(_resultTags, duration.Tags.Keys.Order(StringComparer.Ordinal));
		Assert.Equal("success", duration.Tags["outcome"]);
		Assert.Empty(meters.Of("nettiller.operation.failures"));
		Assert.Equal(["device.type"], Assert.Single(meters.Of("nettiller.command.runs")).Tags.Keys);
		Assert.Equal(["device.type", "outcome"], Assert.Single(meters.Of("nettiller.command.duration")).Tags.Keys.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that a failed operation counts as a failure of the operation family, and that the span gives the category of the failure.
	/// </summary>
	/// <param name="denied">Whether the work fails because the device refused it, else because the device broke the protocol.</param>
	/// <param name="errorType">The expected category.</param>
	[Theory]
	[InlineData(true, "authorization_denied")]
	[InlineData(false, "protocol_error")]
	public async Task RunAsync_WhenTheWorkFails_RecordsTheFailureAndItsCategory(bool denied, string errorType)
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		using MeterObservation meters = MeterObservation.Of(rig.Meters);
		string host = $"telemetry-{Guid.NewGuid():N}";
		using SpanCapture spans = SpanCapture.ForHost(host);
		NetTillerException thrown = denied ? new DeviceAuthorizationException("refused-fake") : new DeviceProtocolException("broken-fake");

		// Act
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(async () => await rig.Runner.RunAsync<string>(rig.NewRequest(host), OperationRunnerRig.Write, (_, _) => throw thrown, TestContext.Current.CancellationToken));

		// Assert
		ObservedMeasurement failure = Assert.Single(meters.Of("nettiller.operation.failures"));
		Assert.Equal(_resultTags, failure.Tags.Keys.Order(StringComparer.Ordinal));
		Assert.Equal("write", failure.Tags["goldbull.nettiller.operation.access"]);
		Assert.Equal("nettiller", failure.Tags["outcome"]);
		Activity span = Assert.Single(spans.Spans, static activity => activity.OperationName == "nettiller.operation");
		Assert.Equal(errorType, span.GetTagItem("error.type"));
	}

	/// <summary>
	/// Verifies the attributes of the operation span on a lease: the name and access of the operation, the transport of the protocol, and one session identifier for the lease.
	/// </summary>
	[Fact]
	public async Task RunAsync_OnALease_DescribesTheOperationOnTheSpan()
	{
		// Arrange
		await using OperationRunnerRig rig = new()
		{
			Descriptor = new() { Key = "echo", DefaultPort = 7, AcceptedSecrets = TransportSecretKinds.Token, NetworkTransport = EndpointNetworkTransport.Udp, TelemetryName = "echo-wire" },
		};
		string host = $"telemetry-{Guid.NewGuid():N}";
		using SpanCapture spans = SpanCapture.ForHost(host);
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		await using (DeviceEndpointLease lease = await rig.Runner.OpenEndpointAsync(rig.NewRequest(host), testToken))
		{
			_ = await rig.Runner.RunAsync(lease, OperationRunnerRig.Read, OperationRunnerRig.ReadWork, testToken);
			_ = await rig.Runner.RunAsync(lease, OperationRunnerRig.Control, OperationRunnerRig.WriteWork, testToken);
		}

		// Assert
		Activity[] operations = [.. spans.Spans.Where(static activity => activity.OperationName == "nettiller.operation")];
		Assert.Equal(["echo.get", "echo.restart"], operations.Select(static activity => activity.GetTagItem("goldbull.nettiller.operation.name")));
		Assert.Equal(["read", "control"], operations.Select(static activity => activity.GetTagItem("goldbull.nettiller.operation.access")));
		Assert.All(operations, static activity => Assert.Equal("udp", activity.GetTagItem("network.transport")));
		Assert.All(operations, static activity => Assert.Equal("echo-wire", activity.GetTagItem("network.protocol.name")));
		Activity open = Assert.Single(spans.Spans, static activity => activity.OperationName == "nettiller.connect");
		Assert.Equal("udp", open.GetTagItem("network.transport"));
		Assert.Null(open.GetTagItem("goldbull.nettiller.operation.access"));
		string sessionId = Assert.IsType<string>(open.GetTagItem("goldbull.nettiller.session.id"));
		Assert.True(Guid.TryParseExact(sessionId, "N", out _));
		Assert.All(operations, activity => Assert.Equal(sessionId, activity.GetTagItem("goldbull.nettiller.session.id")));
	}

	/// <summary>
	/// Verifies that the one-shot operation, whose lease is opened inside its span, names the session of that lease too.
	/// </summary>
	[Fact]
	public async Task RunAsync_WithARequest_NamesTheSessionOfItsLease()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		string host = $"telemetry-{Guid.NewGuid():N}";
		using SpanCapture spans = SpanCapture.ForHost(host);

		// Act
		_ = await rig.Runner.RunAsync(rig.NewRequest(host), OperationRunnerRig.Read, OperationRunnerRig.ReadWork, TestContext.Current.CancellationToken);

		// Assert
		Activity span = Assert.Single(spans.Spans, static activity => activity.OperationName == "nettiller.operation");
		Assert.Equal("tcp", span.GetTagItem("network.transport"));
		Assert.True(Guid.TryParseExact(span.GetTagItem("goldbull.nettiller.session.id") as string, "N", out _));
	}

	/// <summary>
	/// Verifies that the open endpoints go up when a lease is lent and down when it is disposed, once, and that an open and a connection test are not operations.
	/// </summary>
	[Fact]
	public async Task OpenEndpointAsync_AndProbeAsync_CountEndpointsAndNoOperation()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		using MeterObservation meters = MeterObservation.Of(rig.Meters);
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		DeviceEndpointLease lease = await rig.Runner.OpenEndpointAsync(rig.NewRequest(), testToken);
		double[] whileOpen = [.. meters.Of("nettiller.endpoint.active").Select(static measurement => measurement.Value)];
		await lease.DisposeAsync();
		await lease.DisposeAsync();
		_ = await rig.Runner.ProbeAsync(rig.NewRequest("dev-2"), testToken);

		// Assert
		Assert.Equal([1], whileOpen);
		IReadOnlyList<ObservedMeasurement> active = meters.Of("nettiller.endpoint.active");
		Assert.Equal([1, -1, 1, -1], active.Select(static measurement => measurement.Value));
		Assert.All(active, static measurement => Assert.Equal(["network.protocol.name"], measurement.Tags.Keys));
		Assert.All(active, static measurement => Assert.Equal("echo", measurement.Tags["network.protocol.name"]));
		Assert.Empty(meters.Of("nettiller.operation.runs"));
		Assert.Empty(meters.Of("nettiller.operation.duration"));
	}
}
