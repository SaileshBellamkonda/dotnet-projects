// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Telemetry;

public sealed partial class NetTillerOperationScopeTests
{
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
	[InlineData(nameof(NetTillerOperation.Management), "nettiller.operation", false)]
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
}
