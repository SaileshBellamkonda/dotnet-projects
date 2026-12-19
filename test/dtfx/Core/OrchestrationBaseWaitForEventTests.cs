// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Command;
using DurableTask.Core.History;

namespace GoldBull.DTFx.Core;

/// <summary>
/// Tests of the external-event wait of <see cref="OrchestrationBase{TInput, TResult, TEvent, TStatus}"/>, run turn by turn on the engine's
/// executor. Every finished run is replayed from its history in a fresh executor and must end the same way.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OrchestrationBaseWaitForEventTests
{
	private static readonly DateTime _startedAt = new(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
	private static readonly TypelessJsonDataConverter _converter = new();

	[Fact]
	public void AnEventBeforeTheTimeout_EndsTheWaitWithItsPayload()
	{
		(string result, int timers) = Run<OneWait>([], [Raised("go", "yes")]);

		Assert.Equal("True:\"yes\"", result);
		Assert.Equal(1, timers);
	}

	[Fact]
	public void ATimeoutBeforeTheEvent_EndsTheWaitWithoutAPayload()
	{
		(string result, _) = Run<OneWait>([], [Fired()]);

		Assert.Equal("False:", result);
	}

	[Fact]
	public void AnEventThatArrivedBeforeTheWait_IsReturnedAtOnce()
	{
		// The event arrives while the body still waits for its own pause; the one timer is that pause.
		(string result, int timers) = Run<PauseThenWait>([Raised("go", "early")], [Fired()]);

		Assert.Equal("True:\"early\"", result);
		Assert.Equal(1, timers);
	}

	[Fact]
	public void TwoNames_DoNotMix()
	{
		(string result, _) = Run<TwoWaits>([], [Raised("second", "b")], [Raised("first", "a")]);

		Assert.Equal("a,b", result);
	}

	[Fact]
	public void AnEventAfterATimeout_GoesToTheNextWait()
	{
		(string result, _) = Run<TimeoutThenWait>([], [Fired()], [Raised("go", "late")]);

		Assert.Equal("False,late", result);
	}

	[Fact]
	public void ATypedWait_ReadsAnObjectPayload()
	{
		(string result, _) = Run<TypedWait>([], [new EventRaisedEvent(-1, _converter.Serialize(new Answer("Ada", 3))) { Name = "go" }]);

		Assert.Equal("Ada:3", result);
	}

	[Fact]
	public void ATypedWait_ThatTimesOut_HasNoValue()
	{
		(string result, _) = Run<TypedWait>([], [Fired()]);

		Assert.Equal("none", result);
	}

	[Fact]
	public async Task AWaitOutsideARun_IsRefused()
	{
		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(() => new OneWait().WaitOutsideARunAsync()).ConfigureAwait(true);

		Assert.Contains("while the orchestration runs", refused.Message, StringComparison.Ordinal);
	}

	private static EventRaisedEvent Raised(string name, string payload) => new(-1, _converter.Serialize(payload)) { Name = name };

	// The executor matches a fired timer to the pending one by its id, which the driver fills in.
	private static TimerFiredEvent Fired() => new(-1) { TimerId = -1 };

	// Runs one turn for each set of events; the first set arrives together with the start of the instance.
	private static (string Result, int Timers) Run<TOrchestration>(params HistoryEvent[][] turns)
		where TOrchestration : TaskOrchestration, new()
	{
		List<HistoryEvent> history = [];
		List<CreateTimerOrchestratorAction> timers = [];
		OrchestrationCompleteOrchestratorAction? completion = null;

		for (int turn = 0; turn < turns.Length; turn++)
		{
			List<HistoryEvent> pending = [new OrchestratorStartedEvent(-1) { Timestamp = _startedAt.AddMinutes(turn) }];
			if (turn == 0)
			{
				pending.Add(new ExecutionStartedEvent(-1, _converter.Serialize(new WaitInput()))
				{
					OrchestrationInstance = new OrchestrationInstance { InstanceId = "instance-1", ExecutionId = "execution-1" },
				});
			}

			foreach (HistoryEvent arriving in turns[turn])
			{
				if (arriving is TimerFiredEvent fired)
				{
					fired.TimerId = timers[^1].Id;
					fired.FireAt = timers[^1].FireAt;
				}

				pending.Add(arriving);
			}

			OrchestratorExecutionResult result = Execute<TOrchestration>(history, pending);
			history.AddRange(pending);
			history.Add(new OrchestratorCompletedEvent(-1));
			foreach (CreateTimerOrchestratorAction timer in result.Actions.OfType<CreateTimerOrchestratorAction>())
			{
				timers.Add(timer);
				history.Add(new TimerCreatedEvent(timer.Id) { FireAt = timer.FireAt });
			}

			completion = result.Actions.OfType<OrchestrationCompleteOrchestratorAction>().SingleOrDefault();
		}

		Assert.NotNull(completion);
		Assert.Equal(OrchestrationStatus.Completed, completion.OrchestrationStatus);

		OrchestrationCompleteOrchestratorAction replayed = Assert.Single(Execute<TOrchestration>(history, []).Actions.OfType<OrchestrationCompleteOrchestratorAction>());
		Assert.Equal(completion.Result, replayed.Result);

		return (_converter.Deserialize<WaitResult>(completion.Result).Text, timers.Count);
	}

	private static OrchestratorExecutionResult Execute<TOrchestration>(List<HistoryEvent> past, List<HistoryEvent> pending)
		where TOrchestration : TaskOrchestration, new()
	{
		OrchestrationRuntimeState state = new([.. past]);
		foreach (HistoryEvent arriving in pending)
		{
			state.AddEvent(arriving);
		}

		return new TaskOrchestrationExecutor(state, new TOrchestration(), BehaviorOnContinueAsNew.Carryover, ErrorPropagationMode.UseFailureDetails).Execute();
	}

	private sealed record WaitInput : BaseInput;

	private sealed record WaitResult(string Text) : BaseResult;

	private sealed record Answer(string Name, int Count);

	private sealed class OneWait : OrchestrationBase<WaitInput, WaitResult>
	{
		public Task<ExternalEventWait> WaitOutsideARunAsync() => WaitForExternalEventAsync("go", TimeSpan.FromMinutes(5));

		protected override async Task<WaitResult> ExecuteAsync(EOrchestrationContext context, WaitInput input)
		{
			ExternalEventWait wait = await WaitForExternalEventAsync("go", TimeSpan.FromMinutes(5)).ConfigureAwait(true);

			return new WaitResult($"{wait.Received}:{wait.Payload}");
		}
	}

	private sealed class PauseThenWait : OrchestrationBase<WaitInput, WaitResult>
	{
		protected override async Task<WaitResult> ExecuteAsync(EOrchestrationContext context, WaitInput input)
		{
			_ = await context.CreateTimer(context.CurrentUtcDateTime.AddMinutes(1), true).ConfigureAwait(true);
			ExternalEventWait wait = await WaitForExternalEventAsync("go", TimeSpan.FromMinutes(5)).ConfigureAwait(true);

			return new WaitResult($"{wait.Received}:{wait.Payload}");
		}
	}

	private sealed class TwoWaits : OrchestrationBase<WaitInput, WaitResult>
	{
		protected override async Task<WaitResult> ExecuteAsync(EOrchestrationContext context, WaitInput input)
		{
			ExternalEventWait<string> first = await WaitForExternalEventAsync<string>("first", TimeSpan.FromMinutes(5)).ConfigureAwait(true);
			ExternalEventWait<string> second = await WaitForExternalEventAsync<string>("second", TimeSpan.FromMinutes(5)).ConfigureAwait(true);

			return new WaitResult($"{first.Value},{second.Value}");
		}
	}

	private sealed class TimeoutThenWait : OrchestrationBase<WaitInput, WaitResult>
	{
		protected override async Task<WaitResult> ExecuteAsync(EOrchestrationContext context, WaitInput input)
		{
			ExternalEventWait first = await WaitForExternalEventAsync("go", TimeSpan.FromMinutes(5)).ConfigureAwait(true);
			ExternalEventWait<string> second = await WaitForExternalEventAsync<string>("go", TimeSpan.FromMinutes(5)).ConfigureAwait(true);

			return new WaitResult($"{first.Received},{second.Value}");
		}
	}

	private sealed class TypedWait : OrchestrationBase<WaitInput, WaitResult>
	{
		protected override async Task<WaitResult> ExecuteAsync(EOrchestrationContext context, WaitInput input)
		{
			ExternalEventWait<Answer> wait = await WaitForExternalEventAsync<Answer>("go", TimeSpan.FromMinutes(5)).ConfigureAwait(true);

			return new WaitResult(wait.Value is { } answer ? $"{answer.Name}:{answer.Count}" : "none");
		}
	}
}
