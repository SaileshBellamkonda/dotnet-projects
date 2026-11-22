// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Harness;

/// <summary>
/// Runs the NetTiller workflows against fake steps by driving <see cref="WorkflowReplayExecutor"/> turn by turn,
/// on an in-process virtual clock — no real engine, no real time.
/// </summary>
/// <remarks>
/// <para>
/// The equivalent harness of the Durable Task layer (<c>NetTillerOrchestrationHarness</c>) ran the workflows on a real, in-process Durable Task
/// engine (an "extended session" worker over an in-memory store) and proved determinism by replaying each
/// finished history offline afterward, against a second, independent executor. This engine has no in-memory store and no
/// hosted worker to stand one up for a test — but every turn here already <em>is</em> a fresh
/// <see cref="WorkflowReplayExecutor"/> replaying the instance's full history from scratch, so the determinism
/// proof that harness needed a second pass for is now inherent to every single turn: a body that decided differently on
/// its Nth replay would throw <see cref="NonDeterministicWorkflowException"/> (surfaced here as a
/// <see cref="WorkflowStatus.Failed"/> completion) well before this harness ever got a result to compare.
/// </para>
/// <para>
/// Timers do not consume real time: creating one jumps the harness's own virtual clock straight to
/// <see cref="Command.CreateTimerAction.FireAt"/> and fires it in the same dispatch pass, so a workflow with
/// minutes of backoff between steps still runs in milliseconds of wall-clock time.
/// </para>
/// <para>
/// A sub-workflow is run recursively, to its own completion (following its own continue-as-new chain, if any),
/// on the same fleet and step registrations as its parent, before the parent's turn loop resumes.
/// </para>
/// </remarks>
internal sealed class NetTillerWorkflowHarness
{
	private readonly IServiceProvider _provider;
	private readonly IPayloadSerializer _serializer;
	private readonly IReadOnlyDictionary<(string Name, string Version), Func<IServiceProvider, WorkflowDefinition>> _workflowFactories;
	private readonly IReadOnlyDictionary<(string Name, string Version), Func<IServiceProvider, StepDefinition>> _stepFactories;
	private readonly ConcurrentDictionary<string, IReadOnlyList<WorkflowEvent>> _histories = new(StringComparer.Ordinal);
	private readonly ConcurrentDictionary<string, List<HarnessExecutionInfo>> _executionsByInstanceId = new(StringComparer.Ordinal);
	private readonly HarnessOptions _options;

	private NetTillerWorkflowHarness(
		IServiceProvider provider,
		IReadOnlyDictionary<(string Name, string Version), Func<IServiceProvider, WorkflowDefinition>> workflowFactories,
		IReadOnlyDictionary<(string Name, string Version), Func<IServiceProvider, StepDefinition>> stepFactories,
		FakeFleet fleet,
		HarnessOptions options)
	{
		_provider = provider;
		_serializer = provider.GetRequiredService<IPayloadSerializer>();
		_workflowFactories = workflowFactories;
		_stepFactories = stepFactories;
		Fleet = fleet;
		_options = options;
	}

	/// <summary>Gets the fake devices and the call log.</summary>
	public FakeFleet Fleet { get; }

	/// <summary>
	/// Builds a harness with its fake steps registered.
	/// </summary>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The harness, ready to run workflows.</returns>
	public static NetTillerWorkflowHarness Start(HarnessOptions? options = null)
	{
		options ??= new HarnessOptions();
		FakeFleet fleet = new();
		ServiceCollection services = new();

		// The same serializer the real worker applies to every payload: the container's, else the engine's JSON default.
		services.TryAddSingleton<IPayloadSerializer>(JsonPayloadSerializer.Default);

		List<string?> domains = [null, .. options.Domains];
		foreach (string? domain in domains)
		{
			FakeNetTillerSteps steps = new(fleet, domain ?? "default");
			if (domain is null)
			{
				services.AddSingleton<INetTillerCommandSteps>(steps);
				services.AddSingleton<INetTillerConfigSteps>(steps);
			}
			else
			{
				services.AddKeyedSingleton<INetTillerCommandSteps>(domain, steps);
				services.AddKeyedSingleton<INetTillerConfigSteps>(domain, steps);
			}
		}

		RecordingWorkflowWorkerBuilder builder = new(services);
		if (options.WorkflowTypes is null)
		{
			builder.AddNetTillerWorkflows();
		}
		else
		{
			foreach (Type workflowType in options.WorkflowTypes)
			{
				builder.AddAnnotatedWorkflowsFrom(workflowType);
			}
		}

		foreach (string? domain in domains)
		{
			builder.AddAnnotatedStepsFromInterface<INetTillerCommandSteps>(domain);
			builder.AddAnnotatedStepsFromInterface<INetTillerConfigSteps>(domain);
		}

		ServiceProvider provider = services.BuildServiceProvider();
		return new NetTillerWorkflowHarness(provider, builder.Workflows, builder.Steps, fleet, options);
	}

	/// <summary>
	/// Starts a workflow instance and runs it — and every continue-as-new generation and sub-workflow it creates —
	/// to a final status.
	/// </summary>
	/// <typeparam name="TOutput">The result type.</typeparam>
	/// <param name="name">The workflow name.</param>
	/// <param name="version">The workflow version.</param>
	/// <param name="input">The input, serialized the same way <see cref="WorkflowBase{TInput, TResult}"/> would.</param>
	/// <param name="cancellationToken">A token that cancels the run.</param>
	/// <returns>The run; check <see cref="HarnessRun{TOutput}.Status"/> when a failure is expected.</returns>
	public async Task<HarnessRun<TOutput>> RunAsync<TOutput>(string name, string version, object? input, CancellationToken cancellationToken)
		where TOutput : class
	{
		string? serializedInput = _serializer.Serialize(input);
		string instanceId = Guid.NewGuid().ToString("N");

		HarnessExecutionResult result = await RunInstanceAsync(name, version, serializedInput, instanceId, cancellationToken).ConfigureAwait(false);

		TOutput? output = result.Status == WorkflowStatus.Completed && result.Result is not null
			? (TOutput)_serializer.Deserialize(result.Result, typeof(TOutput))!
			: null;

		return new HarnessRun<TOutput>(result.Instance!, result.Status, result.Result, output, result.FailureDetails);
	}

	/// <summary>Gets the recorded history of one execution.</summary>
	/// <param name="instance">The instance, including its execution id.</param>
	/// <returns>The history events, in the order the harness recorded them.</returns>
	/// <remarks>Does not include a terminal record for the execution's own completion — nothing this harness does replays past it, so none is synthesized.</remarks>
	public IReadOnlyList<WorkflowEvent> GetHistory(WorkflowInstanceId instance)
	{
		ArgumentNullException.ThrowIfNull(instance);
		string executionId = instance.ExecutionId ?? throw new ArgumentException("The instance must carry an execution id.", nameof(instance));
		return _histories.TryGetValue(executionId, out IReadOnlyList<WorkflowEvent>? history)
			? history
			: throw new InvalidOperationException($"No history was recorded for execution '{executionId}'.");
	}

	/// <summary>Lists every execution generation of one instance (a continue-as-new chain has several), oldest first.</summary>
	/// <param name="instanceId">The instance id.</param>
	/// <returns>The identity and final status of each execution generation.</returns>
	public IReadOnlyList<HarnessExecutionInfo> GetExecutions(string instanceId)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		return _executionsByInstanceId.TryGetValue(instanceId, out List<HarnessExecutionInfo>? executions)
			? [.. executions]
			: throw new InvalidOperationException($"No executions were recorded for instance '{instanceId}'.");
	}

	/// <summary>Runs one workflow instance to completion, following its continue-as-new chain.</summary>
	private async Task<HarnessExecutionResult> RunInstanceAsync(string name, string version, string? input, string instanceId, CancellationToken cancellationToken)
	{
		string currentVersion = version;
		string? currentInput = input;
		IReadOnlyList<WorkflowEvent> carryover = [];

		while (true)
		{
			WorkflowInstanceId instance = new() { InstanceId = instanceId, ExecutionId = Guid.NewGuid().ToString("N") };
			HarnessExecutionResult generation = await RunGenerationAsync(name, currentVersion, currentInput, instance, carryover, cancellationToken).ConfigureAwait(false);

			if (generation.Status != WorkflowStatus.ContinuedAsNew)
			{
				return generation with { Instance = instance };
			}

			currentInput = generation.Result;
			currentVersion = generation.NewVersion ?? currentVersion;
			carryover = generation.CarryoverEvents;
		}
	}

	/// <summary>Runs one execution generation to a terminal <see cref="CompleteWorkflowAction"/>, turn by turn.</summary>
	private async Task<HarnessExecutionResult> RunGenerationAsync(
		string name,
		string version,
		string? input,
		WorkflowInstanceId instance,
		IReadOnlyList<WorkflowEvent> carryoverEvents,
		CancellationToken cancellationToken)
	{
		if (!_workflowFactories.TryGetValue((name, version), out Func<IServiceProvider, WorkflowDefinition>? factory))
		{
			throw new InvalidOperationException($"No workflow is registered for name '{name}' version '{version}'.");
		}

		WorkflowDefinition definition = factory(_provider);
		DateTime virtualClock = DateTime.UtcNow;
		List<WorkflowEvent> pastEvents = [];
		List<WorkflowEvent> pendingNewEvents =
		[
			new TurnStartedRecord { EventId = -1, Timestamp = virtualClock },
			new ExecutionStartedRecord { EventId = -1, Timestamp = virtualClock, Instance = instance, Name = name, Version = version, Input = input },
			.. carryoverEvents,
		];
		int nextCompletionEventId = 0;

		for (int turn = 0; turn < _options.MaxTurnsPerGeneration; turn++)
		{
			cancellationToken.ThrowIfCancellationRequested();

			WorkflowReplayState state = new(pastEvents);
			foreach (WorkflowEvent newEvent in pendingNewEvents)
			{
				state.AddEvent(newEvent);
			}

			IReadOnlyList<WorkflowAction> actions = new WorkflowReplayExecutor(state, definition, _serializer).Execute();
			pastEvents = [.. state.Events];

			// Recorded up front, synchronously and in action order, before anything is dispatched: a "created/scheduled"
			// record's EventId must equal its action's Id regardless of how long the dispatch beneath it takes, and
			// nothing below needs to await to produce these.
			CompleteWorkflowAction? completion = null;
			List<WorkflowEvent> timerFirings = [];
			List<Task<WorkflowEvent>> dispatches = [];
			DateTime latestFireAt = virtualClock;

			foreach (WorkflowAction action in actions)
			{
				switch (action)
				{
					case ScheduleStepAction schedule:
						pastEvents.Add(new StepScheduledRecord
						{
							EventId = schedule.Id,
							Timestamp = virtualClock,
							Name = schedule.Name,
							Version = schedule.Version,
							Input = schedule.Input,
							Tags = schedule.Tags,
							AttemptTimeout = schedule.AttemptTimeout,
						});

						// Task.Run, not a plain call: a fake step can block its own thread synchronously (a Barrier
						// rendezvous with its wave-mates, most notably) before it ever reaches a genuine await point,
						// so cooperative async interleaving alone cannot run a wave's dispatches concurrently — they
						// need real, independent threads, the same way independent worker processes would in production.
						int stepEventId = nextCompletionEventId++;
						dispatches.Add(Task.Run(() => DispatchStepAsync(schedule, instance, virtualClock, stepEventId, cancellationToken), cancellationToken));
						break;

					case CreateTimerAction timer:
						pastEvents.Add(new TimerCreatedRecord
						{
							EventId = timer.Id,
							Timestamp = virtualClock,
							FireAt = timer.FireAt,
							EventName = timer.EventName,
							IsExecutionDeadline = timer.IsExecutionDeadline,
						});

						if (timer.FireAt > latestFireAt)
						{
							latestFireAt = timer.FireAt;
						}

						timerFirings.Add(new TimerFiredRecord { EventId = nextCompletionEventId++, Timestamp = timer.FireAt, TimerId = timer.Id, FireAt = timer.FireAt });
						break;

					case CreateSubWorkflowAction subWorkflow:
						pastEvents.Add(new SubWorkflowCreatedRecord
						{
							EventId = subWorkflow.Id,
							Timestamp = virtualClock,
							InstanceId = subWorkflow.InstanceId,
							Name = subWorkflow.Name,
							Version = subWorkflow.Version,
							Input = subWorkflow.Input,
							Tags = subWorkflow.Tags,
						});

						// Task.Run for the same reason as the step case above: a device's fake step deep inside the
						// sub-workflow's own turn loop can block its thread synchronously, and a fleet's whole wave of
						// children must still run concurrently.
						int subWorkflowEventId = nextCompletionEventId++;
						dispatches.Add(Task.Run(() => DispatchSubWorkflowAsync(subWorkflow, subWorkflowEventId, virtualClock, cancellationToken), cancellationToken));
						break;

					case CompleteWorkflowAction complete:
						completion = complete;
						break;

					default:
						throw new NotSupportedException(
							$"The NetTiller workflow harness has no dispatch for '{action.GetType().Name}' — none of the NetTiller workflows are expected to use it.");
				}
			}

			if (completion is not null)
			{
				_histories[instance.ExecutionId!] = pastEvents;
				lock (_executionsByInstanceId)
				{
					_executionsByInstanceId.GetOrAdd(instance.InstanceId, static _ => []).Add(new HarnessExecutionInfo(instance, completion.Status));
				}

				return new HarnessExecutionResult(null, completion.Status, completion.Result, completion.FailureDetails, completion.NewVersion, [.. completion.CarryoverEvents]);
			}

			// Every step and sub-workflow this turn scheduled runs concurrently, exactly like Task.WhenAll fan-out
			// over the real engine — required for a fleet workflow's per-device concurrency to actually overlap,
			// which is what MaxInFlight-style assertions observe.
			WorkflowEvent[] dispatchedEvents = await Task.WhenAll(dispatches).ConfigureAwait(false);
			virtualClock = latestFireAt;

			pendingNewEvents = [new TurnStartedRecord { EventId = -1, Timestamp = virtualClock }, .. timerFirings, .. dispatchedEvents];
		}

		throw new TimeoutException($"The workflow '{name}' did not reach a terminal status within {_options.MaxTurnsPerGeneration} turns.");
	}

	/// <summary>Runs a fake step synchronously and translates its outcome into the completion/failure event the next turn replays.</summary>
	private async Task<WorkflowEvent> DispatchStepAsync(ScheduleStepAction schedule, WorkflowInstanceId instance, DateTime timestamp, int eventId, CancellationToken cancellationToken)
	{
		string version = schedule.Version ?? throw new InvalidOperationException($"Step '{schedule.Name}' was scheduled with no version.");
		if (!_stepFactories.TryGetValue((schedule.Name, version), out Func<IServiceProvider, StepDefinition>? factory))
		{
			throw new InvalidOperationException($"No step is registered for name '{schedule.Name}' version '{version}'.");
		}

		StepDefinition step = factory(_provider);
		StepRunContext context = new() { Instance = instance, CancellationToken = cancellationToken, PayloadSerializer = _serializer };

		try
		{
			string? result = await step.Run(context, schedule.Input).ConfigureAwait(false);
			return new StepCompletedRecord { EventId = eventId, Timestamp = timestamp, TaskScheduledId = schedule.Id, Result = result };
		}
		catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException and not AccessViolationException)
		{
			FailureDetails details = exception is StepFailureException { FailureDetails: { } explicitDetails } ? explicitDetails : FailureDetails.FromException(exception);
			return new StepFailedRecord { EventId = eventId, Timestamp = timestamp, TaskScheduledId = schedule.Id, Reason = details.ErrorMessage, FailureDetails = details };
		}
	}

	/// <summary>Runs a sub-workflow to completion and translates its outcome into the completion/failure event the parent's next turn replays.</summary>
	private async Task<WorkflowEvent> DispatchSubWorkflowAsync(CreateSubWorkflowAction subWorkflow, int eventId, DateTime timestamp, CancellationToken cancellationToken)
	{
		string version = subWorkflow.Version ?? throw new InvalidOperationException($"Sub-workflow '{subWorkflow.Name}' was created with no version.");
		HarnessExecutionResult child = await RunInstanceAsync(subWorkflow.Name, version, subWorkflow.Input, subWorkflow.InstanceId, cancellationToken).ConfigureAwait(false);

		if (child.Status == WorkflowStatus.Completed)
		{
			return new SubWorkflowCompletedRecord { EventId = eventId, Timestamp = timestamp, TaskScheduledId = subWorkflow.Id, Result = child.Result };
		}

		FailureDetails details = child.FailureDetails
			?? new FailureDetails(typeof(SubWorkflowFailedException).FullName!, $"The sub-workflow '{subWorkflow.Name}' ended as {child.Status}.");
		return new SubWorkflowFailedRecord { EventId = eventId, Timestamp = timestamp, TaskScheduledId = subWorkflow.Id, Reason = details.ErrorMessage, FailureDetails = details };
	}

	/// <summary>The outcome of one execution generation: either terminal, or a continue-as-new transition to the next generation.</summary>
	private sealed record HarnessExecutionResult(
		WorkflowInstanceId? Instance,
		WorkflowStatus Status,
		string? Result,
		FailureDetails? FailureDetails,
		string? NewVersion,
		IReadOnlyList<WorkflowEvent> CarryoverEvents);
}

/// <summary>Identifies one execution generation and how it ended.</summary>
/// <param name="Instance">The generation's identity, including its execution id.</param>
/// <param name="Status">The generation's final lifecycle status.</param>
internal sealed record HarnessExecutionInfo(WorkflowInstanceId Instance, WorkflowStatus Status);
