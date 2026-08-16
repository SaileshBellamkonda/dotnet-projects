// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

public abstract partial class WorkflowStoreConformanceTests
{
	private const int CONCURRENT_WORKER_COUNT = 8;

	/// <summary>
	/// With as many pending instances as concurrent workers, every worker must win a claim and no two workers may
	/// claim the same instance — the claimed instance IDs, sorted, must exactly match the seeded set.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimWorkflowAsync_WithConcurrentWorkers_EachOfManyInstancesIsClaimedExactlyOnce()
	{
		string[] instanceIds = await Task.WhenAll(Enumerable.Range(0, CONCURRENT_WORKER_COUNT)
			.Select(async _ => (await CreateInstanceAsync().ConfigureAwait(false)).InstanceId)).ConfigureAwait(false);

		WorkflowClaim?[] claims = await Task.WhenAll(Enumerable.Range(0, CONCURRENT_WORKER_COUNT)
			.Select(_ => Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken))).ConfigureAwait(false);

		Assert.All(claims, Assert.NotNull);
		Assert.Equal(instanceIds.Order(StringComparer.Ordinal), claims.Select(c => c!.InstanceId).Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Many workers racing to claim a single pending instance must produce exactly one winner; every other
	/// worker's claim attempt must return <see langword="null"/>.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimWorkflowAsync_WithConcurrentWorkers_ExactlyOneClaimsASingleInstance()
	{
		(string instanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);

		WorkflowClaim?[] claims = await Task.WhenAll(Enumerable.Range(0, CONCURRENT_WORKER_COUNT)
			.Select(_ => Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken))).ConfigureAwait(false);

		WorkflowClaim? winner = Assert.Single(claims, c => c is not null);
		Assert.Equal(instanceId, winner!.InstanceId);
	}

	/// <summary>
	/// Many workers racing to claim a single scheduled step must produce exactly one winner, mirroring the same
	/// exactly-once guarantee <see cref="WorkflowWorkItemKind.Workflow"/> claims provide for instances.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimStepAsync_WithConcurrentWorkers_ExactlyOneClaimsASingleScheduledStep()
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim workflowClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, workflowClaim.LockToken,
			consumedMessageIds: [.. workflowClaim.Messages.Select(m => m.MessageId)],
			stepMessages: [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"StepScheduled"}""" }]), TestContext.Current.CancellationToken).ConfigureAwait(false);

		StepClaim?[] claims = await Task.WhenAll(Enumerable.Range(0, CONCURRENT_WORKER_COUNT)
			.Select(_ => Store.TryClaimStepAsync(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken))).ConfigureAwait(false);

		Assert.Single(claims, c => c is not null);
	}

	/// <summary>
	/// Many concurrent <c>CreateWorkflowAsync</c> calls for the same instance ID must produce exactly one success;
	/// every other call must fail with <see cref="WorkflowInstanceAlreadyExistsException"/>.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflowAsync_WithConcurrentDuplicateCreates_ExactlyOneSucceeds()
	{
		string instanceId = NewInstanceId();

		Task[] attempts = [.. Enumerable.Range(0, CONCURRENT_WORKER_COUNT).Select(_ => Store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "ConformanceTestWorkflow",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken))];

		int succeeded = 0;
		int conflicted = 0;
		foreach (Task attempt in attempts)
		{
			try
			{
				await attempt.ConfigureAwait(true);
				succeeded++;
			}
			catch (WorkflowInstanceAlreadyExistsException)
			{
				conflicted++;
			}
		}

		Assert.Equal(1, succeeded);
		Assert.Equal(CONCURRENT_WORKER_COUNT - 1, conflicted);
	}
}
