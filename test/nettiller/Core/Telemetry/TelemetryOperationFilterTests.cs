// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of <see cref="TelemetryOperationFilter"/>: the span, the metrics and the health that every operation of the client leaves, the mapping of the operation kinds, and that nothing of the device but
/// its endpoint, type and transport reaches them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TelemetryOperationFilterTests : IDisposable
{
	private const string HOSTILE = "HOSTILE-DEVICE-TEXT-91c4";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private readonly TelemetryMeterFactory _factory = new();

	private readonly ManualTimeProvider _time = new();

	private readonly NetTillerTelemetry _telemetry;

	private readonly MeterObservation _observation;

	private readonly string _host = $"filter-{Guid.NewGuid():N}.example.test";

	public TelemetryOperationFilterTests()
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

	private DeviceOperationContext Context(DeviceOperationKind kind) =>
		new(kind, _host, 22, "linux", $"{_host}:22", credentialDomain: "lab", transportName: "ssh", commandCount: 2);

	/// <summary>
	/// Verifies the mapping of every kind of operation to the operation of the telemetry, and that a probe and an open are the only connects.
	/// </summary>
	/// <param name="kind">The kind.</param>
	/// <param name="expected">The telemetry operation.</param>
	[Theory]
	[InlineData(DeviceOperationKind.SendCommand, (int)NetTillerOperation.Command)]
	[InlineData(DeviceOperationKind.SendCommands, (int)NetTillerOperation.Command)]
	[InlineData(DeviceOperationKind.Execute, (int)NetTillerOperation.Command)]
	[InlineData(DeviceOperationKind.SendConfig, (int)NetTillerOperation.ConfigSend)]
	[InlineData(DeviceOperationKind.GetConfig, (int)NetTillerOperation.ConfigGet)]
	[InlineData(DeviceOperationKind.TransferFile, (int)NetTillerOperation.FileTransfer)]
	[InlineData(DeviceOperationKind.DetectDeviceType, (int)NetTillerOperation.Detect)]
	[InlineData(DeviceOperationKind.TestConnection, (int)NetTillerOperation.Connect)]
	[InlineData(DeviceOperationKind.Management, (int)NetTillerOperation.Management)]
	[InlineData(DeviceOperationKind.Open, (int)NetTillerOperation.Connect)]
	public void OperationFor_MapsEveryKind(DeviceOperationKind kind, int expected)
	{
		// Act and Assert
		Assert.Equal((NetTillerOperation)expected, TelemetryOperationFilter.OperationFor(kind));
	}

	/// <summary>
	/// Verifies that every defined kind has a mapping, so a kind added later cannot reach the telemetry unmapped.
	/// </summary>
	[Fact]
	public void OperationFor_KnowsEveryDefinedKind()
	{
		// Act and Assert
		foreach (DeviceOperationKind kind in Enum.GetValues<DeviceOperationKind>())
		{
			Assert.True(Enum.IsDefined(TelemetryOperationFilter.OperationFor(kind)));
		}

		_ = Assert.Throws<ArgumentOutOfRangeException>(static () => TelemetryOperationFilter.OperationFor((DeviceOperationKind)99));
	}

	/// <summary>
	/// Verifies the span, the operation metrics and the health of a command that succeeds, and that the result passes through.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_WhenTheOperationSucceeds_RecordsASpanTheCommandMetricsAndTheHealth()
	{
		// Arrange
		using SpanCapture spans = SpanCapture.ForHost(_host);
		TelemetryOperationFilter filter = new(_telemetry);

		// Act
		string result = await filter.InvokeAsync(Context(DeviceOperationKind.SendCommand), _ =>
		{
			_time.Advance(TimeSpan.FromMilliseconds(120));
			return ValueTask.FromResult("output");
		}, Ct);

		// Assert
		Assert.Equal("output", result);
		Activity span = Assert.Single(spans.Spans);
		Assert.Equal("nettiller.command", span.OperationName);
		Assert.Equal(ActivityKind.Client, span.Kind);
		Assert.Equal(_host, span.GetTagItem("server.address"));
		Assert.Equal("linux", span.GetTagItem("goldbull.nettiller.device_type"));
		Assert.Equal("ssh", span.GetTagItem("network.protocol.name"));
		Assert.Equal("success", span.GetTagItem("goldbull.nettiller.outcome"));
		Assert.Single(_observation.Of("nettiller.command.runs"));
		Assert.Equal(120, Assert.Single(_observation.Of("nettiller.command.duration")).Value);
		Assert.Empty(_observation.Of("nettiller.command.failures"));
		Assert.Empty(_observation.Of("nettiller.session.connect.attempts"));
		NetTillerHealthSnapshot health = _telemetry.Health.GetSnapshot();
		Assert.Equal(1, health.CommandRuns);
		Assert.Equal(0, health.CommandFailures);
		Assert.Contains("lab", health.LastSuccessByDomain.Keys);
	}

	/// <summary>
	/// Verifies that a probe is recorded as a connect: the connection instruments only.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_ForAProbe_RecordsTheConnectionInstrumentsOnly()
	{
		// Arrange
		using SpanCapture spans = SpanCapture.ForHost(_host);
		TelemetryOperationFilter filter = new(_telemetry);

		// Act
		_ = await filter.InvokeAsync(Context(DeviceOperationKind.TestConnection), _ => ValueTask.FromResult(true), Ct);

		// Assert
		Assert.Equal("nettiller.connect", Assert.Single(spans.Spans).OperationName);
		Assert.Single(_observation.Of("nettiller.session.connect.attempts"));
		Assert.Empty(_observation.Of("nettiller.command.runs"));
	}

	/// <summary>
	/// Verifies each operation kind gets the span of its operation.
	/// </summary>
	/// <param name="kind">The kind.</param>
	/// <param name="span">The expected span name.</param>
	[Theory]
	[InlineData(DeviceOperationKind.SendCommands, "nettiller.command")]
	[InlineData(DeviceOperationKind.Execute, "nettiller.command")]
	[InlineData(DeviceOperationKind.SendConfig, "nettiller.config.send")]
	[InlineData(DeviceOperationKind.GetConfig, "nettiller.config.get")]
	[InlineData(DeviceOperationKind.TransferFile, "nettiller.file.transfer")]
	[InlineData(DeviceOperationKind.DetectDeviceType, "nettiller.detect")]
	[InlineData(DeviceOperationKind.Management, "nettiller.operation")]
	public async Task InvokeAsync_NamesTheSpanAfterTheOperation(DeviceOperationKind kind, string span)
	{
		// Arrange
		using SpanCapture spans = SpanCapture.ForHost(_host);
		TelemetryOperationFilter filter = new(_telemetry);

		// Act
		_ = await filter.InvokeAsync(Context(kind), _ => ValueTask.FromResult(1), Ct);

		// Assert
		Assert.Equal(span, Assert.Single(spans.Spans).OperationName);
	}

	/// <summary>
	/// Verifies that a failure of a type this library does not control is recorded with the bounded type and the outcome, rethrown unchanged, and that its message (which can hold device text) reaches no span, metric
	/// tag or log line.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_WhenTheOperationFailsWithAForeignException_RecordsTheFailureWithoutTheMessageAndRethrowsTheSameException()
	{
		// Arrange
		using SpanCapture spans = SpanCapture.ForHost(_host);
		EventLogger logger = new();
		TelemetryOperationFilter filter = new(_telemetry, logger);
		IOException expected = new(HOSTILE);

		// Act
		IOException actual = await Assert.ThrowsAsync<IOException>(async () =>
			await filter.InvokeAsync<int>(Context(DeviceOperationKind.SendCommand), _ => throw expected, Ct));

		// Assert
		Assert.Same(expected, actual);
		Activity span = Assert.Single(spans.Spans);
		Assert.Equal(ActivityStatusCode.Error, span.Status);
		Assert.Equal(NetTillerTagValues.OutcomeOf(expected), span.GetTagItem("goldbull.nettiller.outcome"));
		Assert.Equal(NetTillerTelemetryNames.ERROR_TYPE_OTHER, span.GetTagItem("error.type"));
		Assert.DoesNotContain(HOSTILE, string.Join('|', span.TagObjects.Select(static tag => $"{tag.Key}={tag.Value}")), StringComparison.Ordinal);
		Assert.DoesNotContain(HOSTILE, string.Join('|', span.Events.Select(static e => e.Name + string.Join(',', e.Tags.Select(static t => $"{t.Key}={t.Value}")))), StringComparison.Ordinal);
		Assert.DoesNotContain(HOSTILE, logger.AllText, StringComparison.Ordinal);
		Assert.Single(_observation.Of("nettiller.command.failures"));
		Assert.DoesNotContain(_observation.Measurements, measurement => measurement.Tags.Values.Any(value => value?.ToString()?.Contains(HOSTILE, StringComparison.Ordinal) == true));
		Assert.DoesNotContain(_observation.Measurements, measurement => measurement.Tags.Values.Any(value => value?.ToString()?.Contains(_host, StringComparison.Ordinal) == true));
		Assert.Equal(1, _telemetry.Health.GetSnapshot().CommandFailures);
	}

	/// <summary>
	/// Verifies that a failure of this library is classified: the span carries the bounded failure kind and the fixed message of the exception may be logged, while the outcome tag stays one of the fixed values.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_WhenTheOperationFailsWithAClassifiedFailure_RecordsTheFailureKind()
	{
		// Arrange
		using SpanCapture spans = SpanCapture.ForHost(_host);
		TelemetryOperationFilter filter = new(_telemetry);

		// Act
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(async () =>
			await filter.InvokeAsync<int>(Context(DeviceOperationKind.SendCommand), _ => throw new DeviceAuthenticationException("The credentials were refused."), Ct));

		// Assert
		Activity span = Assert.Single(spans.Spans);
		Assert.Equal("auth", span.GetTagItem("goldbull.nettiller.outcome"));
		Assert.Equal("authentication_failed", span.GetTagItem("error.type"));
	}

	/// <summary>
	/// Verifies that a cancelled operation is recorded as cancelled and that the cancellation is not turned into another exception.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_WhenTheOperationIsCancelled_RecordsCanceledAndRethrows()
	{
		// Arrange
		using SpanCapture spans = SpanCapture.ForHost(_host);
		TelemetryOperationFilter filter = new(_telemetry);

		// Act
		_ = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
			await filter.InvokeAsync<int>(Context(DeviceOperationKind.SendCommand), token => throw new OperationCanceledException(token), Ct));

		// Assert
		Assert.Equal("canceled", Assert.Single(spans.Spans).GetTagItem("goldbull.nettiller.outcome"));
	}

	/// <summary>
	/// Verifies that the cancellation token of the call reaches the continuation.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_PassesTheTokenOn()
	{
		// Arrange
		TelemetryOperationFilter filter = new(_telemetry);
		using CancellationTokenSource source = new();
		CancellationToken seen = default;

		// Act
		_ = await filter.InvokeAsync(Context(DeviceOperationKind.SendCommand), token =>
		{
			seen = token;
			return ValueTask.FromResult(1);
		}, source.Token);

		// Assert
		Assert.Equal(source.Token, seen);
	}

	/// <summary>
	/// Verifies that a logger that throws, and a listener that throws, never fail the operation.
	/// </summary>
	[Fact]
	public async Task InvokeAsync_WithABrokenLogger_StillReturnsTheResult()
	{
		// Arrange
		TelemetryOperationFilter filter = new(_telemetry, new ThrowingLogger());

		// Act
		int result = await filter.InvokeAsync(Context(DeviceOperationKind.SendCommand), _ => ValueTask.FromResult(7), Ct);

		// Assert
		Assert.Equal(7, result);
	}

	/// <summary>
	/// Verifies the argument checks.
	/// </summary>
	[Fact]
	public async Task Constructor_AndInvokeAsync_RefuseNulls()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => new TelemetryOperationFilter(null!));
		TelemetryOperationFilter filter = new(_telemetry);
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await filter.InvokeAsync<int>(null!, static _ => ValueTask.FromResult(1), Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await filter.InvokeAsync<int>(Context(DeviceOperationKind.SendCommand), null!, Ct));
	}
}
