// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlLockOrderTests
{
	#region Send

	/// <summary>
	/// A key that is absent when the send reaches it, and appears while the send waits for a larger one, is not waited for out of
	/// order: when another transaction holds it, the send discards what it did and starts over, which waits for that key first.
	/// While it waits nothing of the call is visible, and when the holder lets go it completes and tells the key of the message.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_KeyCreatedWhileTheCallWaitsAndHeldByAnotherTransaction_WaitsForItHoldingNothingThenCompletesAndUpdatesItsVisibility()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		LateKeyOutcome outcome = await SendWhileAKeyAppearsAsync(anotherTransactionHoldsTheKey: true, ct).ConfigureAwait(true);

		BlockedObservation blocked = RequireBlocked(outcome);

		// While it waited, nothing of the call was visible, and neither instance's visibility had moved.
		Assert.Equal(0L, blocked.EventMessages);
		Assert.Equal(outcome.HeldBefore, blocked.Held);
		Assert.Equal(outcome.LateBefore, blocked.Late);

		// When the holder let go the call completed, with both messages, and the key that appeared learned of them.
		Assert.Null(outcome.Abort);
		Assert.Equal(2L, outcome.EventMessages);
		Assert.NotEqual(outcome.LateBefore, outcome.LateAfter);
		Assert.Equal(outcome.EventAt, outcome.LateAfter.VisibleAt);
		Assert.Equal(outcome.EventAt, outcome.LateAfter.PendingAt);
		Assert.Equal(outcome.EventAt, outcome.HeldAfter.VisibleAt);
	}

	/// <summary>
	/// The send that waits for the key that appeared holds nothing: the row it took before it met that key, with the rows of the
	/// attempt it discarded, is free again while it waits, and the call still completes afterwards.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_KeyCreatedWhileTheCallWaitsAndHeldByAnotherTransaction_ReleasesTheRowsOfTheDiscardedAttemptWhileItWaits()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		LateKeyOutcome outcome = await SendWhileAKeyAppearsAsync(anotherTransactionHoldsTheKey: true, ct).ConfigureAwait(true);

		BlockedObservation blocked = RequireBlocked(outcome);

		Assert.True(blocked.HeldRowFree, "The send still holds the row it took before it met the late key, while it waits for that key: the discarded attempt was not rolled back.");
		Assert.Null(outcome.Abort);
		Assert.Equal(2L, outcome.EventMessages);
	}

	/// <summary>The same call, when nobody holds the key that appeared, takes it and tells it of the message.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_KeyCreatedWhileTheCallWaitsAndFree_SucceedsAndUpdatesItsVisibility()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		LateKeyOutcome outcome = await SendWhileAKeyAppearsAsync(anotherTransactionHoldsTheKey: false, ct).ConfigureAwait(true);

		Assert.Null(outcome.Abort);
		Assert.Equal(2L, outcome.EventMessages);

		// The key that appeared was created after the call reached its place in the order, so that only the catch-up for late
		// keys can have told it of the message: its visibility moved back to the time of the message.
		Assert.NotEqual(outcome.LateBefore, outcome.LateAfter);
		Assert.Equal(outcome.EventAt, outcome.LateAfter.VisibleAt);
		Assert.Equal(outcome.EventAt, outcome.LateAfter.PendingAt);
	}

	/// <summary>A send that starts an instance and loses the insert to another transaction's insert of the same id waits for it, and then holds that row: the key is not skipped.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_BootstrapLosingTheInsertRace_HoldsTheWinnersRowAndUpdatesIt()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string key = $"race-{Guid.NewGuid():N}";
		string winnerExecutionId = Guid.NewGuid().ToString("N");
		string loserExecutionId = Guid.NewGuid().ToString("N");
		DateTime eventAt = PastInstant();
		Task? call = null;
		try
		{
			RawSession winner = await OpenSessionAsync(ct).ConfigureAwait(true);
			await using (winner.ConfigureAwait(true))
			{
				await InsertInstanceAsync(winner, key, winnerExecutionId, ct).ConfigureAwait(true);

				Task send = Store.SendMessagesAsync([StartMessage(key, loserExecutionId, eventAt)], ct);
				call = send;
				int? backend = await WaitUntilBlockedAsync(send, SEND_PROCEDURE, winner.ProcessId, ct).ConfigureAwait(true);
				Assert.True(backend is not null, "The send finished without waiting for the uncommitted insert of the instance it starts.");

				await winner.CommitAsync(ct).ConfigureAwait(true);
				await send.WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS), ct).ConfigureAwait(true);
			}
		}
		finally
		{
			await ObserveAsync(call).ConfigureAwait(true);
		}

		// The row that stands is the winner's, and nothing of the loser's bootstrap was written beside it.
		Assert.Equal(winnerExecutionId, await ScalarStringAsync("SELECT CURRENT_EXECUTION_ID FROM WORKFLOW.INSTANCES WHERE HUB = @hub AND INSTANCE_ID = @id", key, ct).ConfigureAwait(true));
		Assert.Equal(1L, await CountAsync("SELECT COUNT(*) FROM WORKFLOW.EXECUTIONS WHERE HUB = @hub AND INSTANCE_ID = @id", key, ct).ConfigureAwait(true));

		// The call held the winner's row and recomputed it, so the instance learned of the message: the key was not skipped.
		Assert.Equal(1L, await CountAsync("SELECT COUNT(*) FROM WORKFLOW.MESSAGES WHERE HUB = @hub AND TARGET_INSTANCE_ID = @id", key, ct).ConfigureAwait(true));
		Visibility visibility = await ReadVisibilityAsync(key, ct).ConfigureAwait(true);
		Assert.Equal(eventAt, visibility.PendingAt);
		Assert.Equal(eventAt, visibility.VisibleAt);
	}

	/// <summary>
	/// A send takes the rows of its targets in ascending order whatever the order it was given them in. Nine targets are given in
	/// descending order and the call waits at the fifth, which a raw session holds: it must hold the four smaller targets and none of
	/// the four larger ones. A statement that took the rows in the order given, or in any order but ascending, would leave a different set
	/// held; if the order were arbitrary, exactly this set would come out in about one case in 630.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_TargetsGivenDescending_AreLockedInAscendingOrder()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string prefix = $"order-{Guid.NewGuid():N}";
		string[] ids = [.. Enumerable.Range(0, ORDERED_SEND_TARGETS).Select(index => $"{prefix}-{index}")];
		await AssertAscendingAsync(ids, ct).ConfigureAwait(true);
		foreach (string instanceId in ids)
		{
			await Store.CreateWorkflowAsync(NewCreateRequest(instanceId), ct).ConfigureAwait(true);
		}

		Task? call = null;
		try
		{
			RawSession holder = await OpenSessionAsync(ct).ConfigureAwait(true);
			await using (holder.ConfigureAwait(true))
			{
				await HoldInstanceAsync(holder, ids[4], ct).ConfigureAwait(true);

				DateTime eventAt = PastInstant();
				List<WorkflowOutboundMessage> descending = [.. Enumerable.Reverse(ids).Select(id => EventMessage(id, eventAt))];
				Task send = Store.SendMessagesAsync(descending, ct);
				call = send;
				int? backend = await WaitUntilBlockedAsync(send, SEND_PROCEDURE, holder.ProcessId, ct).ConfigureAwait(true);
				Assert.True(backend is not null, "The send finished without waiting for the row a raw session holds.");

				// The call holds the four smaller keys, waits at the held fifth, and has not reached the four larger ones.
				string[] free = await FreeInstancesAsync(ids, ct).ConfigureAwait(true);
				Assert.Equal(ids[5..], free);

				await holder.CommitAsync(ct).ConfigureAwait(true);
				await send.WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS), ct).ConfigureAwait(true);
			}
		}
		finally
		{
			await ObserveAsync(call).ConfigureAwait(true);
		}
	}

	#endregion

	#region Complete step

	/// <summary>A step completion that has to wait for its instance's row has not taken the step row yet, so a routine that holds the instance row and then deletes the step cannot wait for the completion.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CompleteStep_WaitingForTheInstanceRow_HoldsNoStepRow()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = $"step-{Guid.NewGuid():N}";
		WorkflowClaim claim = await CreateAndClaimAsync(instanceId, WorkflowWorkItemKind.Workflow, ct).ConfigureAwait(true);
		await Store.CheckpointWorkflowAsync(
			BuildCheckpoint(claim, workflowMessages: [], stepMessages: [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = STEP_SCHEDULED_PAYLOAD }], customStatus: null),
			ct).ConfigureAwait(true);
		StepClaim step = await Store.TryClaimStepAsync(TimeSpan.FromSeconds(CLAIM_TIMEOUT_SECONDS), ct).ConfigureAwait(true)
			?? throw new InvalidOperationException("Setup meant to claim the step it had just scheduled.");

		Task? call = null;
		try
		{
			RawSession holder = await OpenSessionAsync(ct).ConfigureAwait(true);
			await using (holder.ConfigureAwait(true))
			{
				await HoldInstanceAsync(holder, instanceId, ct).ConfigureAwait(true);

				StepCompletion completion = new()
				{
					MessageId = step.MessageId,
					LockToken = step.LockToken,
					Response = new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = STEP_COMPLETED_PAYLOAD },
				};
				Task complete = Store.CompleteStepAsync(completion, ct);
				call = complete;
				int? backend = await WaitUntilBlockedAsync(complete, COMPLETE_STEP_PROCEDURE, holder.ProcessId, ct).ConfigureAwait(true);
				Assert.True(backend is not null, "The completion finished without waiting for the instance row a raw session holds.");

				bool stepRowFree = await IsFreeAsync(
					"SELECT 1 FROM WORKFLOW.STEP_MESSAGES WHERE HUB = @hub AND MESSAGE_ID = @id FOR UPDATE NOWAIT",
					parameters =>
					{
						_ = parameters.AddWithValue("hub", _hub);
						_ = parameters.AddWithValue("id", Guid.Parse(step.MessageId));
					},
					ct).ConfigureAwait(true);
				Assert.True(stepRowFree, "The completion holds the step row while it waits for the instance row.");

				await holder.CommitAsync(ct).ConfigureAwait(true);
				await complete.WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS), ct).ConfigureAwait(true);
			}
		}
		finally
		{
			await ObserveAsync(call).ConfigureAwait(true);
		}

		Assert.Equal(0L, await CountAsync("SELECT COUNT(*) FROM WORKFLOW.STEP_MESSAGES WHERE HUB = @hub AND INSTANCE_ID = @id", instanceId, ct).ConfigureAwait(true));
	}

	#endregion

	#region Checkpoint

	/// <summary>A checkpoint takes its own row in the same ascending pass as its targets: a target that sorts before it is taken first, and its own row is not yet held while the call waits there.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_TargetSortingBeforeItsOwnInstance_IsTakenFirst_AndTheOwnRowIsNotYetHeld()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		string ownId = $"zulu-{Guid.NewGuid():N}";
		string targetId = $"alpha-{Guid.NewGuid():N}";
		await AssertAscendingAsync(targetId, ownId, ct).ConfigureAwait(true);

		bool ownRowFree = await CheckpointWhileATargetIsHeldAsync(ownId, targetId, ct).ConfigureAwait(true);

		Assert.True(ownRowFree, "The checkpoint holds its own row while it waits for a target that sorts before it.");
	}

	/// <summary>The same checkpoint, when its own row sorts before the target it waits for, holds its own row by then.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_TargetSortingAfterItsOwnInstance_IsTakenAfterTheOwnRow()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		string ownId = $"alpha-{Guid.NewGuid():N}";
		string targetId = $"zulu-{Guid.NewGuid():N}";
		await AssertAscendingAsync(ownId, targetId, ct).ConfigureAwait(true);

		bool ownRowFree = await CheckpointWhileATargetIsHeldAsync(ownId, targetId, ct).ConfigureAwait(true);

		Assert.False(ownRowFree, "The checkpoint does not hold its own row while it waits for a target that sorts after it.");
	}

	/// <summary>
	/// A checkpoint that meets, after its pass, a key that appeared meanwhile and that another transaction holds, discards what it
	/// did and starts over, which waits for that key first, holding nothing: neither its own row, which the fence took, nor the
	/// target it had taken is held while it waits. When the holder lets go it completes, and the key that appeared learns of its
	/// message.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_KeyCreatedWhileTheCallWaitsAndHeldByAnotherTransaction_WaitsForItHoldingNothingThenCompletes()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		LateKeyOutcome outcome = await CheckpointWhileAKeyAppearsAsync(ct).ConfigureAwait(true);

		BlockedObservation blocked = RequireBlocked(outcome);

		Assert.Equal(0L, blocked.EventMessages);
		Assert.Equal(outcome.HeldBefore, blocked.Held);
		Assert.Equal(outcome.LateBefore, blocked.Late);
		Assert.True(blocked.OwnRowFree, "The checkpoint still holds its own row while it waits for the late key: the discarded attempt was not rolled back.");
		Assert.True(blocked.HeldRowFree, "The checkpoint still holds the target it took before it met the late key, while it waits for that key.");

		Assert.Null(outcome.Abort);
		Assert.Equal(2L, outcome.EventMessages);
		Assert.NotEqual(outcome.LateBefore, outcome.LateAfter);
		Assert.Equal(outcome.EventAt, outcome.LateAfter.VisibleAt);
		Assert.Equal(outcome.EventAt, outcome.LateAfter.PendingAt);
	}

	#endregion
}
