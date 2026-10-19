// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Pins <see cref="WorkflowRunContext.NewGuid"/>'s determinism, and its agreement with the GUIDs that workflows
/// have already recorded in their histories.
/// </summary>
/// <remarks>
/// This is the sharpest test of the determinism contract. A workflow that has already run recorded the GUIDs it derived into
/// decisions its history now depends on — an idempotency key sent to a payment provider, a generated instance id
/// a child workflow runs under. If the engine derives different ones, every such workflow silently changes
/// behaviour on its next replay, with nothing failing anywhere.
/// <para>
/// <strong>The vector below is byte-for-byte and independent of the implementation.</strong> The values are
/// literals, for the same reason the namespace constant is restated rather than read: a test that asks an
/// implementation what it produces agrees with any answer.
/// </para>
/// </remarks>
public sealed class DeterministicGuidTests
{
	/// <summary>
	/// The namespace recorded GUIDs are derived within, restated here on purpose.
	/// </summary>
	/// <remarks>
	/// Never read from the engine. This literal is the independent record of what already-persisted histories
	/// were derived with, and the single value whose drift would be both the most catastrophic and the most
	/// silent.
	/// </remarks>
	private static readonly Guid _hostingGuidNamespace = new("6514b4e7-7992-4a39-b32f-2af3505ef154");

	/// <summary>
	/// The GUIDs derived for these executions, as workflows have already recorded them.
	/// </summary>
	/// <remarks>
	/// Derived as <c>NameBasedGuid.Create(HostingGuidNamespace, name)</c>.
	/// These are the values every already-running workflow recorded.
	/// </remarks>
	private static readonly Dictionary<string, Guid> _hostingVector = new(StringComparer.Ordinal)
	{
		["exec-1/1"] = new("4062c042-5ea1-58ad-ace5-63d9f85f7705"),
		["exec-1/2"] = new("108eb9f4-30e3-5d89-aa23-e4bd81255370"),
		["exec-1/3"] = new("84fa7634-343c-51e2-8a46-b16bf0da04d1"),
		["exec-2/1"] = new("eee9e602-211a-5ea3-b558-2299fa11cbaf"),
		["e/12345"] = new("359ce628-bdb8-586e-863c-bac422856c49"),
	};

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NewGuid_DerivesExactlyWhatTheHostingLayerWouldHaveDerived()
	{
		// The end-to-end pin, and the one that matters: the engine's own NewGuid — namespace, name format and
		// algorithm together — against the recorded vector for the same execution.
		//
		// Comparing only the two NameBasedGuid helpers would agree on the algorithm while saying nothing about
		// the namespace either side fed it: changing the engine's namespace constant would leave it green.
		Assert.Equal(
			[_hostingVector["exec-1/1"], _hostingVector["exec-1/2"], _hostingVector["exec-1/3"]],
			TakeGuids("exec-1", 3));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NameBasedGuid_AgreesWithTheHostingLayerAlgorithm()
	{
		// Narrower than the test above and kept alongside it: if both fail, the algorithm moved; if only the
		// other fails, the namespace or the name format did. That split is why this is kept rather than
		// collapsing into the test above, now that both read from the same vector.
		foreach ((string name, Guid expected) in _hostingVector)
		{
			Assert.Equal(expected, NameBasedGuid.Create(_hostingGuidNamespace, name));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NewGuid_ProducesTheSameSequenceForTheSameExecution()
	{
		// Replay determinism in one assertion: two independent runs of the same execution derive identical GUIDs
		// in identical order. A random GUID would fail this on the first call.
		Assert.Equal(TakeGuids("exec-1", 3), TakeGuids("exec-1", 3));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NewGuid_ProducesADifferentValueOnEachCallWithinAnExecution()
	{
		Guid[] guids = TakeGuids("exec-1", 5);

		Assert.Equal(5, guids.Distinct().Count());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NewGuid_DoesNotCollideAcrossExecutionsOfTheSameInstance()
	{
		// Two generations of one instance — a continue-as-new — must not derive the same GUIDs, or the second
		// generation would reuse the first's idempotency keys.
		Assert.Empty(TakeGuids("exec-1", 5).Intersect(TakeGuids("exec-2", 5)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NewGuid_IsAnRfc4122Version5Guid()
	{
		// Version 5 (name-based, SHA-1) and the RFC variant bits — the shape any consumer parsing it expects.
		byte[] bytes = TakeGuids("exec-1", 1)[0].ToByteArray();

		Assert.Equal(0x50, bytes[7] & 0xF0);
		Assert.Equal(0x80, bytes[8] & 0xC0);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_GivesTheStepRunAgainTheSameInput_AndTheRestOfTheRunTheOriginalValues()
	{
		ScriptedWorkflowDefinition definition = Payment();
		WorkflowCheckpointRequest failed = await FailAtChargeAsync(definition, Start()).ConfigureAwait(true);

		WorkflowCheckpointRequest retried = await RewindAndRunAsync(failed, definition).ConfigureAwait(true);

		Assert.Equal(ChargeInput("exec-1"), SingleStep(retried).Input);
		WorkflowCheckpointRequest completed = await DeliverAsync(retried, definition, StepDone(1)).ConfigureAwait(true);
		Assert.Equal(Expected("exec-1/3"), Assert.Single(HistoryOf(completed).OfType<ExecutionCompletedRecord>()).Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASecondRewind_StillGivesTheOriginalValues()
	{
		ScriptedWorkflowDefinition definition = Payment();
		WorkflowCheckpointRequest failed = await FailAtChargeAsync(definition, Start()).ConfigureAwait(true);
		WorkflowCheckpointRequest retried = await RewindAndRunAsync(failed, definition).ConfigureAwait(true);
		WorkflowCheckpointRequest failedAgain = await DeliverAsync(retried, definition, StepFailed(1)).ConfigureAwait(true);

		WorkflowCheckpointRequest retriedAgain = await RewindAndRunAsync(failedAgain, definition).ConfigureAwait(true);

		Assert.NotEqual(ExecutionIdOf(retried), ExecutionIdOf(retriedAgain));
		Assert.Equal("exec-1", StartOf(retriedAgain).GuidSeed);
		Assert.Equal(ChargeInput("exec-1"), SingleStep(retriedAgain).Input);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARewoundHistoryWithoutASeed_ReplaysWithItsOwnValues()
	{
		// A start record naming an earlier execution and no seed: its recorded values derive from its own id, and
		// seeding it from the list would change them under the history that recorded them.
		ScriptedWorkflowDefinition definition = Payment();

		WorkflowCheckpointRequest charging = await RunToChargeAsync(definition, Start(rewoundFrom: ["exec-0"])).ConfigureAwait(true);

		Assert.Equal(ChargeInput("exec-1"), SingleStep(charging).Input);
		WorkflowCheckpointRequest completed = await DeliverAsync(charging, definition, StepDone(1)).ConfigureAwait(true);
		Assert.Equal(Expected("exec-1/3"), Assert.Single(HistoryOf(completed).OfType<ExecutionCompletedRecord>()).Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RewindingAHistoryWithoutASeed_SeedsFromTheExecutionItReplaces()
	{
		ScriptedWorkflowDefinition definition = Payment();
		WorkflowCheckpointRequest failed = await FailAtChargeAsync(definition, Start(rewoundFrom: ["exec-0"])).ConfigureAwait(true);

		WorkflowCheckpointRequest retried = await RewindAndRunAsync(failed, definition).ConfigureAwait(true);

		// The replaced execution's id, not the first of the list: those are the values of the call being retried.
		Assert.Equal("exec-1", StartOf(retried).GuidSeed);
		Assert.Equal(ChargeInput("exec-1"), SingleStep(retried).Input);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ContinueAsNew_AfterARewind_StartsNewValues()
	{
		ScriptedWorkflowDefinition definition = new(async (context, input) =>
		{
			await context.ScheduleStep<string>("Charge", null, context.NewGuid().ToString("N")).ConfigureAwait(true);
			if (input is null)
			{
				context.ContinueAsNew("next");
			}

			return "done";
		});
		WorkflowCheckpointRequest turn = await DispatchAsync(Start(), definition).ConfigureAwait(true);
		WorkflowCheckpointRequest failed = await DeliverAsync(turn, definition, StepFailed(0)).ConfigureAwait(true);
		WorkflowCheckpointRequest retried = await RewindAndRunAsync(failed, definition).ConfigureAwait(true);

		WorkflowCheckpointRequest next = await DeliverAsync(retried, definition, StepDone(0)).ConfigureAwait(true);

		Assert.Equal(WorkflowNewExecutionReason.ContinueAsNew, next.NewExecution!.Reason);
		Assert.Null(StartOf(next).GuidSeed);
		Assert.NotEqual(JsonPayloadSerializer.Default.Serialize(new object?[] { Expected("exec-1/1") }), SingleStep(next).Input);
		Assert.Equal(
			JsonPayloadSerializer.Default.Serialize(new object?[] { NameBasedGuid.Create(_hostingGuidNamespace, $"{ExecutionIdOf(next)}/1").ToString("N") }),
			SingleStep(next).Input);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASubWorkflowCreatedAfterARewind_IsStillNamedFromTheExecutionAndTaskId()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await context.ScheduleStep<string>("Charge", null).ConfigureAwait(true);
			return await context.CreateSubWorkflow<string>("Child", null, null, null).ConfigureAwait(true);
		});
		WorkflowCheckpointRequest turn = await DispatchAsync(Start(), definition).ConfigureAwait(true);
		WorkflowCheckpointRequest failed = await DeliverAsync(turn, definition, StepFailed(0)).ConfigureAwait(true);
		WorkflowCheckpointRequest retried = await RewindAndRunAsync(failed, definition).ConfigureAwait(true);

		WorkflowCheckpointRequest withChild = await DeliverAsync(retried, definition, StepDone(0)).ConfigureAwait(true);

		Assert.Equal($"{ExecutionIdOf(retried)}:1", Assert.Single(withChild.WorkflowMessages).Instance.InstanceId);
	}

	private static Guid[] TakeGuids(string executionId, int count)
	{
		ReplayWorkflowRunContext context = new(
			new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = executionId },
			new JsonPayloadSerializer());

		return [.. Enumerable.Range(0, count).Select(_ => context.NewGuid())];
	}

	/// <summary>Reserves under one generated key, charges under it and a second one, and returns a third.</summary>
	private static ScriptedWorkflowDefinition Payment() => new(async (context, _) =>
	{
		string order = context.NewGuid().ToString("N");
		await context.ScheduleStep<string>("Reserve", null, order).ConfigureAwait(true);
		string payment = context.NewGuid().ToString("N");
		await context.ScheduleStep<string>("Charge", null, order, payment).ConfigureAwait(true);
		return context.NewGuid().ToString("N");
	});

	private static string Expected(string name) => _hostingVector[name].ToString("N");

	private static string? ChargeInput(string executionId)
		=> JsonPayloadSerializer.Default.Serialize(new object?[] { Expected($"{executionId}/1"), Expected($"{executionId}/2") });

	private static StepCompletedRecord StepDone(int taskId)
		=> new() { EventId = -1, TaskScheduledId = taskId, Result = JsonPayloadSerializer.Default.Serialize("ok") };

	private static StepFailedRecord StepFailed(int taskId) => new() { EventId = -1, TaskScheduledId = taskId, Reason = "boom" };

	private static WorkflowWorkItem Start(IReadOnlyList<string>? rewoundFrom = null)
	{
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		ExecutionStartedRecord started = new() { EventId = -1, Name = "TestWorkflow", Instance = instance, RewoundFromExecutionIds = rewoundFrom };
		return new WorkflowWorkItem
		{
			InstanceId = "inst-1",
			ReplayState = new WorkflowReplayState(),
			NewMessages = [new WorkflowMessage { Event = started, Instance = instance }],
		};
	}

	/// <summary>Runs the payment workflow up to the turn that schedules <c>Charge</c>.</summary>
	private static async Task<WorkflowCheckpointRequest> RunToChargeAsync(WorkflowDefinition definition, WorkflowWorkItem start)
	{
		WorkflowCheckpointRequest turn = await DispatchAsync(start, definition).ConfigureAwait(true);
		return await DeliverAsync(turn, definition, StepDone(0)).ConfigureAwait(true);
	}

	private static async Task<WorkflowCheckpointRequest> FailAtChargeAsync(WorkflowDefinition definition, WorkflowWorkItem start)
	{
		WorkflowCheckpointRequest turn = await RunToChargeAsync(definition, start).ConfigureAwait(true);
		return await DeliverAsync(turn, definition, StepFailed(1)).ConfigureAwait(true);
	}

	/// <summary>Rewinds a failed execution and delivers the message that runs the new one.</summary>
	private static async Task<WorkflowCheckpointRequest> RewindAndRunAsync(WorkflowCheckpointRequest failed, WorkflowDefinition definition)
	{
		WorkflowMessage request = new() { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };
		WorkflowCheckpointRequest rewound = await DispatchAsync(NextTurn(failed, request), definition).ConfigureAwait(true);
		Assert.Equal(WorkflowNewExecutionReason.Rewind, rewound.NewExecution!.Reason);

		return await DispatchAsync(NextTurn(rewound, Assert.Single(rewound.WorkflowMessages)), definition).ConfigureAwait(true);
	}

	private static Task<WorkflowCheckpointRequest> DeliverAsync(WorkflowCheckpointRequest previous, WorkflowDefinition definition, WorkflowEvent delivered)
	{
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = ExecutionIdOf(previous) };
		return DispatchAsync(NextTurn(previous, new WorkflowMessage { Event = delivered, Instance = instance }), definition);
	}

	private static WorkflowWorkItem NextTurn(WorkflowCheckpointRequest previous, WorkflowMessage message)
		=> new()
		{
			InstanceId = "inst-1",
			ReplayState = new WorkflowReplayState(HistoryOf(previous)),
			NewMessages = [message],
		};

	private static async Task<WorkflowCheckpointRequest> DispatchAsync(WorkflowWorkItem workItem, WorkflowDefinition definition)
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
			catalog);

		await dispatcher.StartAsync(cancellationToken).ConfigureAwait(true);
		WorkflowCheckpointRequest result = await checkpointed.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, cancellationToken).ConfigureAwait(true);
		return result;
	}

	private static IReadOnlyList<WorkflowEvent> HistoryOf(WorkflowCheckpointRequest request)
		=> request.NewExecution?.SeedState.Events ?? request.ReplayState.Events;

	private static ExecutionStartedRecord StartOf(WorkflowCheckpointRequest request)
		=> Assert.Single(HistoryOf(request).OfType<ExecutionStartedRecord>());

	private static string ExecutionIdOf(WorkflowCheckpointRequest request) => StartOf(request).Instance!.ExecutionId!;

	private static StepScheduledRecord SingleStep(WorkflowCheckpointRequest request)
		=> Assert.IsType<StepScheduledRecord>(Assert.Single(request.StepMessages).Event);

	private sealed class ScriptedWorkflowDefinition(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
	}
}
