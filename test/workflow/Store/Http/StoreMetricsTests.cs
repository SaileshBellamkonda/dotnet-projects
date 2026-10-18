// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves <see cref="StoreMetrics"/>'s instrument fires, against the hand-written fake <see cref="IWorkflowStoreApiClient"/>
/// rather than a live server — mirrors <see cref="HttpWorkflowStoreExceptionTranslationTests"/>'s own precedent that
/// the translation/instrumentation logic never touches the network, so no live server is needed to prove it.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
	Justification = "Ownership of the HttpClient/HttpResponseMessage transfers into HttpWorkflowStore/ApiResponse<T> respectively - see HttpWorkflowStoreExceptionTranslationTests' identical justification.")]
public sealed class StoreMetricsTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonWorkflowAsync_ASuccessfulTransportCall_RecordsARequestDurationMeasurement()
	{
		using MeasurementRecorder recorder = new();
		FakeWorkflowStoreApiClient client = new()
		{
			StringResponse = new ApiResponse<string>(new HttpResponseMessage(HttpStatusCode.NoContent) { RequestMessage = new HttpRequestMessage() }, null!, new RefitSettings()),
		};
		using HttpWorkflowStore store = new(client, new HttpClient(), "default", TimeSpan.FromMinutes(5));

		await store.AbandonWorkflowAsync("instance-1", "token-1", TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Filtered rather than Assert.Single: WorkflowInfrastructureMeter.Instance is a process-wide singleton, and
		// xUnit runs other test classes concurrently in the same process - including the conformance kit, which
		// also exercises AbandonWorkflowAsync. This proves the instrument fired for this call, without assuming
		// nothing else fired for the same operation during the same window.
		IReadOnlyList<(string Operation, string Outcome, double Value)> matching = [.. recorder.Measurements
			.Where(m => string.Equals(m.Operation, StoreMetrics.OPERATION_ABANDON_WORKFLOW, StringComparison.Ordinal)
				&& string.Equals(m.Outcome, StoreMetrics.OUTCOME_SUCCESS, StringComparison.Ordinal))];
		Assert.NotEmpty(matching);
		Assert.All(matching, m => Assert.True(m.Value >= 0, $"Expected a non-negative duration, got {m.Value}."));
	}

	/// <summary>Records every measurement <see cref="WorkflowInfrastructureMeter.Instance"/> publishes while active, keeping the operation and outcome tags on read.</summary>
	private sealed class MeasurementRecorder : IDisposable
	{
		private readonly MeterListener _listener;
		private readonly List<(string Operation, string Outcome, double Value)> _measurements = [];
		private readonly Lock _gate = new();
		private bool _disposed;

		public MeasurementRecorder()
		{
			_listener = new MeterListener
			{
				InstrumentPublished = (instrument, publishingListener) =>
				{
					if (ReferenceEquals(instrument.Meter, WorkflowInfrastructureMeter.Instance)
						&& string.Equals(instrument.Name, "workflow.store.http.request.duration", StringComparison.Ordinal))
					{
						publishingListener.EnableMeasurementEvents(instrument);
					}
				},
			};

			_listener.SetMeasurementEventCallback<double>(Record);
			_listener.Start();
		}

		public IReadOnlyList<(string Operation, string Outcome, double Value)> Measurements
		{
			get
			{
				lock (_gate)
				{
					return [.. _measurements];
				}
			}
		}

		private void Record(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state)
		{
			string operation = "";
			string outcome = "";
			foreach (KeyValuePair<string, object?> tag in tags)
			{
				if (string.Equals(tag.Key, StoreMetrics.OPERATION_TAG, StringComparison.Ordinal))
				{
					operation = tag.Value as string ?? "";
				}
				else if (string.Equals(tag.Key, StoreMetrics.OUTCOME_TAG, StringComparison.Ordinal))
				{
					outcome = tag.Value as string ?? "";
				}
			}

			lock (_gate)
			{
				_measurements.Add((operation, outcome, value));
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
