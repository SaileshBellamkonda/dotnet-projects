// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

public abstract partial class WorkflowStoreConformanceTests
{
	/// <summary>
	/// The first checkpoint of an instance that a client started must persist the input the execution started with:
	/// the row was created by the start call, which carries the input only inside the opaque start message, so the
	/// checkpoint is the one place the input can reach the state a reader gets back.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_FirstCheckpointOfAClientStartedInstance_PersistsItsInput()
	{
		const string input = """{"target":"n1"}""";
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, claim.LockToken,
			consumedMessageIds: [.. claim.Messages.Select(m => m.MessageId)],
			input: input), TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(state);
		Assert.Equal(input, state.Input);
		Assert.Null(state.Parent);
	}

	/// <summary>
	/// The first checkpoint of a sub-workflow must persist the input and the parent link the execution started with:
	/// the row was created by the parent's checkpoint (<c>TargetInstanceBootstrap</c>) with neither, so a child's own
	/// first checkpoint is the only writer of both.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_FirstCheckpointOfABootstrappedSubWorkflow_PersistsItsInputAndParent()
	{
		const string input = """{"target":"n2"}""";
		(string parentInstanceId, string parentExecutionId, DateTime parentExecutionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim parentClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		string childInstanceId = NewInstanceId();
		string childExecutionId = Guid.NewGuid().ToString("N");
		DateTime childExecutionCreatedAt = DateTime.UtcNow;
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			parentInstanceId, parentExecutionId, parentExecutionCreatedAt, parentClaim.LockToken,
			consumedMessageIds: [.. parentClaim.Messages.Select(m => m.MessageId)],
			workflowMessages:
			[
				new WorkflowOutboundMessage
				{
					TargetInstanceId = childInstanceId,
					Payload = """{"eventType":"ExecutionStarted"}""",
					TargetInstanceBootstrap = new WorkflowInstanceBootstrap
					{
						ExecutionId = childExecutionId,
						ExecutionCreatedAt = childExecutionCreatedAt,
						Name = "ConformanceTestWorkflow",
						Version = "1.0",
					},
				},
			]), TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowClaim childClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		Assert.Equal(childInstanceId, childClaim.InstanceId);

		ParentWorkflowInfo parent = new()
		{
			Instance = new WorkflowInstanceId { InstanceId = parentInstanceId, ExecutionId = parentExecutionId },
			TaskScheduleId = 3,
		};
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			childInstanceId, childExecutionId, childExecutionCreatedAt, childClaim.LockToken,
			consumedMessageIds: [.. childClaim.Messages.Select(m => m.MessageId)],
			input: input,
			parent: parent), TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(childInstanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(state);
		Assert.Equal(input, state.Input);
		Assert.NotNull(state.Parent);
		Assert.Equal(parentInstanceId, state.Parent.Instance.InstanceId);
		Assert.Equal(parentExecutionId, state.Parent.Instance.ExecutionId);
		Assert.Equal(3, state.Parent.TaskScheduleId);
	}

	/// <summary>
	/// What an execution started with never changes: a later checkpoint of the same execution, whatever input or parent
	/// its state carries (or lacks), must leave the first values in place.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_LaterCheckpointOfTheSameExecution_KeepsTheFirstInputAndParent()
	{
		const string input = """{"target":"first"}""";
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		ParentWorkflowInfo parent = new()
		{
			Instance = new WorkflowInstanceId { InstanceId = "the-parent", ExecutionId = "the-parent-execution" },
			TaskScheduleId = 1,
		};

		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, claim.LockToken,
			consumedMessageIds: [.. claim.Messages.Select(m => m.MessageId)],
			input: input,
			parent: parent), TestContext.Current.CancellationToken).ConfigureAwait(false);

		// Nothing is pending after the first checkpoint, so a second claim needs a message to claim.
		await Store.SendMessagesAsync(
			[new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EventRaised"}""" }],
			TestContext.Current.CancellationToken).ConfigureAwait(false);
		WorkflowClaim second = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		// The later checkpoint carries a different input and a different parent.
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, second.LockToken,
			consumedMessageIds: [.. second.Messages.Select(m => m.MessageId)],
			input: """{"target":"second"}""",
			parent: parent with { TaskScheduleId = 2 }), TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(state);
		Assert.Equal(input, state.Input);
		Assert.Equal(1, state.Parent?.TaskScheduleId);
	}

	/// <summary>
	/// A checkpoint that starts a sub-workflow records the parent with the new instance: the child reports it, and where its
	/// execution is current, before it has been claimed or has run a turn.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_WithABootstrapNamingAParent_ReportsItBeforeTheChildIsClaimed()
	{
		ParentWorkflowInfo parent = NewParentInfo(taskScheduleId: 4);

		(string childInstanceId, string childExecutionId, _) = await StartChildThroughACheckpointAsync(parent).ConfigureAwait(false);

		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(childInstanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(state);
		Assert.Equal(childExecutionId, state.Instance.ExecutionId);
		Assert.Equal(WorkflowStatus.Pending, state.Status);
		AssertParent(parent, state.Parent);
	}

	/// <summary>
	/// A send that starts a sub-workflow records the parent with the new instance, as a checkpoint does.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessagesAsync_WithABootstrapNamingAParent_ReportsItBeforeTheChildIsClaimed()
	{
		ParentWorkflowInfo parent = NewParentInfo(taskScheduleId: 5);
		string childInstanceId = NewInstanceId();

		await Store.SendMessagesAsync([ChildStart(childInstanceId, Guid.NewGuid().ToString("N"), DateTime.UtcNow, parent)], TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(childInstanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(state);
		AssertParent(parent, state.Parent);
	}

	/// <summary>
	/// The first checkpoint of the child may name another parent than the one it was created with, and that parent replaces it,
	/// so what the child reports does not depend on which of the two writers came first.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_FirstCheckpointNamingAnotherParent_ReplacesTheOneItWasCreatedWith()
	{
		ParentWorkflowInfo created = NewParentInfo(taskScheduleId: 1);
		ParentWorkflowInfo replacement = NewParentInfo(taskScheduleId: 2);
		(string childInstanceId, string childExecutionId, DateTime childExecutionCreatedAt) = await StartChildThroughACheckpointAsync(created).ConfigureAwait(false);
		WorkflowClaim childClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		Assert.Equal(childInstanceId, childClaim.InstanceId);

		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			childInstanceId, childExecutionId, childExecutionCreatedAt, childClaim.LockToken,
			consumedMessageIds: [.. childClaim.Messages.Select(m => m.MessageId)],
			parent: replacement), TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(childInstanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(state);
		AssertParent(replacement, state.Parent);
	}

	/// <summary>
	/// A bootstrap whose target already exists changes nothing about it, the parent included: the instance keeps the parent it
	/// was created with and its execution.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessagesAsync_WithABootstrapNamingAParent_LeavesTheParentOfAnInstanceThatExists()
	{
		ParentWorkflowInfo first = NewParentInfo(taskScheduleId: 1);
		ParentWorkflowInfo second = NewParentInfo(taskScheduleId: 2);
		string childInstanceId = NewInstanceId();
		string childExecutionId = Guid.NewGuid().ToString("N");
		await Store.SendMessagesAsync([ChildStart(childInstanceId, childExecutionId, DateTime.UtcNow, first)], TestContext.Current.CancellationToken).ConfigureAwait(false);

		await Store.SendMessagesAsync([ChildStart(childInstanceId, Guid.NewGuid().ToString("N"), DateTime.UtcNow, second)], TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(childInstanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(state);
		Assert.Equal(childExecutionId, state.Instance.ExecutionId);
		AssertParent(first, state.Parent);
	}

	/// <summary>Starts a child under <paramref name="parent"/> through the checkpoint of a freshly created, claimed instance.</summary>
	private async Task<(string InstanceId, string ExecutionId, DateTime ExecutionCreatedAt)> StartChildThroughACheckpointAsync(ParentWorkflowInfo parent)
	{
		(string parentInstanceId, string parentExecutionId, DateTime parentExecutionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim parentClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		Assert.Equal(parentInstanceId, parentClaim.InstanceId);

		string childInstanceId = NewInstanceId();
		string childExecutionId = Guid.NewGuid().ToString("N");
		DateTime childExecutionCreatedAt = DateTime.UtcNow;
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			parentInstanceId, parentExecutionId, parentExecutionCreatedAt, parentClaim.LockToken,
			consumedMessageIds: [.. parentClaim.Messages.Select(m => m.MessageId)],
			workflowMessages: [ChildStart(childInstanceId, childExecutionId, childExecutionCreatedAt, parent)]), TestContext.Current.CancellationToken).ConfigureAwait(false);

		return (childInstanceId, childExecutionId, childExecutionCreatedAt);
	}

	private static WorkflowOutboundMessage ChildStart(string instanceId, string executionId, DateTime executionCreatedAt, ParentWorkflowInfo parent) => new()
	{
		TargetInstanceId = instanceId,
		Payload = """{"eventType":"ExecutionStarted"}""",
		TargetInstanceBootstrap = new WorkflowInstanceBootstrap
		{
			ExecutionId = executionId,
			ExecutionCreatedAt = executionCreatedAt,
			Name = "ConformanceTestWorkflow",
			Version = "1.0",
			Parent = parent,
		},
	};

	private static ParentWorkflowInfo NewParentInfo(int taskScheduleId) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = NewInstanceId("parent"), ExecutionId = Guid.NewGuid().ToString("N") },
		TaskScheduleId = taskScheduleId,
	};

	/// <summary>Asserts the linkage a store persists: the parent's instance and execution and the task, not the name and version it may not keep.</summary>
	private static void AssertParent(ParentWorkflowInfo expected, ParentWorkflowInfo? actual)
	{
		Assert.NotNull(actual);
		Assert.Equal(expected.Instance.InstanceId, actual.Instance.InstanceId);
		Assert.Equal(expected.Instance.ExecutionId, actual.Instance.ExecutionId);
		Assert.Equal(expected.TaskScheduleId, actual.TaskScheduleId);
	}
}
