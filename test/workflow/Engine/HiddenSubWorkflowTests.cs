// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves what the store is told about hidden instances: a sub-workflow is hidden unless the caller asks for a visible
/// one and stays hidden when rewound, a hidden instance stays hidden when run again, and a history recorded without the
/// flag still replays.
/// </summary>
/// <remarks>
/// Each turn runs a real <see cref="WorkflowWorker"/>, so both the dispatcher and the store binding take part, over a
/// scripted store of its own.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HiddenSubWorkflowTests
{
	private const string PARENT_ID = "parent-1";
	private const string CHILD_ID = "child-1";

	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ASubWorkflow_IsCreatedHidden_UnlessTheCallerAsksForAVisibleOne(bool asksForVisible)
	{
		WorkflowStoreCheckpoint checkpoint = await StartParentAsync(Parent(asksForVisible)).ConfigureAwait(true);

		WorkflowOutboundMessage start = Assert.Single(checkpoint.WorkflowMessages);
		Assert.Equal(!asksForVisible, start.TargetInstanceBootstrap!.IsHidden);
		Assert.Equal(!asksForVisible, Assert.IsType<ExecutionStartedRecord>(Read(start).Event).IsHidden);
		Assert.Equal(!asksForVisible, Assert.Single(History(checkpoint).OfType<SubWorkflowCreatedRecord>()).IsHidden);
		Assert.False(checkpoint.State!.IsHidden);
	}

	[Fact]
	public async Task AParentHistoryRecordedWithoutTheFlag_ReplaysToCompletion()
	{
		WorkflowInstanceId parent = new() { InstanceId = PARENT_ID, ExecutionId = "parent-exec" };

		WorkflowStoreCheckpoint checkpoint = await RunTurnAsync(
			Parent(asksForVisible: false),
			parent,
			[
				new TurnStartedRecord { EventId = -1 },
				new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = parent },
				new SubWorkflowCreatedRecord { EventId = 0, Name = "Child", InstanceId = CHILD_ID },
			],
			new SubWorkflowCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "\"child-result\"" }).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, checkpoint.State!.Status);
		Assert.Null(checkpoint.State.FailureDetails);
	}

	[Fact]
	public async Task AHiddenChild_IsStillHiddenAfterARewind()
	{
		ScriptedWorkflow child = new((_, _) => Task.FromException<string?>(new InvalidOperationException("boom")));
		(WorkflowInstanceId instance, ExecutionStartedRecord start) = await HiddenChildStartAsync().ConfigureAwait(true);
		WorkflowStoreCheckpoint failed = await RunTurnAsync(child, instance, [], start).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.State!.Status);

		WorkflowStoreCheckpoint rewound = await RunTurnAsync(
			child,
			instance,
			History(failed),
			new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }).ConfigureAwait(true);

		AssertStartsANewHiddenExecution(rewound, instance);
	}

	[Fact]
	public async Task AHiddenInstance_IsStillHiddenWhenRunAgainFromATask()
	{
		// A top-level instance: the engine refuses to run a sub-workflow again on its own.
		ScriptedWorkflow definition = new(async (context, _) => await context.ScheduleStep<string>("A", null).ConfigureAwait(true));
		WorkflowInstanceId instance = new() { InstanceId = "hidden-1", ExecutionId = "hidden-exec" };
		ExecutionStartedRecord start = new() { EventId = -1, Name = "TestWorkflow", Instance = instance, IsHidden = true };
		WorkflowStoreCheckpoint scheduled = await RunTurnAsync(definition, instance, [], start).ConfigureAwait(true);
		WorkflowStoreCheckpoint completed = await RunTurnAsync(
			definition,
			instance,
			History(scheduled),
			new StepCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "\"a\"" }).ConfigureAwait(true);
		List<WorkflowEvent> history = [.. History(scheduled), .. History(completed)];

		WorkflowStoreCheckpoint rerun = await RunTurnAsync(
			definition,
			instance,
			history,
			new ExecutionRerunRecord
			{
				EventId = -1,
				FromSequenceNumber = history.FindIndex(recorded => recorded is StepScheduledRecord),
				ExpectedExecutionId = instance.ExecutionId!,
				Reason = "again",
			}).ConfigureAwait(true);

		AssertStartsANewHiddenExecution(rerun, instance);
	}

	private static ScriptedWorkflow Parent(bool asksForVisible) => new(async (context, _) => asksForVisible
		? await context.CreateSubWorkflow<string>("Child", null, CHILD_ID, null, new SubWorkflowOptions { IsHidden = false }).ConfigureAwait(true)
		: await context.CreateSubWorkflow<string>("Child", null, CHILD_ID, null).ConfigureAwait(true));

	private static Task<WorkflowStoreCheckpoint> StartParentAsync(WorkflowDefinition definition)
	{
		WorkflowInstanceId parent = new() { InstanceId = PARENT_ID, ExecutionId = "parent-exec" };
		return RunTurnAsync(definition, parent, [], new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = parent });
	}

	// The start message a parent's default call really sends, so the child's history begins as the engine writes it.
	private static async Task<(WorkflowInstanceId Instance, ExecutionStartedRecord Start)> HiddenChildStartAsync()
	{
		WorkflowStoreCheckpoint checkpoint = await StartParentAsync(Parent(asksForVisible: false)).ConfigureAwait(false);
		WorkflowMessage message = Read(Assert.Single(checkpoint.WorkflowMessages));

		// The child runs under the one registration these turns use.
		ExecutionStartedRecord sent = Assert.IsType<ExecutionStartedRecord>(message.Event);
		ExecutionStartedRecord start = new()
		{
			EventId = sent.EventId,
			Name = "TestWorkflow",
			Instance = sent.Instance,
			Parent = sent.Parent,
			IsHidden = sent.IsHidden,
		};

		return (message.Instance, start);
	}

	private static async Task<WorkflowStoreCheckpoint> RunTurnAsync(WorkflowDefinition definition, WorkflowInstanceId instance, IReadOnlyList<WorkflowEvent> history, WorkflowEvent arrived)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ScriptedWorkflowStore store = new()
		{
			History = [.. history.Select((recorded, index) => new WorkflowHistoryEnvelope { SequenceNumber = index, Payload = JsonPayloadSerializer.Default.Serialize(recorded)! })],
		};
		store.EnqueueWorkflow(new WorkflowClaim
		{
			InstanceId = instance.InstanceId,
			ExecutionId = instance.ExecutionId!,
			ExecutionCreatedAt = DateTime.UtcNow,
			LockToken = "lock-1",
			LockedUntil = DateTime.UtcNow.AddMinutes(10),
			Messages = [new WorkflowMessageEnvelope { MessageId = "m-1", Payload = JsonPayloadSerializer.Default.Serialize(new WorkflowMessage { Event = arrived, Instance = instance })! }],
		});

		WorkflowWorker worker = new(store) { CaptureLogs = false };
		await using (worker.ConfigureAwait(false))
		{
			worker.AddWorkflows(new InstanceFactory<WorkflowDefinition>("TestWorkflow", version: null, _ => definition));
			await worker.StartAsync(cancellationToken).ConfigureAwait(false);
			WorkflowStoreCheckpoint checkpoint = await store.CheckpointFor(instance.InstanceId).WaitAsync(_timeout, cancellationToken).ConfigureAwait(false);
			await worker.StopAsync(forced: true, cancellationToken).ConfigureAwait(false);

			return checkpoint;
		}
	}

	private static void AssertStartsANewHiddenExecution(WorkflowStoreCheckpoint checkpoint, WorkflowInstanceId previous)
	{
		Assert.NotEqual(previous.ExecutionId, checkpoint.ExecutionId);
		Assert.True(Assert.Single(History(checkpoint).OfType<ExecutionStartedRecord>()).IsHidden);
		Assert.True(checkpoint.State!.IsHidden);
	}

	private static List<WorkflowEvent> History(WorkflowStoreCheckpoint checkpoint)
		=> [.. checkpoint.NewHistoryEvents.Select(envelope => (WorkflowEvent)JsonPayloadSerializer.Default.Deserialize(envelope.Payload, typeof(WorkflowEvent))!)];

	private static WorkflowMessage Read(WorkflowOutboundMessage message)
		=> (WorkflowMessage)JsonPayloadSerializer.Default.Deserialize(message.Payload, typeof(WorkflowMessage))!;

	private sealed class ScriptedWorkflow(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
	}
}
