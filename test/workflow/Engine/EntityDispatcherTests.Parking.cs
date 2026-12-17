// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class EntityDispatcherTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_DefinitionFactoryThrows_IsParkedRatherThanEscaping()
	{
		// A registration factory runs user code and resolves dependencies, so it can fail for reasons unrelated
		// to this batch. Letting that escape would abandon the work item and re-create the starvation the
		// unresolved-name branch exists to avoid.
		RegisteredInstanceCatalog<EntityDefinition> catalog = new();
		catalog.Add(new InstanceFactory<EntityDefinition>("counter", version: null, _ => throw new InvalidOperationException("no dependency")));

		WorkflowCheckpointRequest request = await RunAsync(catalog, WorkItem("@counter@k", state: "1", Signal("add", "1")));

		Assert.Null(request.NewExecution);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_UnregisteredEntityName_DequeueCountExceedsMax_ConsumesTheBatchWithoutRotatingOrThrowing()
	{
		// The poison-loop guard, once MaxDeliveryAttempts (10 by default) worth of chances have already passed
		// without the entity becoming registered. Throwing here would abandon the work item and re-reveal it at
		// its oldest pending message time — so it would sort first on every later claim and starve the pool —
		// which is exactly why this is parked instead once retrying is no longer worth it. DequeueCount > Max
		// (attempt Max+1), matching StepDispatcher's and WorkflowDispatcher's own crash-loop gates exactly.
		WorkflowWorkItem workItem = WorkItem("@missing@k", state: null, Signal("add", "1"));
		workItem.DequeueCount = 11;

		WorkflowCheckpointRequest request = await RunAsync(new RegisteredInstanceCatalog<EntityDefinition>(), workItem);

		Assert.Null(request.NewExecution);
		Assert.Empty(request.WorkflowMessages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_UnregisteredEntityName_BelowMaxDeliveryAttempts_RetriesInsteadOfParking()
	{
		// Below the ceiling, a rolling deploy where this worker just has not picked up the registration yet
		// should resolve on its own — safe to retry via the pump's own abandon-with-delay path rather than
		// parking outright, now that abandon no longer resets visibility to the oldest pending message.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowWorkItem workItem = WorkItem("@missing@k", state: null, Signal("add", "1"));
		workItem.DequeueCount = 5;

		TaskCompletionSource<WorkflowWorkItem> abandoned = new();
		using EntityDispatcher dispatcher = new("entities", FetchOnce(workItem), _ => throw new InvalidOperationException("must not checkpoint"), new RegisteredInstanceCatalog<EntityDefinition>())
		{
			AbandonWorkItem = item =>
			{
				abandoned.TrySetResult(item);
				return Task.CompletedTask;
			},
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowWorkItem abandonedItem = await abandoned.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Same(workItem, abandonedItem);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_UnregisteredEntityName_DequeueCountAtMax_StillRetriesInsteadOfParking()
	{
		// The exact boundary: DequeueCount == MaxDeliveryAttempts is still one more chance, matching
		// StepDispatcher's and WorkflowDispatcher's own crash-loop gates, which both poison/park only once
		// DequeueCount exceeds Max (attempt Max+1) — the same configured value means the same number of attempts
		// across every dispatcher.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowWorkItem workItem = WorkItem("@missing@k", state: null, Signal("add", "1"));
		workItem.DequeueCount = 10;

		TaskCompletionSource<WorkflowWorkItem> abandoned = new();
		using EntityDispatcher dispatcher = new("entities", FetchOnce(workItem), _ => throw new InvalidOperationException("must not checkpoint"), new RegisteredInstanceCatalog<EntityDefinition>())
		{
			AbandonWorkItem = item =>
			{
				abandoned.TrySetResult(item);
				return Task.CompletedTask;
			},
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowWorkItem abandonedItem = await abandoned.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Same(workItem, abandonedItem);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_AbortedBetweenOperations_ReleasesRatherThanCheckpointingOrAbandoning()
	{
		// A forced stop mid-fold must stop the batch before its next operation runs, and the work item must come
		// back as "not performed" (released) rather than as either a completed checkpoint or a failure (abandoned)
		// — the same three-way distinction WorkItemPumpTests proves generically, pinned here at the one point in
		// EntityDispatcher that can actually observe it: between two operations in the same batch.
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource operationStarted = new();
		TaskCompletionSource release = new();
		PausingEntity entity = new(operationStarted, release);

		WorkflowWorkItem workItem = WorkItem("@counter@k", state: null, Signal("first", null), Signal("second", null));

		TaskCompletionSource<WorkflowWorkItem> released = new();
		TaskCompletionSource checkpointed = new();
		using EntityDispatcher dispatcher = new(
			"entities",
			FetchOnce(workItem),
			_ =>
			{
				checkpointed.TrySetResult();
				return Task.CompletedTask;
			},
			Catalog(entity))
		{
			ReleaseWorkItem = item =>
			{
				released.TrySetResult(item);
				return Task.CompletedTask;
			},
			AbandonWorkItem = _ => throw new InvalidOperationException("an abort must release the work item, not abandon it."),
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		await operationStarted.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);

		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);
		release.TrySetResult();

		WorkflowWorkItem releasedItem = await released.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);

		Assert.Same(workItem, releasedItem);
		Assert.False(checkpointed.Task.IsCompleted);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_InstanceIdThatIsNotEntityAddressed_IsParkedRatherThanDispatched()
	{
		WorkflowCheckpointRequest request = await RunAsync(
			Catalog(CountingEntity()),
			WorkItem("plain-workflow-id", state: null, Signal("add", "1")));

		Assert.Null(request.NewExecution);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_BlankEntityName_IsParked()
	{
		// EntityInstanceId deliberately admits "@@key", but the catalog throws ArgumentException on a blank
		// lookup — so the blank has to be caught before the lookup, not after.
		WorkflowCheckpointRequest request = await RunAsync(
			Catalog(CountingEntity()),
			WorkItem("@@key", state: null, Signal("add", "1")));

		Assert.Null(request.NewExecution);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_Parked_PublishesNoState_ButStillConsumesItAndAnswersItsCall(bool registered)
	{
		// Both ways a batch is parked: a factory that throws, and a name still unregistered past the attempt ceiling.
		CancellationToken ct = TestContext.Current.CancellationToken;
		RegisteredInstanceCatalog<EntityDefinition> catalog = new();
		if (registered)
		{
			catalog.Add(new InstanceFactory<EntityDefinition>("counter", version: null, _ => throw new InvalidOperationException("no dependency")));
		}

		WorkflowWorkItem workItem = WorkItem(
			"@counter@k",
			state: "1",
			Signal("add", "1"),
			new WorkflowMessage
			{
				Event = new EntityCallScheduledRecord { EventId = 0, InstanceId = "@counter@k", Name = "add", ReplyToInstanceId = "caller", ReplyToExecutionId = "caller-e1" },
				Instance = Instance,
			});
		workItem.DequeueCount = 11;
		workItem.ConsumedMessageIds = ["m-1", "m-2"];

		WorkflowCheckpointRequest request = await RunAsync(catalog, workItem).ConfigureAwait(true);
		ScriptedWorkflowStore store = new();
		await new WorkflowStoreBinding(store).CheckpointAsync(request, ct).ConfigureAwait(true);
		WorkflowStoreCheckpoint written = await store.CheckpointFor("@counter@k").ConfigureAwait(true);

		// No state at all: one built from the claimed history has no custom status, and would replace the entity's own,
		// which is what says that it exists and who holds its lock.
		Assert.Null(written.State);
		Assert.Empty(written.NewHistoryEvents);
		Assert.Null(written.ContinuedFrom);
		Assert.Equal(["m-1", "m-2"], written.ConsumedMessageIds);
		Assert.Equal("caller", Assert.Single(written.WorkflowMessages).TargetInstanceId);
	}

	[Theory]
	[InlineData(true, false)]
	[InlineData(true, true)]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_Parked_WithTheHoldersRelease_EndsTheSectionAndKeepsTheState(bool registered, bool forced)
	{
		// Nothing sends a release a second time, so one that parking consumed without applying would leave the entity
		// locked for good. The call ahead of it is still answered.
		CancellationToken ct = TestContext.Current.CancellationToken;
		RegisteredInstanceCatalog<EntityDefinition> catalog = new();
		if (registered)
		{
			catalog.Add(new InstanceFactory<EntityDefinition>("counter", version: null, _ => throw new InvalidOperationException("no dependency")));
		}

		WorkflowWorkItem workItem = WorkItem(
			"@counter@k",
			state: "1",
			new WorkflowMessage
			{
				Event = new EntityCallScheduledRecord { EventId = 0, InstanceId = "@counter@k", Name = "add", ReplyToInstanceId = "holder", ReplyToExecutionId = "holder-e1" },
				Instance = Instance,
			},
			ReleaseBy("holder", forced));
		workItem.ReplayState.AddEvent(HeldBy("holder"), isNewEvent: false);
		workItem.DequeueCount = 11;
		workItem.ConsumedMessageIds = ["m-1", "m-2"];

		WorkflowCheckpointRequest request = await RunAsync(catalog, workItem).ConfigureAwait(true);
		ScriptedWorkflowStore store = new();
		await new WorkflowStoreBinding(store).CheckpointAsync(request, ct).ConfigureAwait(true);
		WorkflowStoreCheckpoint written = await store.CheckpointFor("@counter@k").ConfigureAwait(true);

		Assert.NotNull(written.State);
		Assert.Equal("1", written.State.Input);
		Assert.Equal("""{"entityExists":true}""", written.State.CustomStatus);
		Assert.NotNull(written.ContinuedFrom);

		// The seed of the new execution: the state, and no record of a lock.
		Assert.Single(written.NewHistoryEvents);
		Assert.Equal(["m-1", "m-2"], written.ConsumedMessageIds);
		Assert.Equal("holder", Assert.Single(written.WorkflowMessages).TargetInstanceId);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Batch_Parked_WithAReleaseFromSomeoneElse_PublishesNoState(bool forced)
	{
		WorkflowWorkItem workItem = WorkItem("@counter@k", state: "1", ReleaseBy("a-previous-holder", forced));
		workItem.ReplayState.AddEvent(HeldBy("holder"), isNewEvent: false);
		workItem.DequeueCount = 11;

		WorkflowCheckpointRequest request = await RunAsync(new RegisteredInstanceCatalog<EntityDefinition>(), workItem);

		Assert.Null(request.NewExecution);
		Assert.Null(request.CustomStatus);
		Assert.Empty(request.ReplayState.Events);
	}
}
