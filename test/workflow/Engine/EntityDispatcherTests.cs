// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves <see cref="EntityDispatcher"/>: the sequential fold of a claimed batch onto an entity's state, and the
/// continue-as-new rotation that is the only way that state persists.
/// </summary>
/// <remarks>
/// Each test is one dispatched batch, driven through a real pump with a one-shot fetch and asserted on the
/// checkpoint it produced. That is the whole unit of work — an entity has no replay, no reconciliation and no
/// awaited tasks — so a batch is the natural granularity to assert at.
/// <para>
/// <strong>The parking tests are the load-bearing ones.</strong> An unresolvable entity is the case that, done
/// the obvious way, throws out of the batch and lets the pump abandon the work item; abandoning resets the
/// instance's visibility to its oldest pending message, so it sorts first on the next claim and the pool spins
/// on it forever. Consuming the batch is what bounds the damage to the messages that caused it.
/// </para>
/// </remarks>
public sealed partial class EntityDispatcherTests
{
	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_AppliesEveryOperationInOrder_AndRotatesTheStateForward()
	{
		// Order is the point: the two operations are not commutative, so a fold that applied them in claim order
		// and one that did not produce visibly different states.
		WorkflowCheckpointRequest request = await DispatchAsync(
			CountingEntity(),
			state: null,
			Signal("add", "5"),
			Signal("add", "3"));

		Assert.NotNull(request.NewExecution);
		Assert.Equal(WorkflowNewExecutionReason.ContinueAsNew, request.NewExecution.Reason);
		Assert.Equal("8", NewState(request));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_OnAnEntityWithNoHistory_StartsFromNoState()
	{
		// An auto-started entity has an INSTANCES row and NO history, so its replay state carries no
		// ExecutionStarted event. Reading state via WorkflowReplayState.Input would throw rather than return
		// null, which is why the dispatcher reads ExecutionStartedEvent?.Input instead.
		WorkflowCheckpointRequest request = await DispatchAsync(CountingEntity(), state: null, Signal("add", "7"));

		Assert.Equal("7", NewState(request));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_CarriesTheExistingStateIn_AndTheNewStateOut()
	{
		WorkflowCheckpointRequest request = await DispatchAsync(CountingEntity(), state: "10", Signal("add", "5"));

		Assert.Equal("15", NewState(request));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_OperationSetsStateToNull_PublishesNoExistsToken()
	{
		// Deleting is setting state to null, and the custom status is the only place a store can see it.
		WorkflowCheckpointRequest request = await DispatchAsync(CountingEntity(), state: "10", Signal("delete", null));

		Assert.Null(NewState(request));
		Assert.DoesNotContain(EntityStatusTokens.EXISTS, request.CustomStatus, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_WithState_PublishesTheExistsToken()
	{
		WorkflowCheckpointRequest request = await DispatchAsync(CountingEntity(), state: null, Signal("add", "1"));

		Assert.Contains(EntityStatusTokens.EXISTS, request.CustomStatus, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_OneOperationFails_DoesNotStopTheOthers()
	{
		// A failing operation must not block the well-formed ones queued behind it — permanently, since they are
		// consumed by the same checkpoint either way.
		WorkflowCheckpointRequest request = await DispatchAsync(
			CountingEntity(),
			state: "1",
			Signal("add", "1"),
			Signal("explode", null),
			Signal("add", "1"));

		Assert.Equal("3", NewState(request));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_OperationThrowsOutOfTheDefinition_IsContainedLikeAReportedFailure()
	{
		// EntityBase converts a throw into a reported failure, so a definition that throws is a hand-rolled one.
		// It must not take the batch — and therefore the whole instance — down with it.
		WorkflowCheckpointRequest request = await DispatchAsync(
			new ThrowingEntity(),
			state: "seed",
			Signal("anything", null));

		Assert.Equal("seed", NewState(request));
		Assert.NotNull(request.NewExecution);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_FailedOperation_DiscardsTheEffectsItRequestedBeforeFailing()
	{
		// The effects would otherwise commit alongside a state change that was rolled back: the entity would have
		// caused something its own durable record says never happened.
		WorkflowCheckpointRequest request = await DispatchAsync(
			new SignalThenThrowEntity(),
			state: "seed",
			Signal("go", null));

		Assert.Empty(request.WorkflowMessages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_SuccessfulOperation_CommitsTheEffectsItRequested()
	{
		WorkflowCheckpointRequest request = await DispatchAsync(
			new SignalThenSucceedEntity(),
			state: null,
			Signal("go", null));

		WorkflowMessage effect = Assert.Single(request.WorkflowMessages);
		Assert.Equal("@other@k", effect.Instance.InstanceId);
		Assert.Equal("ping", Assert.IsType<EventRaisedRecord>(effect.Event).Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_Terminate_DeletesTheEntity()
	{
		// Silently acking an operator's terminate is the worst of the available options, so it is handled: the
		// entity's state goes, which is the same condition as it never having existed.
		WorkflowCheckpointRequest request = await DispatchAsync(
			CountingEntity(),
			state: "10",
			new WorkflowMessage { Event = new ExecutionTerminatedRecord { EventId = -1 }, Instance = Instance });

		Assert.Null(NewState(request));
		Assert.DoesNotContain(EntityStatusTokens.EXISTS, request.CustomStatus, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_SignalAfterATerminate_RecreatesTheEntityRatherThanBeingDropped()
	{
		// Messages arrive in send order, so a signal after a terminate was sent after it, and signalling a
		// deleted entity creates it again — exactly as signalling one that never existed does. Stopping the
		// fold at the terminate instead would consume this message without applying it, since the whole claim
		// is acked either way: silent operation loss rather than a decision anyone made.
		WorkflowCheckpointRequest request = await DispatchAsync(
			CountingEntity(),
			state: "10",
			new WorkflowMessage { Event = new ExecutionTerminatedRecord { EventId = -1 }, Instance = Instance },
			Signal("add", "5"));

		Assert.Equal("5", NewState(request));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_ExplicitStartMessage_SeedsTheEntityWithItsInput()
	{
		// Two different messages arrive as ExecutionStarted: the auto-start bootstrap's own genesis message,
		// which carries nothing, and an explicit client start, which carries the initial state. Dropping the
		// latter would create the entity empty and report nothing.
		WorkflowCheckpointRequest request = await DispatchAsync(
			CountingEntity(),
			state: null,
			new WorkflowMessage
			{
				Event = new ExecutionStartedRecord { EventId = -1, Name = "counter", Input = "42", Instance = Instance },
				Instance = Instance,
			});

		Assert.Equal("42", NewState(request));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_UnsupportedMessageType_IsConsumedWithoutDisturbingTheState()
	{
		WorkflowCheckpointRequest request = await DispatchAsync(
			CountingEntity(),
			state: "4",
			new WorkflowMessage { Event = new TimerFiredRecord { EventId = -1, TimerId = 1, FireAt = DateTime.UtcNow }, Instance = Instance });

		Assert.Equal("4", NewState(request));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_PushesACorrelationScopeCarryingInstanceAndExecutionId()
	{
		CapturingLogger logger = new();

		await RunAsync(Catalog(CountingEntity()), WorkItem("@counter@k", state: null, Signal("add", "5")), logger).ConfigureAwait(true);

		IReadOnlyDictionary<string, object?> scope = Assert.Single(logger.Scopes);
		Assert.Equal("@counter@k", scope["InstanceId"]);
		Assert.Equal("e-1", scope["ExecutionId"]);
	}

	[Theory]
	[InlineData(null, null, 0, "{}")]
	[InlineData("{}", null, 0, """{"entityExists":true}""")]
	[InlineData(null, null, 3, """{"backlogQueueSize":3}""")]
	[InlineData("{}", "@lock@1", 2, """{"entityExists":true,"lockedBy":"@lock@1","backlogQueueSize":2}""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void BuildCustomStatus_EmitsEachTokenOnlyWhenMeaningful(string? state, string? lockedBy, int backlog, string expected)
	{
		// Pinned character for character: a store reads these fields by name, and a renamed one would make every entity
		// in the deployment invisible at once.
		Assert.Equal(expected, EntityDispatcher.BuildCustomStatus(state, lockedBy, backlog));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void BuildCustomStatus_AHolderIdWithCharactersJsonEscapes_StaysReadable()
	{
		const string HOLDER = "order\"42\\a\tb";

		using System.Text.Json.JsonDocument status = System.Text.Json.JsonDocument.Parse(EntityDispatcher.BuildCustomStatus("{}", HOLDER, 1));

		Assert.Equal(HOLDER, status.RootElement.GetProperty("lockedBy").GetString());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Use_MiddlewareCallsNext_WrapsTheBatchFoldAndObservesTheOutcome()
	{
		bool ranBefore = false;
		bool ranAfter = false;

		WorkflowCheckpointRequest request = await RunAsync(
			Catalog(CountingEntity()),
			WorkItem("@counter@k", state: null, Signal("add", "5")),
			configure: dispatcher => dispatcher.Use(async (_, next) =>
			{
				ranBefore = true;
				await next().ConfigureAwait(false);
				ranAfter = true;
			}));

		Assert.True(ranBefore);
		Assert.True(ranAfter);
		Assert.Equal("5", NewState(request));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Use_WithScopeFactory_ExposesScopedProviderToMiddleware()
	{
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		IServiceProvider? observed = null;

		await RunAsync(
			Catalog(CountingEntity()),
			WorkItem("@counter@k", state: null, Signal("add", "1")),
			serviceScopeFactory: provider.GetRequiredService<IServiceScopeFactory>(),
			configure: dispatcher => dispatcher.Use((context, next) =>
			{
				observed = context.GetProperty<IServiceProvider>();
				return next();
			})).ConfigureAwait(true);

		Assert.NotNull(observed);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Use_MiddlewareShortCircuitsWithoutCallingNext_CommitsWithNoOperationApplied()
	{
		// The same "silent middleware must not look like an error" default StepDispatcher applies to a
		// short-circuited step: the batch still rotates forward, just with nothing folded into it, rather than
		// looking like a failure or being dropped.
		WorkflowCheckpointRequest request = await RunAsync(
			Catalog(CountingEntity()),
			WorkItem("@counter@k", state: "10", Signal("add", "5")),
			configure: dispatcher => dispatcher.Use((_, _) => Task.CompletedTask));

		Assert.Equal("10", NewState(request));
		Assert.Empty(request.WorkflowMessages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Use_MiddlewareThrowsUnrelatedException_Propagates_SoTheWorkItemIsAbandoned()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowWorkItem workItem = WorkItem("@counter@k", state: null, Signal("add", "1"));

		TaskCompletionSource<WorkflowWorkItem> abandoned = new();
		using EntityDispatcher dispatcher = new("entities", FetchOnce(workItem), _ => throw new InvalidOperationException("must not checkpoint"), Catalog(CountingEntity()))
		{
			AbandonWorkItem = item =>
			{
				abandoned.TrySetResult(item);
				return Task.CompletedTask;
			},
		};
		dispatcher.Use((_, _) => throw new TimeoutException("storage unreachable"));

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowWorkItem abandonedItem = await abandoned.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Same(workItem, abandonedItem);
	}

	private static WorkflowInstanceId Instance => new() { InstanceId = "@counter@k", ExecutionId = "e-1" };

	private static Func<TimeSpan, CancellationToken, Task<WorkflowWorkItem?>> FetchOnce(WorkflowWorkItem item)
	{
		int served = 0;
		return (_, _) => Task.FromResult(Interlocked.Exchange(ref served, 1) == 0 ? item : null);
	}

	private static WorkflowMessage Signal(string name, string? input)
		=> new() { Event = new EventRaisedRecord { EventId = -1, Name = name, Input = input }, Instance = Instance };

	private static WorkflowMessage ReleaseBy(string lockedBy, bool forced) => new()
	{
		Event = forced
			? new EntityLockForceReleasedRecord { EventId = -1, LockedBy = lockedBy, Reason = "stuck" }
			: new EntityLockReleasedRecord { EventId = -1, LockedBy = lockedBy },
		Instance = Instance,
	};

	private static EntityLockRequestedRecord HeldBy(string holder) => new()
	{
		EventId = -1,
		LockSet = ["@counter@k"],
		ReplyToInstanceId = holder,
		TaskScheduledId = 1,
	};

	private static Counter CountingEntity() => new();

	private static RegisteredInstanceCatalog<EntityDefinition> Catalog(EntityDefinition definition)
	{
		RegisteredInstanceCatalog<EntityDefinition> catalog = new();
		catalog.Add(new InstanceFactory<EntityDefinition>("counter", version: null, _ => definition));
		return catalog;
	}

	private static WorkflowWorkItem WorkItem(string instanceId, string? state, params WorkflowMessage[] messages)
	{
		WorkflowReplayState replayState = new();
		if (state is not null)
		{
			replayState.AddEvent(
				new ExecutionStartedRecord
				{
					EventId = -1,
					Name = "counter",
					Version = string.Empty,
					Input = state,
					Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = "e-1" },
				},
				isNewEvent: false);
		}

		return new WorkflowWorkItem
		{
			InstanceId = instanceId,
			ExecutionId = "e-1",
			LockedUntilUtc = DateTime.MaxValue,
			ReplayState = replayState,
			NewMessages = [.. messages],
		};
	}

	private static Task<WorkflowCheckpointRequest> DispatchAsync(EntityDefinition definition, string? state, params WorkflowMessage[] messages)
		=> RunAsync(Catalog(definition), WorkItem("@counter@k", state, messages));

	/// <summary>Runs one work item through a real dispatcher and returns the checkpoint it produced.</summary>
	/// <remarks>Driven through the pump rather than a test-only entry point, so the batch takes the same path production does — including the concurrency slot and the renewal loop's no-op branch.</remarks>
	private static async Task<WorkflowCheckpointRequest> RunAsync(
		RegisteredInstanceCatalog<EntityDefinition> catalog,
		WorkflowWorkItem workItem,
		ILogger? logger = null,
		IServiceScopeFactory? serviceScopeFactory = null,
		Action<EntityDispatcher>? configure = null)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		CheckpointRecorder recorder = new();
		using EntityDispatcher dispatcher = new("entities", FetchOnce(workItem), recorder.Handle, catalog)
		{
			Logger = logger ?? NullLogger.Instance,
			ServiceScopeFactory = serviceScopeFactory,
		};

		configure?.Invoke(dispatcher);

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowCheckpointRequest request = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		return request;
	}

	private static string? NewState(WorkflowCheckpointRequest request)
	{
		Assert.NotNull(request.NewExecution);
		return request.NewExecution.SeedState.ExecutionStartedEvent?.Input;
	}
}
