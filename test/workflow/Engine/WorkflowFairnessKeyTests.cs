// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves that the fairness key, the tenant id the host gives a start, stays with the instance on every path that starts
/// or restarts work and reaches every step it schedules, unless the step call states another key.
/// </summary>
/// <remarks>
/// The turns run a real <see cref="WorkflowWorker"/>, so both the dispatcher and the store binding take part, over a
/// scripted store that accepts keys.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowFairnessKeyTests
{
	private const string KEY = "tenant-1";

	private static readonly DateTime _now = new(2026, 3, 10, 12, 0, 5, DateTimeKind.Utc);

	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

	[Fact]
	public async Task AStart_SaysTheKeyOnTheRequestAndTheStartRecord()
	{
		KeyedStore store = new();
		WorkflowClient client = new(store);

		_ = await client.StartWorkflowAsync("order-7", "Order", null, null, new StartWorkflowOptions { FairnessKey = KEY }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		CreateWorkflowRequest request = Assert.Single(store.Created);
		Assert.Equal(KEY, request.FairnessKey);
		WorkflowMessage message = Deserialize(request.StartMessagePayload);
		Assert.Equal(KEY, Assert.IsType<ExecutionStartedRecord>(message.Event).FairnessKey);
	}

	[Fact]
	public async Task AStart_WithAnOverLongKey_IsRefusedAndNothingIsWritten()
	{
		KeyedStore store = new();
		WorkflowClient client = new(store);
		StartWorkflowOptions options = new() { FairnessKey = new string('k', WorkflowLimitConstants.MAX_FAIRNESS_KEY_LENGTH + 1) };

		_ = await Assert.ThrowsAnyAsync<ArgumentException>(
			() => client.StartWorkflowAsync("order-7", "Order", null, null, options, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Empty(store.Created);
	}

	[Theory]
	[InlineData(KEY)]
	[InlineData(null)]
	public async Task TheRunContext_ReadsTheKeyOfTheInstance(string? key)
	{
		string? read = "unread";
		ScriptedWorkflow definition = new((context, _) =>
		{
			read = context.FairnessKey;
			return Task.FromResult<string?>(null);
		});

		_ = await StartAsync(definition, key).ConfigureAwait(true);

		Assert.Equal(key, read);
	}

	[Fact]
	public async Task AStep_CarriesTheKeyOfTheInstance()
	{
		ScriptedWorkflow definition = new(async (context, _) => await context.ScheduleStep<string>("A", null).ConfigureAwait(true));

		WorkflowStoreCheckpoint checkpoint = await StartAsync(definition, KEY).ConfigureAwait(true);

		AssertStepKey(KEY, checkpoint);
	}

	[Theory]
	[InlineData(KEY)]
	[InlineData(null)]
	public async Task AStepThatStatesAKey_CarriesItInsteadOfTheInstanceKey(string? instanceKey)
	{
		ScriptedWorkflow definition = new(async (context, _) =>
			await context.ScheduleStep<string>("A", null, new StepScheduleOptions { FairnessKey = "tenant-2" }).ConfigureAwait(true));

		WorkflowStoreCheckpoint checkpoint = await StartAsync(definition, instanceKey).ConfigureAwait(true);

		AssertStepKey("tenant-2", checkpoint);
		Assert.Equal(instanceKey, checkpoint.State!.FairnessKey);
	}

	// The length limit is that of the contract, so the call is refused in the workflow and not by the store.
	[Fact]
	public async Task AStepWithAnOverLongKey_IsRefused()
	{
		ScriptedWorkflow definition = new(async (context, _) =>
			await context.ScheduleStep<string>("A", null, new StepScheduleOptions { FairnessKey = new string('k', WorkflowLimitConstants.MAX_FAIRNESS_KEY_LENGTH + 1) }).ConfigureAwait(true));

		WorkflowStoreCheckpoint checkpoint = await StartAsync(definition, KEY).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Failed, checkpoint.State!.Status);
		Assert.Empty(checkpoint.StepMessages);
	}

	[Fact]
	public async Task ASubWorkflow_IsStartedWithTheKeyOfItsParent()
	{
		ScriptedWorkflow definition = new(async (context, _) => await context.CreateSubWorkflow<string>("Child", null, "child-1", null).ConfigureAwait(true));

		WorkflowStoreCheckpoint checkpoint = await StartAsync(definition, KEY).ConfigureAwait(true);

		WorkflowOutboundMessage start = Assert.Single(checkpoint.WorkflowMessages);
		Assert.Equal(KEY, start.TargetInstanceBootstrap!.FairnessKey);
		Assert.Equal(KEY, Assert.IsType<ExecutionStartedRecord>(Deserialize(start.Payload).Event).FairnessKey);
		Assert.Equal(KEY, Assert.Single(History(checkpoint).OfType<SubWorkflowCreatedRecord>()).FairnessKey);
		Assert.Equal(KEY, checkpoint.State!.FairnessKey);
	}

	[Fact]
	public async Task ContinueAsNew_KeepsTheKey()
	{
		ScriptedWorkflow definition = new((context, _) =>
		{
			context.ContinueAsNew(null);
			return Task.FromResult<string?>(null);
		});

		WorkflowStoreCheckpoint checkpoint = await StartAsync(definition, KEY).ConfigureAwait(true);

		AssertStartsANewKeyedExecution(checkpoint);
	}

	[Fact]
	public async Task ARewind_KeepsTheKey()
	{
		ScriptedWorkflow definition = new((_, _) => Task.FromException<string?>(new InvalidOperationException("boom")));
		WorkflowStoreCheckpoint failed = await StartAsync(definition, KEY).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.State!.Status);

		WorkflowStoreCheckpoint rewound = await RunTurnAsync(
			definition,
			Instance(),
			History(failed),
			new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }).ConfigureAwait(true);

		AssertStartsANewKeyedExecution(rewound);
	}

	[Fact]
	public async Task ARerunFromAStep_KeepsTheKey()
	{
		ScriptedWorkflow definition = new(async (context, _) => await context.ScheduleStep<string>("A", null).ConfigureAwait(true));
		WorkflowStoreCheckpoint scheduled = await StartAsync(definition, KEY).ConfigureAwait(true);
		WorkflowStoreCheckpoint completed = await RunTurnAsync(
			definition,
			Instance(),
			History(scheduled),
			new StepCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "\"a\"" }).ConfigureAwait(true);
		List<WorkflowEvent> history = [.. History(scheduled), .. History(completed)];

		WorkflowStoreCheckpoint rerun = await RunTurnAsync(
			definition,
			Instance(),
			history,
			new ExecutionRerunRecord
			{
				EventId = -1,
				FromSequenceNumber = history.FindIndex(recorded => recorded is StepScheduledRecord),
				ExpectedExecutionId = Instance().ExecutionId!,
				Reason = "again",
			}).ConfigureAwait(true);

		AssertStartsANewKeyedExecution(rerun);
		AssertStepKey(KEY, rerun);
	}

	// The snapshot is what running an instance again reads the key from.
	[Fact]
	public async Task TheInstanceState_HoldsTheKey()
	{
		ScriptedWorkflow definition = new((_, _) => Task.FromResult<string?>(null));

		WorkflowStoreCheckpoint checkpoint = await StartAsync(definition, KEY).ConfigureAwait(true);

		Assert.Equal(KEY, checkpoint.State!.FairnessKey);
	}

	[Fact]
	public void AScheduledStart_TakesTheKeyOfTheSchedule()
	{
		WorkflowScheduleClaim claim = new()
		{
			LockToken = "token-1",
			Now = _now,
			RunningInstanceIds = [],
			Schedule = new WorkflowSchedule
			{
				Definition = Schedule(KEY),
				Revision = 1,
				NextDueAt = _now.AddSeconds(-5),
				RecentInstanceIds = [],
				CreatedAt = _now.AddDays(-1),
				UpdatedAt = _now.AddDays(-1),
			},
		};

		CreateWorkflowRequest request = Assert.Single(WorkflowScheduleRoundPlanner.Plan(claim, maxStartsPerRound: 10).Starts);

		Assert.Equal(KEY, request.FairnessKey);
		Assert.Equal(KEY, Assert.IsType<ExecutionStartedRecord>(Deserialize(request.StartMessagePayload).Event).FairnessKey);
	}

	[Fact]
	public void ASchedule_WithAnOverLongKey_IsRefused()
	{
		WorkflowScheduleDefinition definition = Schedule(new string('k', WorkflowLimitConstants.MAX_FAIRNESS_KEY_LENGTH + 1));

		_ = Assert.ThrowsAny<ArgumentException>(() => WorkflowScheduleValidator.Validate(definition));
	}

	// An entity serves every tenant, so what a keyed workflow sends it carries no key.
	[Fact]
	public async Task EntitySignalsAndCalls_CarryNoKey()
	{
		ScriptedWorkflow definition = new(async (context, _) =>
		{
			context.SignalEntity("counter", "k", "add", 1);
			return await context.CallEntityAsync<string>("counter", "k", "get").ConfigureAwait(true);
		});

		WorkflowStoreCheckpoint checkpoint = await StartAsync(definition, KEY).ConfigureAwait(true);

		Assert.Equal(2, checkpoint.WorkflowMessages.Count);
		Assert.All(checkpoint.WorkflowMessages, message =>
		{
			Assert.Null(message.FairnessKey);
			Assert.Null(message.TargetInstanceBootstrap?.FairnessKey);
		});
	}

	private static WorkflowScheduleDefinition Schedule(string key)
		=> new() { Id = "nightly", WorkflowName = "Report", Cron = "*/10 * * * *", FairnessKey = key };

	private static WorkflowInstanceId Instance() => new() { InstanceId = "keyed-1", ExecutionId = "keyed-exec" };

	private static Task<WorkflowStoreCheckpoint> StartAsync(WorkflowDefinition definition, string? key)
	{
		WorkflowInstanceId instance = Instance();
		return RunTurnAsync(definition, instance, [], new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance, FairnessKey = key });
	}

	private static async Task<WorkflowStoreCheckpoint> RunTurnAsync(WorkflowDefinition definition, WorkflowInstanceId instance, IReadOnlyList<WorkflowEvent> history, WorkflowEvent arrived)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		KeyedStore store = new()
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

	// The step dispatcher reads the event in the message, replay reads the history and the store reads the message itself.
	private static void AssertStepKey(string key, WorkflowStoreCheckpoint checkpoint)
	{
		WorkflowOutboundMessage message = Assert.Single(checkpoint.StepMessages);
		Assert.Equal(key, message.FairnessKey);
		Assert.Equal(key, Assert.IsType<StepScheduledRecord>(Deserialize(message.Payload).Event).FairnessKey);
		Assert.Equal(key, Assert.Single(History(checkpoint).OfType<StepScheduledRecord>()).FairnessKey);
	}

	private static void AssertStartsANewKeyedExecution(WorkflowStoreCheckpoint checkpoint)
	{
		Assert.NotEqual(Instance().ExecutionId, checkpoint.ExecutionId);
		Assert.Equal(KEY, Assert.Single(History(checkpoint).OfType<ExecutionStartedRecord>()).FairnessKey);
		Assert.Equal(KEY, checkpoint.State!.FairnessKey);
	}

	private static List<WorkflowEvent> History(WorkflowStoreCheckpoint checkpoint)
		=> [.. checkpoint.NewHistoryEvents.Select(envelope => (WorkflowEvent)JsonPayloadSerializer.Default.Deserialize(envelope.Payload, typeof(WorkflowEvent))!)];

	private static WorkflowMessage Deserialize(string payload)
		=> (WorkflowMessage)JsonPayloadSerializer.Default.Deserialize(payload, typeof(WorkflowMessage))!;

	private sealed class KeyedStore : ScriptedWorkflowStore, IWorkflowMessageTransport
	{
		public bool SupportsStepLimits => true;
	}

	private sealed class ScriptedWorkflow(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
	}
}
