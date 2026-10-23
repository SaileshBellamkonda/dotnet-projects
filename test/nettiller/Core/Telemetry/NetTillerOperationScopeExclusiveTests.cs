// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// The collection of the tests that depend on which listeners exist in the process. An activity listener is process-wide and the sampling result of a span is the highest that any listener asks for, so these tests run alone,
/// after the parallel ones.
/// </summary>
[CollectionDefinition(NAME, DisableParallelization = true)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit finds a collection definition by reflection over public types.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "The name says what it is: the definition of an xunit collection.")]
public sealed class NetTillerSpanExclusiveCollection
{
	/// <summary>The name of the collection.</summary>
	public const string NAME = "NetTiller spans (exclusive)";
}

/// <summary>
/// Tests of <see cref="NetTillerOperationScope"/> whose result depends on the set of listeners of the activity source, so they run exclusively: no span at all without a listener, and no attributes for a listener that asks
/// for propagation only.
/// </summary>
[Collection(NetTillerSpanExclusiveCollection.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerOperationScopeExclusiveTests : IDisposable
{
	private readonly TelemetryMeterFactory _factory = new();

	private readonly ManualTimeProvider _time = new();

	private readonly NetTillerTelemetry _telemetry;

	private readonly MeterObservation _observation;

	public NetTillerOperationScopeExclusiveTests()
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

	/// <summary>
	/// Verifies that without a listener no span is created (the operation pays for nothing) while the metrics and the health are recorded all the same.
	/// </summary>
	[Fact]
	public void Operation_WithoutAListener_CreatesNoSpan_ButRecordsMetricsAndHealth()
	{
		// Arrange and Act
		using (NetTillerOperationScope scope = _telemetry.StartOperation(NetTillerOperation.Command, new NetTillerOperationContext("device.example.test", 22, "linux", "ssh")))
		{
			Assert.Null(scope.Activity);
			_time.Advance(TimeSpan.FromMilliseconds(7));
			scope.Succeeded();
		}

		// Assert
		Assert.Single(_observation.Of("nettiller.command.runs"));
		Assert.Equal(7, Assert.Single(_observation.Of("nettiller.command.duration")).Value);
		Assert.Equal(1, _telemetry.Health.GetSnapshot().CommandRuns);
		Assert.NotNull(_telemetry.Health.GetSnapshot().LastSuccessAt);
	}

	/// <summary>
	/// Verifies that the attributes are set only when a listener asked for data: a listener that wants propagation only gets a span without tags, events or a status description, and the metrics are recorded all the same.
	/// </summary>
	[Fact]
	public void Span_WhenTheListenerAsksForPropagationOnly_CarriesNoAttributes()
	{
		// Arrange
		List<Activity> stopped = [];
		using SpanCapture capture = new(
			static _ => false,
			ActivitySamplingResult.PropagationData,
			onStopped: activity =>
			{
				lock (stopped)
				{
					stopped.Add(activity);
				}
			});

		// Act
		using (NetTillerOperationScope scope = _telemetry.StartOperation(NetTillerOperation.Command, new NetTillerOperationContext("device.example.test", 22, "linux", "ssh")))
		{
			Assert.NotNull(scope.Activity);
			Assert.False(scope.Activity.IsAllDataRequested);
			scope.Failed(new DeviceBusyException("busy"));
		}

		// Assert
		Activity span = Assert.Single(stopped);
		Assert.Empty(span.TagObjects);
		Assert.Empty(span.Events);
		Assert.Null(span.StatusDescription);
		Assert.Single(_observation.Of("nettiller.command.failures"));
	}
}
