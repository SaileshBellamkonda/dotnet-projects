// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// A provider-agnostic conformance kit: every test here runs against <see cref="IWorkflowStore"/>'s own contract,
/// never a concrete provider's implementation type, so it doubles as a reusable suite any provider's own test
/// project can inherit for free.
/// </summary>
/// <remarks>
/// Each test class gets a fresh, uniquely-named task hub (see <see cref="InitializeAsync"/>), so tests never
/// interfere with each other even when a provider's test runner parallelizes across test classes.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Inherited by a concrete provider's own test project, outside this assembly.")]
public abstract partial class WorkflowStoreConformanceTests(IWorkflowStoreFactory factory) : IAsyncLifetime
{
	/// <summary>
	/// Gets the store under test, bound to a fresh task hub for this test class instance.
	/// </summary>
	protected IWorkflowStore Store { get; private set; } = null!;

	/// <summary>
	/// Gets the lease duration <see cref="Store"/> was configured with.
	/// </summary>
	protected TimeSpan LeaseDuration => factory.LeaseDuration;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		Store = await factory.CreateStoreAsync($"conformance-{Guid.NewGuid():N}").ConfigureAwait(false);
		await Store.CreateIfNotExistsAsync().ConfigureAwait(false);
		await Store.StartAsync().ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await Store.StopAsync(isForced: true).ConfigureAwait(false);
		await Store.DeleteAsync().ConfigureAwait(false);

		if (Store is IAsyncDisposable disposableStore)
		{
			await disposableStore.DisposeAsync().ConfigureAwait(false);
		}

		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Builds a fresh, unique instance ID, prefixed with the calling test's name for readability in provider logs.
	/// </summary>
	/// <param name="testName">Filled in automatically with the caller's member name.</param>
	protected static string NewInstanceId([CallerMemberName] string testName = "") => $"{testName}-{Guid.NewGuid():N}";

	/// <summary>
	/// Atomically creates a brand-new workflow instance via <see cref="Store"/>, with an empty
	/// <see cref="CreateWorkflowRequest.DedupeStatuses"/> (the framework's default, non-overwriting
	/// semantics).
	/// </summary>
	/// <param name="instanceId">The instance ID to create, or <see langword="null"/> to mint a fresh one.</param>
	protected async Task<(string InstanceId, string ExecutionId, DateTime ExecutionCreatedAt)> CreateInstanceAsync(string? instanceId = null)
	{
		instanceId ??= NewInstanceId();
		string executionId = Guid.NewGuid().ToString("N");
		DateTime executionCreatedAt = DateTime.UtcNow;

		await Store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = executionCreatedAt,
			Name = "ConformanceTestWorkflow",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);

		return (instanceId, executionId, executionCreatedAt);
	}

	/// <summary>
	/// Builds a minimal, valid <see cref="WorkflowSnapshot"/> for a checkpoint, with sensible test defaults.
	/// </summary>
	protected static WorkflowSnapshot BuildState(
		string instanceId,
		string executionId,
		WorkflowStatus status,
		DateTime executionCreatedAt,
		string? output = null,
		string? input = null,
		ParentWorkflowInfo? parent = null) => new()
		{
			Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = executionId },
			Name = "ConformanceTestWorkflow",
			Version = "1.0",
			Status = status,
			CreatedTime = executionCreatedAt,
			LastUpdatedTime = DateTime.UtcNow,
			CompletedTime = status is WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Terminated or WorkflowStatus.Canceled
			? DateTime.UtcNow
			: default,
			Input = input,
			Parent = parent,
			Output = output,
		};

	/// <summary>
	/// Builds a minimal checkpoint that keeps an instance's execution running, with no history/messages beyond
	/// what the caller supplies.
	/// </summary>
	protected static WorkflowStoreCheckpoint BuildCheckpoint(
		string instanceId,
		string executionId,
		DateTime executionCreatedAt,
		string lockToken,
		IReadOnlyList<WorkflowHistoryEnvelope>? newHistoryEvents = null,
		IReadOnlyList<string>? consumedMessageIds = null,
		IReadOnlyList<WorkflowOutboundMessage>? workflowMessages = null,
		IReadOnlyList<WorkflowOutboundMessage>? timerMessages = null,
		IReadOnlyList<WorkflowOutboundMessage>? stepMessages = null,
		WorkflowStatus status = WorkflowStatus.Running,
		string? output = null,
		PriorWorkflowExecution? continuedFrom = null,
		string? input = null,
		ParentWorkflowInfo? parent = null) => new()
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = executionCreatedAt,
			LockToken = lockToken,
			NewHistoryEvents = newHistoryEvents ?? [],
			ConsumedMessageIds = consumedMessageIds ?? [],
			WorkflowMessages = workflowMessages ?? [],
			TimerMessages = timerMessages ?? [],
			StepMessages = stepMessages ?? [],
			State = BuildState(instanceId, executionId, status, executionCreatedAt, output, input, parent),
			ContinuedFrom = continuedFrom,
		};
}
