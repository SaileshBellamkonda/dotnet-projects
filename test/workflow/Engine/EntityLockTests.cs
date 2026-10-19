// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves the durable-entity critical section: the acquisition chain, the exclusion it buys, and the release.
/// </summary>
/// <remarks>
/// <strong>Two properties carry the whole design, and each has a test whose failure would be silent.</strong>
/// Deadlock-freedom rests on every caller acquiring in one canonical order, so the sort is asserted rather than
/// assumed — an unsorted set still works in every single-caller test and deadlocks only under contention.
/// Exclusion rests on a locked entity deferring everything but the holder's own calls, and a deferral that lost
/// its delivery delay would spin the entity against its own inbox rather than fail.
/// </remarks>
public sealed class EntityLockTests
{
	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);

	/// <summary>The deferral delay the dispatcher under test is configured with.</summary>
	/// <remarks>
	/// Deliberately far longer than the default, and far longer than any plausible scheduling jitter. Asserting
	/// merely that <c>DeliverAt</c> is non-null passes even when the delay is zero — which is the one deferral bug
	/// that matters, because a zero-delay deferral spins the entity against its own inbox instead of waiting.
	/// </remarks>
	private static readonly TimeSpan _deferralInterval = TimeSpan.FromMinutes(10);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockRequest_NotTheLastInTheSet_ForwardsToTheNextEntity()
	{
		WorkflowCheckpointRequest request = await DispatchAsync("@counter@a", LockRequest(["@counter@a", "@counter@b"]));

		WorkflowMessage forwarded = Assert.Single(request.WorkflowMessages);
		Assert.Equal("@counter@b", forwarded.Instance.InstanceId);
		EntityLockRequestedRecord onward = Assert.IsType<EntityLockRequestedRecord>(forwarded.Event);
		Assert.Equal(["@counter@a", "@counter@b"], onward.LockSet);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockRequest_LastInTheSet_GrantsToTheCaller()
	{
		// Only the last link knows the whole set is held, which is why the grant comes from there and not from
		// the entity the caller originally addressed.
		WorkflowCheckpointRequest request = await DispatchAsync("@counter@b", LockRequest(["@counter@a", "@counter@b"]));

		WorkflowMessage granted = Assert.Single(request.WorkflowMessages);
		Assert.Equal("caller-instance", granted.Instance.InstanceId);
		Assert.Equal("caller-execution", granted.Instance.ExecutionId);
		Assert.Equal(31, Assert.IsType<EntityLockGrantedRecord>(granted.Event).TaskScheduledId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockRequest_SingletonSet_GrantsImmediately()
	{
		WorkflowCheckpointRequest request = await DispatchAsync("@counter@a", LockRequest(["@counter@a"]));

		Assert.IsType<EntityLockGrantedRecord>(Assert.Single(request.WorkflowMessages).Event);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GrantedLock_IsCarriedIntoTheNextGeneration_AndPublishedAsItsHolder()
	{
		// Every batch rotates, so a lock that did not ride into the seed would be forgotten on the very next
		// message — the section would silently end without anyone releasing it.
		WorkflowCheckpointRequest request = await DispatchAsync("@counter@a", LockRequest(["@counter@a"]));

		Assert.NotNull(request.NewExecution);
		EntityLockRequestedRecord held = Assert.Single(request.NewExecution.SeedState.NewEvents.OfType<EntityLockRequestedRecord>());
		Assert.Equal("caller-instance", held.ReplyToInstanceId);
		Assert.Contains(EntityStatusTokens.LOCKED_BY + "caller-instance", request.CustomStatus, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockRequest_WhileHeldByAnother_IsDeferredWithADelayRatherThanRefused()
	{
		// Refusing would push retry onto the caller and livelock; deferring without a delay would spin the entity
		// against its own inbox. The delay is the assertion that matters.
		DateTime before = DateTime.UtcNow;
		WorkflowCheckpointRequest request = await DispatchAsync(
			"@counter@a",
			LockRequest(["@counter@a"], replyTo: "other-caller", taskId: 55),
			heldBy: "caller-instance");

		WorkflowMessage deferred = Assert.Single(request.WorkflowMessages);
		Assert.Equal("@counter@a", deferred.Instance.InstanceId);
		EntityLockRequestedRecord again = Assert.IsType<EntityLockRequestedRecord>(deferred.Event);
		Assert.Equal("other-caller", again.ReplyToInstanceId);
		AssertDeferredIntoTheFuture(again.DeliverAt, before);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockRequest_FromTheHolderItself_IsReentrantRatherThanADeadlock()
	{
		// A redelivered request — after a lease lapsed mid-chain, say — must not deadlock the holder against
		// itself.
		WorkflowCheckpointRequest request = await DispatchAsync(
			"@counter@a",
			LockRequest(["@counter@a"]),
			heldBy: "caller-instance");

		Assert.IsType<EntityLockGrantedRecord>(Assert.Single(request.WorkflowMessages).Event);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Call_FromTheLockHolder_IsAdmitted()
	{
		WorkflowCheckpointRequest request = await DispatchAsync(
			"@counter@a",
			CallFrom("caller-instance", taskId: 61),
			heldBy: "caller-instance");

		Assert.IsType<EntityCallCompletedRecord>(Assert.Single(request.WorkflowMessages).Event);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Call_FromAnyoneElse_IsDeferredWithADelay()
	{
		// This is the exclusion the lock exists to provide. Note it is deferred, NOT failed: the caller is parked
		// on a reply and would rather wait for the section to end than be told no.
		DateTime before = DateTime.UtcNow;
		WorkflowCheckpointRequest request = await DispatchAsync(
			"@counter@a",
			CallFrom("someone-else", taskId: 62),
			heldBy: "caller-instance");

		EntityCallScheduledRecord deferred = Assert.IsType<EntityCallScheduledRecord>(Assert.Single(request.WorkflowMessages).Event);
		Assert.Equal("someone-else", deferred.ReplyToInstanceId);
		AssertDeferredIntoTheFuture(deferred.DeliverAt, before);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Signal_ToALockedEntity_IsDeferredEvenFromTheHolder()
	{
		// A signal carries no sender, so it cannot be attributed to the holder. That is precisely why a workflow
		// inside a critical section must call rather than signal — and the constraint is worth pinning, because
		// getting it wrong looks like a signal that simply never arrives.
		DateTime before = DateTime.UtcNow;
		WorkflowCheckpointRequest request = await DispatchAsync(
			"@counter@a",
			new WorkflowMessage { Event = new EventRaisedRecord { EventId = -1, Name = "add", Input = "1" }, Instance = EntityInstance("@counter@a") },
			heldBy: "caller-instance");

		EventRaisedRecord deferred = Assert.IsType<EventRaisedRecord>(Assert.Single(request.WorkflowMessages).Event);
		AssertDeferredIntoTheFuture(deferred.DeliverAt, before);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Release_FromTheHolder_EndsTheSection()
	{
		WorkflowCheckpointRequest request = await DispatchAsync(
			"@counter@a",
			new WorkflowMessage { Event = new EntityLockReleasedRecord { EventId = -1, LockedBy = "caller-instance" }, Instance = EntityInstance("@counter@a") },
			heldBy: "caller-instance");

		Assert.NotNull(request.NewExecution);
		Assert.Empty(request.NewExecution.SeedState.NewEvents.OfType<EntityLockRequestedRecord>());
		Assert.DoesNotContain(EntityStatusTokens.LOCKED_BY, request.CustomStatus, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Release_FromSomeoneWhoIsNotTheHolder_IsIgnored()
	{
		// A stale release — from a caller whose lock already lapsed and was reclaimed — must not free a section
		// its successor is now relying on.
		WorkflowCheckpointRequest request = await DispatchAsync(
			"@counter@a",
			new WorkflowMessage { Event = new EntityLockReleasedRecord { EventId = -1, LockedBy = "a-previous-holder" }, Instance = EntityInstance("@counter@a") },
			heldBy: "caller-instance");

		Assert.NotNull(request.NewExecution);
		Assert.Single(request.NewExecution.SeedState.NewEvents.OfType<EntityLockRequestedRecord>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ForceRelease_MatchingTheHolder_EndsTheSection()
	{
		WorkflowCheckpointRequest request = await DispatchAsync(
			"@counter@a",
			new WorkflowMessage { Event = new EntityLockForceReleasedRecord { EventId = -1, LockedBy = "caller-instance", Reason = "stuck" }, Instance = EntityInstance("@counter@a") },
			heldBy: "caller-instance");

		Assert.NotNull(request.NewExecution);
		Assert.Empty(request.NewExecution.SeedState.NewEvents.OfType<EntityLockRequestedRecord>());
		Assert.DoesNotContain(EntityStatusTokens.LOCKED_BY, request.CustomStatus, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ForceRelease_FromAStaleHolder_IsIgnored()
	{
		// The same identity check as an ordinary release: a force-release targeting an operator's stale read of
		// who held the lock must not steal a section a legitimate, newer holder is now relying on.
		WorkflowCheckpointRequest request = await DispatchAsync(
			"@counter@a",
			new WorkflowMessage { Event = new EntityLockForceReleasedRecord { EventId = -1, LockedBy = "a-previous-holder", Reason = "stuck" }, Instance = EntityInstance("@counter@a") },
			heldBy: "caller-instance");

		Assert.NotNull(request.NewExecution);
		Assert.Single(request.NewExecution.SeedState.NewEvents.OfType<EntityLockRequestedRecord>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockEntities_SortsAndDeduplicatesTheSet()
	{
		// The entire deadlock-freedom argument. Two workflows locking {a,b} and {b,a} must acquire in the same
		// order; an unsorted set passes every single-caller test and deadlocks only under contention.
		ReplayWorkflowRunContext context = NewContext();

		_ = context.LockEntities(["@counter@c", "@counter@a", "@counter@c", "@counter@b"]);

		LockEntitiesAction action = Assert.IsType<LockEntitiesAction>(Assert.Single(context.PendingActions));
		Assert.Equal(["@counter@a", "@counter@b", "@counter@c"], action.InstanceIds);
		await Task.CompletedTask.ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockEntities_GrantResolvesTheScope_AndDisposingItReleasesEveryEntity()
	{
		ReplayWorkflowRunContext context = NewContext();
		Task<IAsyncDisposable> pending = context.LockEntities(["@counter@a", "@counter@b"]);
		int taskId = Assert.Single(context.PendingActions).Id;

		context.HandleEntityLockGrantedEvent(new EntityLockGrantedRecord { EventId = -1, TaskScheduledId = taskId });
		IAsyncDisposable scope = await pending.WaitAsync(_assertionTimeout, TestContext.Current.CancellationToken).ConfigureAwait(true);

		await scope.DisposeAsync().ConfigureAwait(true);

		// Both actions stand: the lock request is history the release is paired against, not something the release
		// supersedes. Asserting on the whole list is what pins that the release is *added* rather than substituted.
		ReleaseEntityLocksAction release = Assert.IsType<ReleaseEntityLocksAction>(Assert.Single(context.PendingActions.OfType<ReleaseEntityLocksAction>()));
		Assert.Equal(["@counter@a", "@counter@b"], release.InstanceIds);
		Assert.Equal(2, context.PendingActions.Count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockEntities_DisposingTheScopeTwice_ReleasesOnce()
	{
		// `await using` plus an explicit release is a shape authors write, and a second release would be a second
		// action — a history divergence rather than a harmless repeat.
		ReplayWorkflowRunContext context = NewContext();
		Task<IAsyncDisposable> pending = context.LockEntities(["@counter@a"]);
		int taskId = Assert.Single(context.PendingActions).Id;
		context.HandleEntityLockGrantedEvent(new EntityLockGrantedRecord { EventId = -1, TaskScheduledId = taskId });
		IAsyncDisposable scope = await pending.WaitAsync(_assertionTimeout, TestContext.Current.CancellationToken).ConfigureAwait(true);

		await scope.DisposeAsync().ConfigureAwait(true);
		await scope.DisposeAsync().ConfigureAwait(true);

		_ = Assert.Single(context.PendingActions.OfType<ReleaseEntityLocksAction>());
		Assert.Equal(2, context.PendingActions.Count);
	}

	[Theory]
	[InlineData("not-an-entity")]
	[InlineData("@@blank-name")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockEntities_ANonEntityId_IsRejected(string instanceId)
	{
		ReplayWorkflowRunContext context = NewContext();

		// Bounded deliberately. A validation gap here does not throw a different exception — it parks an awaiter
		// nothing will ever resolve, so an unbounded assertion would hang the run instead of reporting the gap.
		await Assert.ThrowsAsync<ArgumentException>(
			() => context.LockEntities([instanceId]).WaitAsync(_assertionTimeout, TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockEntities_AnEmptySet_IsRejected()
	{
		ReplayWorkflowRunContext context = NewContext();

		await Assert.ThrowsAsync<ArgumentException>(() => context.LockEntities([])).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockRequest_ToAnUnregisteredEntity_IsFailedRatherThanLeavingTheCallerBlocked()
	{
		// A lock parks its caller exactly as a call does, so the park path owes it an answer for the same reason —
		// and the failure mode is worse, because a workflow stuck inside a critical section it never entered also
		// never releases the entities ahead of it in the chain.
		WorkflowCheckpointRequest request = await DispatchAsync("@missing@k", LockRequest(["@missing@k"]), registered: false);

		Assert.Null(request.NewExecution);
		EntityCallFailedRecord reply = Assert.IsType<EntityCallFailedRecord>(Assert.Single(request.WorkflowMessages).Event);
		Assert.Equal(31, reply.TaskScheduledId);
		Assert.Equal("caller-instance", Assert.Single(request.WorkflowMessages).Instance.InstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockRequest_RejectedByALaterEntity_UnlocksTheOneAlreadyTaken()
	{
		// The caller is only told the request failed, so it never gets a scope to dispose. Without a release from the
		// rejecting entity, the one ahead of it stays locked for good.
		WorkflowCheckpointRequest first = await DispatchAsync("@counter@a", LockRequest(["@counter@a", "@missing@b"]));
		WorkflowCheckpointRequest rejected = await DispatchAsync("@missing@b", Assert.Single(first.WorkflowMessages), registered: false);

		WorkflowMessage release = Assert.Single(rejected.WorkflowMessages, static message => message.Event is EntityLockReleasedRecord);
		Assert.Equal("@counter@a", release.Instance.InstanceId);
		WorkflowMessage reply = Assert.Single(rejected.WorkflowMessages, static message => message.Event is EntityCallFailedRecord);
		Assert.Equal("caller-instance", reply.Instance.InstanceId);

		WorkflowCheckpointRequest freed = await DispatchAsync("@counter@a", release, heldBy: "caller-instance");

		Assert.NotNull(freed.NewExecution);
		Assert.Empty(freed.NewExecution.SeedState.NewEvents.OfType<EntityLockRequestedRecord>());
		Assert.DoesNotContain(EntityStatusTokens.LOCKED_BY, freed.CustomStatus, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockRequest_Rejected_ReleasesOnlyTheEntitiesAheadOfTheRejectingOne(int rejecting)
	{
		string[] lockSet = ["@missing@a", "@missing@b", "@missing@c"];
		WorkflowCheckpointRequest request = await DispatchAsync(lockSet[rejecting], LockRequest(lockSet), registered: false);

		// In the caller's name, so an entity somebody else has taken since ignores it.
		Assert.Equal(
			lockSet.Take(rejecting),
			request.WorkflowMessages
				.Where(static message => message.Event is EntityLockReleasedRecord { LockedBy: "caller-instance" })
				.Select(static message => message.Instance.InstanceId));
		Assert.Equal(rejecting + 1, request.WorkflowMessages.Count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockRequest_RejectedAfterAnEntityHeldForAnEarlierRequest_LeavesThatSectionAlone()
	{
		// The rejected request did not take that entity, so ending the earlier section would strip it of its exclusion.
		WorkflowCheckpointRequest first = await DispatchAsync("@counter@a", LockRequest(["@counter@a", "@missing@b"]), heldBy: "caller-instance");
		WorkflowMessage forwarded = Assert.Single(first.WorkflowMessages);
		Assert.Equal("@missing@b", forwarded.Instance.InstanceId);

		WorkflowCheckpointRequest rejected = await DispatchAsync("@missing@b", forwarded, registered: false);

		Assert.IsType<EntityCallFailedRecord>(Assert.Single(rejected.WorkflowMessages).Event);
	}

	[Theory]
	[InlineData("caller-execution", 1)]
	[InlineData("next-execution", 31)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockRequest_ThroughAnEntityHeldForNoOtherLiveRequest_ForwardsTheWholeSet(string executionId, int taskId)
	{
		// The same request again, or a lock an earlier execution left behind: nobody else will ever release either, so a
		// rejection further along has to.
		WorkflowCheckpointRequest request = await DispatchAsync(
			"@counter@a",
			LockRequest(["@counter@a", "@counter@b"], taskId: taskId, executionId: executionId),
			heldBy: "caller-instance");

		EntityLockRequestedRecord onward = Assert.IsType<EntityLockRequestedRecord>(Assert.Single(request.WorkflowMessages).Event);
		Assert.Equal(["@counter@a", "@counter@b"], onward.LockSet);
	}

	private static void AssertDeferredIntoTheFuture(DateTime? deliverAt, DateTime before)
	{
		Assert.NotNull(deliverAt);
		Assert.True(
			deliverAt.Value > before + (_deferralInterval / 2),
			$"Expected the deferral to land at least {_deferralInterval / 2} after {before:O}, but it was {deliverAt.Value:O}.");
	}

	private static WorkflowInstanceId EntityInstance(string instanceId) => new() { InstanceId = instanceId, ExecutionId = "e-1" };

	private static ReplayWorkflowRunContext NewContext()
		=> new(new WorkflowInstanceId { InstanceId = "caller-instance", ExecutionId = "caller-execution" }, new Serializing.JsonPayloadSerializer());

	private static WorkflowMessage LockRequest(string[] lockSet, string replyTo = "caller-instance", int taskId = 31, string executionId = "caller-execution") => new()
	{
		Event = new EntityLockRequestedRecord
		{
			EventId = -1,
			LockSet = lockSet,
			ReplyToInstanceId = replyTo,
			ReplyToExecutionId = executionId,
			TaskScheduledId = taskId,
		},
		Instance = EntityInstance(lockSet[0]),
	};

	private static WorkflowMessage CallFrom(string replyTo, int taskId) => new()
	{
		Event = new EntityCallScheduledRecord
		{
			EventId = taskId,
			InstanceId = "@counter@a",
			Name = "add",
			Input = "1",
			ReplyToInstanceId = replyTo,
			ReplyToExecutionId = "caller-execution",
		},
		Instance = EntityInstance("@counter@a"),
	};

	private static Func<TimeSpan, CancellationToken, Task<WorkflowWorkItem?>> FetchOnce(WorkflowWorkItem item)
	{
		int served = 0;
		return (_, _) => Task.FromResult(Interlocked.Exchange(ref served, 1) == 0 ? item : null);
	}

	private static async Task<WorkflowCheckpointRequest> DispatchAsync(string instanceId, WorkflowMessage message, string? heldBy = null, bool registered = true)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		WorkflowReplayState replayState = new();
		replayState.AddEvent(
			new ExecutionStartedRecord
			{
				EventId = -1,
				Name = "counter",
				Version = string.Empty,
				Input = "{}",
				Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = "e-1" },
			},
			isNewEvent: false);

		if (heldBy is not null)
		{
			replayState.AddEvent(
				new EntityLockRequestedRecord
				{
					EventId = -1,
					LockSet = [instanceId],
					ReplyToInstanceId = heldBy,
					ReplyToExecutionId = "caller-execution",
					TaskScheduledId = 1,
				},
				isNewEvent: false);
		}

		RegisteredInstanceCatalog<EntityDefinition> catalog = new();
		if (registered)
		{
			catalog.Add(new InstanceFactory<EntityDefinition>("counter", version: null, _ => new Responder()));
		}

		TaskCompletionSource<WorkflowCheckpointRequest> first = new();
		using EntityDispatcher dispatcher = new(
			"entities",
			FetchOnce(new WorkflowWorkItem
			{
				InstanceId = instanceId,
				ExecutionId = "e-1",
				LockedUntilUtc = DateTime.MaxValue,
				ReplayState = replayState,
				NewMessages = [message],

				// DequeueCount exceeding MaxDeliveryAttempts (10 by default, so 11 here) when the entity is
				// deliberately unregistered, so the batch parks instead of being retried — otherwise this would
				// only ever exercise the retry path.
				DequeueCount = registered ? 0 : 11,
			}),
			request =>
			{
				first.TrySetResult(request);
				return Task.CompletedTask;
			},
			catalog)
		{
			DeferredMessageRetryInterval = _deferralInterval,
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowCheckpointRequest result = await first.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		return result;
	}

	private sealed class Responder : EntityDefinition
	{
		public override Task<EntityOperationResult> RunOperation(EntityOperationContext context)
			=> Task.FromResult(new EntityOperationResult { State = "{}", Result = "\"ok\"" });
	}
}
