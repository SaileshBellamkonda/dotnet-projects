// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves <see cref="StoreMetrics"/>'s instruments actually fire against a real PostgreSQL container, mirroring
/// <c>CleanupWorkflowV2Tests</c>'s own <c>MeasurementRecorder</c> pattern for <see cref="WorkflowInfrastructureMeter"/>
/// instead of <c>WorkflowEngineMeter</c>.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class StoreMetricsTests(PostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	private PostgreSqlWorkflowStore _store = null!;

	private IWorkflowStore Store => _store;

	private IWorkflowStateStore States => _store;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		PostgreSqlWorkflowStoreOptions options = new()
		{
			HubName = $"store-metrics-{Guid.NewGuid():N}",
			EnableListenNotify = false,
		};

		_store = new PostgreSqlWorkflowStore(fixture.DataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await _store.CreateIfNotExistsAsync().ConfigureAwait(false);
		await _store.StartAsync().ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _store.StopAsync(isForced: true).ConfigureAwait(false);
		await _store.DeleteAsync().ConfigureAwait(false);
		await _store.DisposeAsync().ConfigureAwait(false);
		GC.SuppressFinalize(this);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflowAsync_RecordsACommandDurationMeasurement_TaggedCreateWorkflow()
	{
		using MeasurementRecorder recorder = new();
		CancellationToken ct = TestContext.Current.CancellationToken;

		await Store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = $"metrics-{Guid.NewGuid():N}",
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "StoreMetricsTestWorkflow",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			DedupeStatuses = [],
		}, ct).ConfigureAwait(true);

		IReadOnlyList<double> durations = recorder.Durations(StoreMetrics.OPERATION_CREATE_WORKFLOW);
		Assert.Single(durations);
		Assert.True(durations[0] >= 0, $"Expected a non-negative duration, got {durations[0]}.");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryAsync_RecordsACommandDurationMeasurement_TaggedQuery()
	{
		using MeasurementRecorder recorder = new();
		CancellationToken ct = TestContext.Current.CancellationToken;

		await States.QueryAsync(new WorkflowQuery(), ct).ConfigureAwait(true);

		IReadOnlyList<double> durations = recorder.Durations(StoreMetrics.OPERATION_QUERY);
		Assert.Single(durations);
	}

	/// <summary>Records every measurement <see cref="WorkflowInfrastructureMeter.Instance"/> publishes while active, grouped by the operation tag on read.</summary>
	private sealed class MeasurementRecorder : IDisposable
	{
		private readonly MeterListener _listener;
		private readonly List<(string Operation, double Value)> _measurements = [];
		private readonly Lock _gate = new();
		private bool _disposed;

		public MeasurementRecorder()
		{
			_listener = new MeterListener
			{
				InstrumentPublished = (instrument, publishingListener) =>
				{
					if (ReferenceEquals(instrument.Meter, WorkflowInfrastructureMeter.Instance)
						&& string.Equals(instrument.Name, "workflow.store.postgresql.command.duration", StringComparison.Ordinal))
					{
						publishingListener.EnableMeasurementEvents(instrument);
					}
				},
			};

			_listener.SetMeasurementEventCallback<double>(Record);
			_listener.Start();
		}

		public IReadOnlyList<double> Durations(string operation)
		{
			lock (_gate)
			{
				return [.. _measurements.Where(m => string.Equals(m.Operation, operation, StringComparison.Ordinal)).Select(m => m.Value)];
			}
		}

		private void Record(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state)
		{
			string operation = "";
			foreach (KeyValuePair<string, object?> tag in tags)
			{
				if (string.Equals(tag.Key, StoreMetrics.OPERATION_TAG, StringComparison.Ordinal))
				{
					operation = tag.Value as string ?? "";
				}
			}

			lock (_gate)
			{
				_measurements.Add((operation, value));
			}
		}

		public void Dispose()
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			_listener.Dispose();
		}
	}
}
