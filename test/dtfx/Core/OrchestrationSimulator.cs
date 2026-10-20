// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Command;
using DurableTask.Core.History;

namespace GoldBull.DTFx.Core;

/// <summary>
/// Drives a Durable Task orchestration the way the engine does, one turn at a time: every turn builds a fresh orchestration, replays the whole recorded history as past events and then delivers the new
/// events (the start, an activity result, a fired timer), so a test sees exactly which code runs while replaying.
/// </summary>
internal sealed class OrchestrationSimulator(Func<TaskOrchestration> orchestrationFactory)
{
	private const int MAX_TURNS = 500;

	/// <summary>
	/// Runs an orchestration from its start until it completes, fails or continues as new.
	/// </summary>
	/// <param name="name">The orchestration name.</param>
	/// <param name="version">The orchestration version.</param>
	/// <param name="input">The serialized orchestration input.</param>
	/// <param name="startedAt">The time the first turn sees as the current time.</param>
	/// <param name="activityHandler">Answers each scheduled activity: the serialized result, or throws to fail the activity with the exception message.</param>
	/// <returns>What happened.</returns>
	public SimulationResult Run(string name, string version, string input, DateTime startedAt, Func<ActivityCall, string> activityHandler)
	{
		ArgumentNullException.ThrowIfNull(activityHandler);

		List<HistoryEvent> history = [];
		List<ActivityCall> calls = [];
		List<DateTime> timers = [];
		DateTime now = startedAt;
		List<HistoryEvent> pending =
		[
			new OrchestratorStartedEvent(-1) { Timestamp = now },
			new ExecutionStartedEvent(-1, input)
			{
				Name = name,
				Version = version,
				OrchestrationInstance = new OrchestrationInstance { InstanceId = "instance-1", ExecutionId = "execution-1" },
			},
		];

		for (int turn = 1; turn <= MAX_TURNS; turn++)
		{
			OrchestrationRuntimeState state = new([.. history]);
			foreach (HistoryEvent pendingEvent in pending)
			{
				state.AddEvent(pendingEvent);
			}

			TaskOrchestrationExecutor executor = new(state, orchestrationFactory(), BehaviorOnContinueAsNew.Carryover, ErrorPropagationMode.UseFailureDetails);
			OrchestratorExecutionResult result = executor.Execute();
			history.AddRange(pending);
			history.Add(new OrchestratorCompletedEvent(-1));

			OrchestrationCompleteOrchestratorAction? completion = result.Actions.OfType<OrchestrationCompleteOrchestratorAction>().SingleOrDefault();
			if (completion is not null)
			{
				return new SimulationResult(completion.OrchestrationStatus, completion.Result, completion.FailureDetails?.ErrorMessage, turn, calls, timers);
			}

			List<HistoryEvent> results = [];
			foreach (OrchestratorAction action in result.Actions)
			{
				switch (action)
				{
					case ScheduleTaskOrchestratorAction task:
						ActivityCall call = new(task.Name!, task.Version!, task.Input!);
						calls.Add(call);
						history.Add(new TaskScheduledEvent(task.Id, task.Name!, task.Version, task.Input));
						try
						{
							results.Add(new TaskCompletedEvent(-1, task.Id, activityHandler(call)));
						}
						catch (InvalidOperationException ex)
						{
							results.Add(new TaskFailedEvent(-1, task.Id, ex.Message, ex.ToString(), new FailureDetails(ex)));
						}

						break;
					case CreateTimerOrchestratorAction timer:
						timers.Add(timer.FireAt);
						history.Add(new TimerCreatedEvent(timer.Id) { FireAt = timer.FireAt });
						now = timer.FireAt > now ? timer.FireAt : now;
						results.Add(new TimerFiredEvent(-1) { TimerId = timer.Id, FireAt = timer.FireAt });
						break;
					default:
						throw new NotSupportedException($"The simulator does not handle the action {action.GetType().Name}.");
				}
			}

			pending = [new OrchestratorStartedEvent(-1) { Timestamp = now }, .. results];
		}

		throw new TimeoutException($"The orchestration did not finish within {MAX_TURNS} turns.");
	}

	/// <summary>
	/// One activity the orchestration scheduled.
	/// </summary>
	/// <param name="Name">The activity name.</param>
	/// <param name="Version">The activity version.</param>
	/// <param name="Input">The serialized arguments, a JSON array.</param>
	internal sealed record ActivityCall(string Name, string Version, string Input)
	{
		/// <summary>Gets the first argument as a time.</summary>
		public DateTime FirstArgumentAsTime => Newtonsoft.Json.Linq.JArray.Parse(Input)[0].Value<DateTime>();
	}

	/// <summary>
	/// How a run ended.
	/// </summary>
	/// <param name="Status">The final status of the last turn.</param>
	/// <param name="Result">The serialized result, or the serialized new input when the orchestration continued as new.</param>
	/// <param name="FailureMessage">The message of the failure, when it failed.</param>
	/// <param name="Turns">How many turns the engine ran.</param>
	/// <param name="Calls">Every activity the orchestration scheduled, in order.</param>
	/// <param name="Timers">The fire time of every timer it created, in order.</param>
	internal sealed record SimulationResult(OrchestrationStatus Status, string? Result, string? FailureMessage, int Turns, IReadOnlyList<ActivityCall> Calls, IReadOnlyList<DateTime> Timers);
}
