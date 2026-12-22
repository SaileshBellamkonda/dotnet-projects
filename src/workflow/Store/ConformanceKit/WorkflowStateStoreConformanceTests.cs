// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// A provider-agnostic conformance kit for <see cref="IWorkflowStateStore"/>'s query and purge surface, run against
/// whatever store <see cref="IWorkflowStateStoreFactory"/> hands back as <c>UnderTest</c> — every assertion here calls
/// only <see cref="IWorkflowStateStore"/> members, never anything claim/lease/queue-shaped. A provider whose state
/// facet is independently constructible (see <see cref="IWorkflowStateStoreFactory"/>'s remarks) can run this suite a
/// second time against a bare state-only instance, proving the state/transport split is a real implementation
/// seam.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Inherited by a concrete provider's own test project, outside this assembly.")]
public abstract partial class WorkflowStateStoreConformanceTests(IWorkflowStateStoreFactory factory) : IAsyncLifetime
{
	/// <summary>
	/// Gets the state store under test — every assertion in this kit calls only this instance.
	/// </summary>
	protected IWorkflowStateStore Store { get; private set; } = null!;

	/// <summary>
	/// Gets the full store used to seed data and manage the task hub's lifecycle. Never asserted against directly.
	/// </summary>
	protected IWorkflowStore Seeder { get; private set; } = null!;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		(IWorkflowStateStore underTest, IWorkflowStore seeder) = await factory.CreateAsync($"conformance-state-{Guid.NewGuid():N}").ConfigureAwait(false);
		Store = underTest;
		Seeder = seeder;

		await Seeder.CreateIfNotExistsAsync().ConfigureAwait(false);
		await Seeder.StartAsync().ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await Seeder.StopAsync(isForced: true).ConfigureAwait(false);
		await Seeder.DeleteAsync().ConfigureAwait(false);

		if (Seeder is IAsyncDisposable disposableSeeder)
		{
			await disposableSeeder.DisposeAsync().ConfigureAwait(false);
		}

		// UnderTest and Seeder may be the very same instance (a provider that only ever offers the full
		// aggregate) — never dispose it twice.
		if (!ReferenceEquals(Store, Seeder) && Store is IAsyncDisposable disposableStore)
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
	/// Seeds a brand-new, already-completed workflow instance via <see cref="Seeder"/>: creates it, claims
	/// its start message, and checkpoints it straight to a terminal status — the shape query/purge tests need
	/// (an instance with a real <c>CompletedTime</c>, filterable by name/tags/status), built without depending on
	/// anything but <see cref="IWorkflowStore"/>'s own already-conformance-tested write path.
	/// </summary>
	protected async Task<(string InstanceId, DateTime CreatedAt, DateTime CompletedAt)> SeedCompletedInstanceAsync(
		string? instanceId = null,
		string name = "ConformanceTestWorkflow",
		WorkflowStatus status = WorkflowStatus.Completed,
		IDictionary<string, string>? tags = null,
		DateTime? createdAt = null,
		ParentWorkflowInfo? parent = null,
		bool isHidden = false,
		IReadOnlyList<WorkflowStatus>? dedupeStatuses = null,
		Func<string, string, WorkflowStoreApprovalChanges>? approvals = null,
		string? customStatus = null)
	{
		instanceId ??= NewInstanceId();
		string executionId = Guid.NewGuid().ToString("N");
		DateTime executionCreatedAt = createdAt ?? DateTime.UtcNow;

		await Seeder.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = executionCreatedAt,
			Name = name,
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			DedupeStatuses = dedupeStatuses ?? [],
			IsHidden = isHidden,
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);

		// An entity-shaped instance ID (@name@key) is only visible to an Entity-kind claim. Routed through the one
		// shared definition rather than a local test for the leading '@': the two disagree on an id like "@name",
		// which the schema's IS_ENTITY column (INSTANCE_ID LIKE '@%@%') calls a workflow, and claiming the wrong
		// pool here returns null and NREs on the line below rather than reporting anything useful.
		WorkflowWorkItemKind claimKind = EntityInstanceId.IsEntity(instanceId) ? WorkflowWorkItemKind.Entity : WorkflowWorkItemKind.Workflow;
		WorkflowClaim claim = (await Seeder.TryClaimWorkflowAsync(claimKind, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		DateTime completedAt = DateTime.UtcNow;
		WorkflowSnapshot state = new()
		{
			Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = executionId },
			Name = name,
			Version = "1.0",
			Status = status,
			Parent = parent,
			CreatedTime = executionCreatedAt,
			LastUpdatedTime = completedAt,
			CompletedTime = approvals is null ? completedAt : null,
			CustomStatus = customStatus,
			Tags = tags is null ? null! : new Dictionary<string, string>(tags, StringComparer.Ordinal),
		};

		await Seeder.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = executionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(m => m.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [],
			State = state,
			Approvals = approvals?.Invoke(instanceId, executionId),
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);

		return (instanceId, executionCreatedAt, completedAt);
	}
}
