// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class EngineTracingTests
{
	/// <summary>Captures every span one <see cref="ActivitySource"/> completes.</summary>
	/// <remarks>
	/// Filters on source <em>reference</em>, not name — an <see cref="ActivityListener"/> is process-global and test
	/// classes run concurrently, so a name filter would capture other classes' spans. <c>Sample</c> must return
	/// <see cref="ActivitySamplingResult.AllData"/> or <c>StartActivity</c> returns <see langword="null"/> and
	/// nothing is recorded at all.
	/// </remarks>
	private sealed class SpanRecorder : IDisposable
	{
		private readonly ActivityListener _listener;
		private readonly List<Activity> _finished = [];
		private readonly Lock _gate = new();
		private bool _disposed;

		public SpanRecorder(ActivitySource source)
		{
			_listener = new ActivityListener
			{
				ShouldListenTo = candidate => ReferenceEquals(candidate, source),
				Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
				SampleUsingParentId = static (ref ActivityCreationOptions<string> _) => ActivitySamplingResult.AllData,
				ActivityStopped = activity =>
				{
					lock (_gate)
					{
						_finished.Add(activity);
					}
				},
			};

			ActivitySource.AddActivityListener(_listener);
		}

		public IReadOnlyList<Activity> Finished
		{
			get
			{
				lock (_gate)
				{
					return [.. _finished];
				}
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

	/// <summary>The narrowest store that lets a client call be observed: it keeps what was written and refuses everything else.</summary>
	/// <remarks>
	/// Every member the client does not touch throws rather than returning a default, so this fake can never make a
	/// test pass by quietly doing nothing — the same shape <c>WorkflowClientTests</c>' own fake uses.
	/// </remarks>
	private sealed class RecordingStore : IWorkflowStore
	{
		Task<WorkflowCountResult> IWorkflowStateStore.CountAsync(WorkflowQuery query, CancellationToken cancellationToken)
			=> Task.FromResult(new WorkflowCountResult { CountsByStatus = new Dictionary<WorkflowStatus, long>() });

		public WorkflowEvent? LastStartEvent { get; private set; }

		public WorkflowEvent? LastSentEvent { get; private set; }

		public string HubName => "test-hub";

		public Task CreateWorkflowAsync(CreateWorkflowRequest request, CancellationToken cancellationToken = default)
		{
			LastStartEvent = System.Text.Json.JsonSerializer.Deserialize<WorkflowMessage>(request.StartMessagePayload, Serializing.WorkflowJson.Wire)?.Event;
			return Task.CompletedTask;
		}

		public Task SendMessagesAsync(IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default)
		{
			LastSentEvent = System.Text.Json.JsonSerializer.Deserialize<WorkflowMessage>(messages[0].Payload, Serializing.WorkflowJson.Wire)?.Event;
			return Task.CompletedTask;
		}

		public Task<WorkflowSnapshot?> GetWorkflowStateAsync(string instanceId, string? executionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowPurgeResult> PurgeInstancesAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task CheckpointWorkflowAsync(WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task CompleteStepAsync(StepCompletion completion, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<WorkflowSnapshot>> GetAllExecutionStatesAsync(string instanceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<WorkflowHistoryEnvelope>> GetHistoryEventsAsync(string instanceId, string executionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowQueryResult> QueryAsync(WorkflowQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowClaim?> TryClaimWorkflowAsync(WorkflowWorkItemKind kind, TimeSpan receiveTimeout, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<DateTime> RenewWorkflowLockAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task AbandonWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task ReleaseWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<StepClaim?> TryClaimStepAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<DateTime> RenewStepLockAsync(string messageId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task AbandonStepAsync(string messageId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task CreateIfNotExistsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task DeleteAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task StartAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task StopAsync(bool isForced, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
