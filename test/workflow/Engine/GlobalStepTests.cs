// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves what the dispatcher stores for a global step: the result on the record of the turn that computed it, in the
/// same checkpoint, with no step record or message, counted by a counter of its own.
/// </summary>
public sealed class GlobalStepTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnOrdinaryTurn_StoresTheResultOnItsTurnRecordOnly()
	{
		using GlobalStepHarness harness = new();
		ScriptedWorkflowDefinition definition = new(async (context, _) => await Call(context, "n").ConfigureAwait(true));

		WorkflowCheckpointRequest turn = await harness.StartAsync(definition);

		GlobalStepResult result = Assert.Single(Assert.Single(turn.ReplayState.NewEvents.OfType<TurnStartedRecord>()).GlobalResults!);
		Assert.Equal(result.Result, GlobalStepHarness.CompletionOf(turn).Result);
		Assert.Empty(turn.StepMessages);
		Assert.DoesNotContain(turn.ReplayState.Events, recorded => recorded is StepScheduledRecord or StepCompletedRecord);
		Assert.Equal([("TestWorkflow", WorkflowGlobalSteps.HASH)], harness.Counted);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheNextTurn_ReturnsTheStoredResultAndCountsNothing()
	{
		using GlobalStepHarness harness = new();
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			string value = await Call(context, "n").ConfigureAwait(true);
			await context.ScheduleStep<string>("A", null, value).ConfigureAwait(true);
			return value;
		});
		WorkflowCheckpointRequest first = await harness.StartAsync(definition);
		string stored = Assert.Single(GlobalStepHarness.ResultsOf(first)).Result;

		WorkflowCheckpointRequest second = await harness.DeliverAsync(first, definition, GlobalStepHarness.StepDone(1, "a"));

		Assert.Equal(stored, GlobalStepHarness.CompletionOf(second).Result);
		Assert.Null(second.ReplayState.NewEvents.OfType<TurnStartedRecord>().Single().GlobalResults);
		Assert.Single(harness.Counted);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheTurnThatStartsANewGeneration_StoresItsResultOnTheSeedsTurnRecord()
	{
		using GlobalStepHarness harness = new();
		ScriptedWorkflowDefinition definition = new(async (context, input) =>
		{
			string value = await Call(context, "n").ConfigureAwait(true);
			if (input is null)
			{
				context.ContinueAsNew("again");
				return value;
			}

			await context.ScheduleStep<string>("A", null, value).ConfigureAwait(true);
			return value;
		});

		WorkflowCheckpointRequest turn = await harness.StartAsync(definition);

		WorkflowReplayState seed = turn.NewExecution!.SeedState;
		Assert.Single(Assert.Single(seed.Events.OfType<TurnStartedRecord>()).GlobalResults!);
		Assert.Equal(2, harness.Counted.Count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheFirstTurnOfARunAgain_StoresItsResultOnItsOwnTurnRecord()
	{
		using GlobalStepHarness harness = new();
		ScriptedWorkflowDefinition definition = new(async (context, _) => await context.ScheduleStep<string>("A", null).ConfigureAwait(true));
		WorkflowCheckpointRequest finished = await harness.DeliverAsync(await harness.StartAsync(definition), definition, GlobalStepHarness.StepDone(0, "a"));

		// The code now makes a call after the step it is run again from.
		ScriptedWorkflowDefinition changed = new(async (context, _) =>
		{
			Task<string> step = context.ScheduleStep<string>("A", null);
			await Call(context, "n").ConfigureAwait(true);
			return await step.ConfigureAwait(true);
		});
		long picked = GlobalStepHarness.SequenceOfStep(finished, "A");

		WorkflowCheckpointRequest again = await harness.RerunAsync(finished, changed, picked);

		TurnStartedRecord turn = again.NewExecution!.SeedState.Events.OfType<TurnStartedRecord>().Last();
		Assert.Equal(1, Assert.Single(turn.GlobalResults!).TaskId);
		Assert.Single(harness.Counted);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ALateResult_LandsOnTheCurrentTurnsRecord_AndIsReturnedAfterwards()
	{
		using GlobalStepHarness harness = new();
		ScriptedWorkflowDefinition before = new(async (context, _) =>
		{
			await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			return "done";
		});
		WorkflowCheckpointRequest first = await harness.StartAsync(before);

		// The changed code makes a call in the part of the run that the first turn already ran.
		ScriptedWorkflowDefinition after = new(async (context, _) =>
		{
			Task<string> step = context.ScheduleStep<string>("A", null);
			string value = await Call(context, "n").ConfigureAwait(true);
			await step.ConfigureAwait(true);
			await context.ScheduleStep<string>("B", null).ConfigureAwait(true);
			return value;
		});

		WorkflowCheckpointRequest second = await harness.DeliverAsync(first, after, GlobalStepHarness.StepDone(0, "a"));

		List<TurnStartedRecord> turns = [.. second.ReplayState.Events.OfType<TurnStartedRecord>()];
		Assert.Null(turns[0].GlobalResults);
		string stored = Assert.Single(turns[1].GlobalResults!).Result;
		Assert.Single(harness.Counted);

		WorkflowCheckpointRequest third = await harness.DeliverAsync(second, after, GlobalStepHarness.StepDone(2, "b"));

		Assert.Equal(stored, GlobalStepHarness.CompletionOf(third).Result);
		Assert.Single(harness.Counted);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ADivergedTurn_StoresNoResult()
	{
		using GlobalStepHarness harness = new();
		ScriptedWorkflowDefinition before = new(async (context, _) =>
		{
			Task<string> first = context.ScheduleStep<string>("A", null);
			Task<string> second = context.ScheduleStep<string>("B", null);
			return await first.ConfigureAwait(true) + await second.ConfigureAwait(true);
		});
		WorkflowCheckpointRequest started = await harness.StartAsync(before);
		ScriptedWorkflowDefinition after = new(async (context, _) =>
		{
			Task<string> first = context.ScheduleStep<string>("A", null);
			Task<string> second = context.ScheduleStep<string>("Changed", null);
			await Call(context, "n").ConfigureAwait(true);
			return await first.ConfigureAwait(true) + await second.ConfigureAwait(true);
		});

		WorkflowCheckpointRequest turn = await harness.DeliverAsync(started, after, GlobalStepHarness.StepDone(0, "a"));

		Assert.Equal(WorkflowStatus.Failed, GlobalStepHarness.CompletionOf(turn).Status);
		Assert.All(turn.ReplayState.Events.OfType<TurnStartedRecord>(), record => Assert.Null(record.GlobalResults));
		Assert.Empty(harness.Counted);
	}

	private static Task<string> Call(WorkflowRunContext context, string name)
		=> context.ScheduleStep<string>(WorkflowGlobalSteps.HASH, null, name, null);
}

/// <summary>Drives a workflow through the real dispatcher, one turn at a time, keeping history as a store would.</summary>
internal sealed class GlobalStepHarness : IDisposable
{
	private const string INSTANCE_ID = "instance-1";
	private const string COUNTER = "workflow.engine.global_step.count";

	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);

	private readonly Meter _meter = new("GlobalStepHarness");
	private readonly MeterListener _listener = new();
	private readonly List<(string Workflow, string Step)> _counted = [];

	public GlobalStepHarness()
	{
		_listener.InstrumentPublished = (instrument, listener) =>
		{
			if (ReferenceEquals(instrument.Meter, _meter) && string.Equals(instrument.Name, COUNTER, StringComparison.Ordinal))
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		_listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
		{
			Dictionary<string, object?> read = new(tags.ToArray(), StringComparer.Ordinal);
			Assert.Equal(2, read.Count);
			lock (_counted)
			{
				for (long index = 0; index < value; index++)
				{
					_counted.Add(((string)read["workflow.name"]!, (string)read["workflow.step.name"]!));
				}
			}
		});
		_listener.Start();
	}

	/// <summary>Gets one entry for every global step result the counter has counted.</summary>
	public IReadOnlyList<(string Workflow, string Step)> Counted
	{
		get
		{
			lock (_counted)
			{
				return [.. _counted];
			}
		}
	}

	public static StepCompletedRecord StepDone(int taskId, string result)
		=> new() { EventId = -1, TaskScheduledId = taskId, Result = JsonPayloadSerializer.Default.Serialize(result) };

	public static StepFailedRecord StepFailed(int taskId) => new() { EventId = -1, TaskScheduledId = taskId, Reason = "boom" };

	/// <summary>Reads the history a checkpoint leaves behind, through the wire form a store keeps.</summary>
	public static IReadOnlyList<WorkflowEvent> HistoryOf(WorkflowCheckpointRequest request)
		=> [.. (request.NewExecution?.SeedState.Events ?? request.ReplayState.Events)
			.Select(static recorded => (WorkflowEvent)JsonPayloadSerializer.Default.Deserialize(JsonPayloadSerializer.Default.Serialize(recorded), typeof(WorkflowEvent))!)];

	/// <summary>Reads every global step result in the history a checkpoint leaves behind, in stored order.</summary>
	public static IReadOnlyList<GlobalStepResult> ResultsOf(WorkflowCheckpointRequest request)
		=> [.. HistoryOf(request).OfType<TurnStartedRecord>().SelectMany(static turn => turn.GlobalResults ?? [])];

	public static ExecutionCompletedRecord CompletionOf(WorkflowCheckpointRequest request)
		=> HistoryOf(request).OfType<ExecutionCompletedRecord>().Single();

	public static long SequenceOfStep(WorkflowCheckpointRequest request, string name)
	{
		int index = HistoryOf(request).ToList().FindIndex(recorded => recorded is StepScheduledRecord step && string.Equals(step.Name, name, StringComparison.Ordinal));
		Assert.True(index >= 0, "The history records no such step.");
		return index;
	}

	public Task<WorkflowCheckpointRequest> StartAsync(WorkflowDefinition definition)
	{
		WorkflowInstanceId instance = new() { InstanceId = INSTANCE_ID, ExecutionId = "exec-1" };
		return DispatchAsync(
			new WorkflowWorkItem
			{
				InstanceId = INSTANCE_ID,
				ReplayState = new WorkflowReplayState(),
				NewMessages = [new WorkflowMessage { Event = new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance }, Instance = instance }],
			},
			definition);
	}

	public Task<WorkflowCheckpointRequest> DeliverAsync(WorkflowCheckpointRequest previous, WorkflowDefinition definition, params WorkflowEvent[] events)
	{
		WorkflowInstanceId instance = new() { InstanceId = INSTANCE_ID, ExecutionId = ExecutionIdOf(previous) };
		return DispatchAsync(NextTurn(previous, [.. events.Select(delivered => new WorkflowMessage { Event = delivered, Instance = instance })]), definition);
	}

	/// <summary>Rewinds the execution. The checkpoint seeds a new one, which <see cref="ContinueAsync"/> then runs.</summary>
	public Task<WorkflowCheckpointRequest> RewindAsync(WorkflowCheckpointRequest previous, WorkflowDefinition definition)
		=> DispatchAsync(
			NextTurn(previous, new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "again" }, Instance = new WorkflowInstanceId { InstanceId = INSTANCE_ID } }),
			definition);

	/// <summary>Runs the turn a rewind queued for the execution it seeded.</summary>
	public Task<WorkflowCheckpointRequest> ContinueAsync(WorkflowCheckpointRequest rewound, WorkflowDefinition definition)
		=> DispatchAsync(NextTurn(rewound, [.. rewound.WorkflowMessages]), definition);

	public Task<WorkflowCheckpointRequest> RerunAsync(WorkflowCheckpointRequest finished, WorkflowDefinition definition, long sequenceNumber)
		=> DispatchAsync(
			NextTurn(finished, new WorkflowMessage
			{
				Event = new ExecutionRerunRecord { EventId = -1, FromSequenceNumber = sequenceNumber, ExpectedExecutionId = ExecutionIdOf(finished), Reason = "again" },
				Instance = new WorkflowInstanceId { InstanceId = INSTANCE_ID },
			}),
			definition);

	public void Dispose()
	{
		_listener.Dispose();
		_meter.Dispose();
	}

	private static string ExecutionIdOf(WorkflowCheckpointRequest request)
		=> HistoryOf(request).OfType<ExecutionStartedRecord>().Single().Instance!.ExecutionId!;

	private static WorkflowWorkItem NextTurn(WorkflowCheckpointRequest previous, params WorkflowMessage[] messages)
		=> new()
		{
			InstanceId = INSTANCE_ID,
			ReplayState = new WorkflowReplayState(HistoryOf(previous)),
			NewMessages = [.. messages],
		};

	private async Task<WorkflowCheckpointRequest> DispatchAsync(WorkflowWorkItem workItem, WorkflowDefinition definition)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		RegisteredInstanceCatalog<WorkflowDefinition> catalog = new();
		catalog.Add(new InstanceFactory<WorkflowDefinition>("TestWorkflow", version: null, _ => definition));
		TaskCompletionSource<WorkflowCheckpointRequest> checkpointed = new();
		int served = 0;

		using WorkflowDispatcher dispatcher = new(
			"dispatcher",
			(_, _) => Task.FromResult(Interlocked.Exchange(ref served, 1) == 0 ? workItem : null),
			request =>
			{
				checkpointed.TrySetResult(request);
				return Task.CompletedTask;
			},
			catalog)
		{
			Meter = _meter,
		};

		await dispatcher.StartAsync(cancellationToken).ConfigureAwait(true);
		WorkflowCheckpointRequest result = await checkpointed.Task.WaitAsync(_assertionTimeout, cancellationToken).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, cancellationToken).ConfigureAwait(true);
		return result;
	}
}

/// <summary>A workflow whose body is the given function.</summary>
internal sealed class ScriptedWorkflowDefinition(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
{
	public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
}
