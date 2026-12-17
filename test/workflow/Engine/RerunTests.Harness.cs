// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class RerunTests
{
	private static ScriptedWorkflowDefinition Sequence() => new(async (context, _) =>
	{
		string a = await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
		string b = await context.ScheduleStep<string>("B", null, a).ConfigureAwait(true);
		string c = await context.ScheduleStep<string>("C", null, b).ConfigureAwait(true);
		return a + b + c;
	});

	private static async Task<WorkflowCheckpointRequest> RunSequenceAsync(ScriptedWorkflowDefinition definition, bool isHidden = false)
	{
		WorkflowCheckpointRequest turn = await StartAsync(definition, isHidden: isHidden).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, StepDone(0, "a1")).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, StepDone(1, "b1")).ConfigureAwait(true);
		return await DeliverAsync(turn, definition, StepDone(2, "c1")).ConfigureAwait(true);
	}

	private static StepCompletedRecord StepDone(int taskId, string result)
		=> new() { EventId = -1, TaskScheduledId = taskId, Result = JsonPayloadSerializer.Default.Serialize(result) };

	private static StepFailedRecord StepFailed(int taskId) => new() { EventId = -1, TaskScheduledId = taskId, Reason = "boom" };

	private static ApprovalResolvedRecord Decided(int taskId, string approvalId)
		=> new() { EventId = -1, TaskScheduledId = taskId, ApprovalId = approvalId, Decision = ApprovalDecision.Approve };

	private static Task<WorkflowCheckpointRequest> StartAsync(WorkflowDefinition definition, TimeProvider? timeProvider = null, bool isHidden = false)
	{
		WorkflowInstanceId instance = new() { InstanceId = INSTANCE_ID, ExecutionId = "exec-1" };
		return DispatchAsync(
			new WorkflowWorkItem
			{
				InstanceId = INSTANCE_ID,
				ReplayState = new WorkflowReplayState(),
				NewMessages = [new WorkflowMessage { Event = new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance, IsHidden = isHidden }, Instance = instance }],
			},
			definition,
			timeProvider);
	}

	private static Task<WorkflowCheckpointRequest> DeliverAsync(WorkflowCheckpointRequest previous, WorkflowDefinition definition, params WorkflowEvent[] events)
	{
		WorkflowInstanceId instance = new() { InstanceId = INSTANCE_ID, ExecutionId = ExecutionIdOf(previous) };
		return DispatchAsync(NextTurn(previous, [.. events.Select(delivered => new WorkflowMessage { Event = delivered, Instance = instance })]), definition);
	}

	private static Task<WorkflowCheckpointRequest> RerunAsync(
		WorkflowCheckpointRequest finished,
		WorkflowDefinition definition,
		long sequenceNumber,
		WorkflowEvent? claimedWith = null,
		TimeProvider? timeProvider = null,
		ILogger? logger = null)
	{
		string executionId = ExecutionIdOf(finished);
		List<WorkflowMessage> messages =
		[
			new WorkflowMessage
			{
				Event = new ExecutionRerunRecord { EventId = -1, FromSequenceNumber = sequenceNumber, ExpectedExecutionId = executionId, Reason = "again" },
				Instance = new WorkflowInstanceId { InstanceId = INSTANCE_ID },
			},
		];
		if (claimedWith is not null)
		{
			messages.Add(new WorkflowMessage { Event = claimedWith, Instance = new WorkflowInstanceId { InstanceId = INSTANCE_ID, ExecutionId = executionId } });
		}

		return DispatchAsync(NextTurn(finished, [.. messages]), definition, timeProvider, logger);
	}

	private static WorkflowWorkItem NextTurn(WorkflowCheckpointRequest previous, params WorkflowMessage[] messages)
		=> new()
		{
			InstanceId = INSTANCE_ID,
			ReplayState = new WorkflowReplayState(HistoryOf(previous)),
			NewMessages = [.. messages],
		};

	private static async Task<WorkflowCheckpointRequest> DispatchAsync(WorkflowWorkItem workItem, WorkflowDefinition definition, TimeProvider? timeProvider = null, ILogger? logger = null)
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
			TimeProvider = timeProvider ?? TimeProvider.System,
			Logger = logger ?? new CapturingLogger(),
		};

		await dispatcher.StartAsync(cancellationToken).ConfigureAwait(true);
		WorkflowCheckpointRequest result = await checkpointed.Task.WaitAsync(_assertionTimeout, cancellationToken).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, cancellationToken).ConfigureAwait(true);
		return result;
	}

	private static IReadOnlyList<WorkflowEvent> HistoryOf(WorkflowCheckpointRequest request)
		=> request.NewExecution?.SeedState.Events ?? request.ReplayState.Events;

	private static string ExecutionIdOf(WorkflowCheckpointRequest request)
		=> HistoryOf(request).OfType<ExecutionStartedRecord>().Single().Instance!.ExecutionId!;

	private static ExecutionCompletedRecord CompletionOf(WorkflowCheckpointRequest request)
		=> HistoryOf(request).OfType<ExecutionCompletedRecord>().Single();

	private static IEnumerable<string> StepNames(WorkflowCheckpointRequest request)
		=> request.StepMessages.Select(static message => Assert.IsType<StepScheduledRecord>(message.Event).Name);

	private static long SequenceOf(WorkflowCheckpointRequest request, Func<WorkflowEvent, bool> match)
	{
		List<WorkflowEvent> history = [.. HistoryOf(request)];
		int index = history.FindIndex(recorded => match(recorded));
		Assert.True(index >= 0, "The history records no such event.");
		return index;
	}

	private static long SequenceOfStep(WorkflowCheckpointRequest request, string name)
		=> SequenceOf(request, recorded => recorded is StepScheduledRecord step && string.Equals(step.Name, name, StringComparison.Ordinal));

	private static void AssertRefused(WorkflowCheckpointRequest request, CapturingLogger logger, WorkflowRerunRefusal refusal)
	{
		Assert.Null(request.NewExecution);
		Assert.Empty(request.StepMessages);
		Assert.Empty(request.TimerMessages);
		Assert.Empty(request.WorkflowMessages);
		Assert.Contains(logger.Messages(1211), message => message.Contains($": {refusal}.", StringComparison.Ordinal));
	}

	private sealed class ScriptedWorkflowDefinition(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
	}

	private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => now;
	}

	private sealed class CapturingLogger : ILogger
	{
		private readonly List<(int EventId, string Message)> _entries = [];

		public IReadOnlyList<string> Messages(int eventId)
		{
			lock (_entries)
			{
				return [.. _entries.Where(entry => entry.EventId == eventId).Select(entry => entry.Message)];
			}
		}

		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			ArgumentNullException.ThrowIfNull(formatter);
			lock (_entries)
			{
				_entries.Add((eventId.Id, formatter(state, exception)));
			}
		}
	}
}
