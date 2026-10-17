// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves, with raw PostgreSQL sessions that hold rows while the store's calls wait for them, the order in which the schema's
/// write routines take their row locks, and how a call ends when it meets a row it cannot wait for.
/// </summary>
/// <remarks>
/// <para>
/// Every test follows one shape. A raw session holds a row, the call under test is started through the store, and the test
/// waits until the call's own backend is blocked by that session, found through <c>pg_stat_activity</c> and
/// <c>pg_blocking_pids</c> by the application name of this class's data source, before it looks at anything: a probe made
/// earlier would find the rows free because the call had not got there yet, and a test that passes for that reason proves
/// nothing. The call is then released, and the test reads what it left. Every wait is bounded, every session is disposed
/// before the test ends, and a call still running then is awaited so that nothing is left behind.
/// </para>
/// <para>
/// Row locks are probed from a third session with <c>FOR UPDATE NOWAIT</c> or <c>FOR UPDATE SKIP LOCKED</c>, which never
/// wait and which the probe rolls back before the held row is released, so that the probe cannot hold a row the call needs.
/// </para>
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is fixed and literal; every value is parameterized.")]
public sealed class PostgreSqlLockOrderTests(PostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	private const string WORKFLOW_NAME = "LockOrderWorkflow";
	private const string ENTITY_TYPE_NAME = "LockOrderEntity";
	private const string VERSION = "1.0";
	private const string START_PAYLOAD = """{"eventType":"ExecutionStarted"}""";
	private const string EVENT_PAYLOAD = """{"eventType":"EventRaised","probe":"lock-order"}""";
	private const string STEP_SCHEDULED_PAYLOAD = """{"eventType":"StepScheduled"}""";
	private const string STEP_COMPLETED_PAYLOAD = """{"eventType":"StepCompleted"}""";

	private const string LOCK_NOT_AVAILABLE_SQL_STATE = "55P03";

	private const string SEND_PROCEDURE = "SP_SEND_MESSAGES";
	private const string CHECKPOINT_PROCEDURE = "SP_CHECKPOINT_WORKFLOW";
	private const string COMPLETE_STEP_PROCEDURE = "SP_COMPLETE_STEP";
	private const string DELETE_HUB_PROCEDURE = "SP_DELETE_HUB";
	private const string DEADLOCK_SQL_STATE = "40P01";

	private const int WAIT_SECONDS = 30;
	private const int POLL_MILLISECONDS = 25;
	private const int CLAIM_TIMEOUT_SECONDS = 10;
	private const int MAX_POOL_SIZE = 20;
	private const int ORDERED_SEND_TARGETS = 9;
	private const int CHECKPOINT_PLAIN_TARGETS = 8;

	private NpgsqlDataSource? _dataSource;
	private PostgreSqlWorkflowStore? _store;
	private string _applicationName = string.Empty;
	private string _hub = string.Empty;

	/// <summary>The visibility columns of an instance, which a call that touched the instance moves.</summary>
	/// <param name="PendingAt">The earliest undelivered message, or <see langword="null"/>.</param>
	/// <param name="VisibleAt">When the instance can next be claimed, or <see langword="null"/>.</param>
	private sealed record Visibility(DateTime? PendingAt, DateTime? VisibleAt);

	/// <summary>What deleting a hub did while a session that behaves like a checkpoint held one of its instances.</summary>
	/// <param name="ExecutionRowFreeWhileWaiting">Whether the instance's execution row could be taken without waiting while the deletion waited for the instance row.</param>
	/// <param name="UpsertAbort">The error the session's write to the execution row ended with, or <see langword="null"/> when it succeeded.</param>
	/// <param name="DeleteAbort">The error the hub deletion ended with, or <see langword="null"/> when it succeeded.</param>
	/// <param name="RowsLeft">How many rows of the hub, and the hub's own row, remain after both calls.</param>
	private sealed record HubDeleteOutcome(bool ExecutionRowFreeWhileWaiting, Exception? UpsertAbort, Exception? DeleteAbort, long RowsLeft)
	{
		/// <summary>Gets a value indicating whether either call ended in a deadlock.</summary>
		public bool Deadlocked => IsDeadlock(UpsertAbort) || IsDeadlock(DeleteAbort);

		/// <summary>Formats the outcome as the one line the report file gets.</summary>
		public string Describe() => string.Create(
			CultureInfo.InvariantCulture,
			$"LockOrder DeleteHub while a checkpoint holds an instance: execution row free while waiting {ExecutionRowFreeWhileWaiting}; checkpoint write {(UpsertAbort is null ? "done" : UpsertAbort.GetType().Name)}; hub deletion {(DeleteAbort is null ? "done" : DeleteAbort.GetType().Name)}; deadlock {Deadlocked}; rows left {RowsLeft}.");

		private static bool IsDeadlock(Exception? exception)
		{
			PostgresException? postgres = exception as PostgresException ?? exception?.InnerException as PostgresException;
			string? sqlState = (exception as WorkflowStoreException)?.ProviderErrorCode ?? postgres?.SqlState;
			return string.Equals(sqlState, DEADLOCK_SQL_STATE, StringComparison.Ordinal);
		}
	}

	/// <summary>What the rows looked like while a call, which had met a key that appeared during its wait and was held, waited for that key.</summary>
	/// <param name="EventMessages">How many messages of the call were in the hub, as a third session sees it.</param>
	/// <param name="Held">The visibility of the key the first raw session had held, as a third session sees it.</param>
	/// <param name="Late">The visibility of the key that appeared, as a third session sees it.</param>
	/// <param name="HeldRowFree">Whether a <c>FOR UPDATE NOWAIT</c> on the key the first raw session had held took it.</param>
	/// <param name="OwnRowFree">Whether a <c>FOR UPDATE NOWAIT</c> on the row of the instance the call checkpoints took it, or <see langword="null"/> for a send.</param>
	private sealed record BlockedObservation(long EventMessages, Visibility Held, Visibility Late, bool HeldRowFree, bool? OwnRowFree);

	/// <summary>What a call did while a key appeared during its wait, and what the rows looked like before, during the wait for that key, and after.</summary>
	/// <param name="Abort">The exception the call ended with, or <see langword="null"/> when it succeeded.</param>
	/// <param name="WhileBlocked">What the rows looked like while the call waited for the holder of the key that appeared, or <see langword="null"/> when it never waited for it.</param>
	/// <param name="HeldBefore">The visibility of the key the raw session held, before the call.</param>
	/// <param name="HeldAfter">The visibility of the key the raw session held, after the call.</param>
	/// <param name="LateBefore">The visibility of the key that appeared, as created.</param>
	/// <param name="LateAfter">The visibility of the key that appeared, after the call.</param>
	/// <param name="EventMessages">How many messages the call left in the hub.</param>
	/// <param name="EventAt">The availability time the call gave its messages.</param>
	private sealed record LateKeyOutcome(
		Exception? Abort,
		BlockedObservation? WhileBlocked,
		Visibility HeldBefore,
		Visibility HeldAfter,
		Visibility LateBefore,
		Visibility LateAfter,
		long EventMessages,
		DateTime EventAt);

	/// <summary>A raw connection with an open transaction, whose process id the test uses to recognise what it blocks.</summary>
	/// <param name="connection">The open connection, which the session owns from now on.</param>
	private sealed class RawSession(NpgsqlConnection connection) : IAsyncDisposable
	{
		private NpgsqlTransaction? _transaction;

		/// <summary>Gets the process id of the session's backend, once <see cref="BeginAsync"/> has run.</summary>
		public int ProcessId { get; private set; }

		public async Task BeginAsync(CancellationToken cancellationToken)
		{
			NpgsqlCommand command = new("SELECT PG_BACKEND_PID()", connection);
			await using (command.ConfigureAwait(false))
			{
				object? processId = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
				ProcessId = Convert.ToInt32(processId, CultureInfo.InvariantCulture);
			}

			_transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
		}

		public NpgsqlCommand CreateCommand(string sql) => new(sql, connection, _transaction);

		public async Task CommitAsync(CancellationToken cancellationToken)
		{
			if (_transaction is not null)
			{
				await _transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
				await _transaction.DisposeAsync().ConfigureAwait(false);
				_transaction = null;
			}
		}

		public async Task RollbackAsync(CancellationToken cancellationToken)
		{
			if (_transaction is not null)
			{
				await _transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
				await _transaction.DisposeAsync().ConfigureAwait(false);
				_transaction = null;
			}
		}

		public async ValueTask DisposeAsync()
		{
			if (_transaction is not null)
			{
				try
				{
					await _transaction.RollbackAsync().ConfigureAwait(false);
				}
				catch (NpgsqlException)
				{
					// The connection is gone, and with it the transaction and its locks.
				}

				await _transaction.DisposeAsync().ConfigureAwait(false);
				_transaction = null;
			}

			await connection.DisposeAsync().ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		_applicationName = $"lockorder-{Guid.NewGuid():N}";
		NpgsqlConnectionStringBuilder builder = new(fixture.ConnectionString)
		{
			ApplicationName = _applicationName,
			IncludeErrorDetail = true,
			MaxPoolSize = MAX_POOL_SIZE,
		};

		_dataSource = new NpgsqlDataSourceBuilder(builder.ConnectionString).Build();
		_hub = $"lockorder-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStoreOptions options = new()
		{
			HubName = _hub,
			EnableListenNotify = false,

			// Every claim made in setup is held for the whole test.
			LeaseDuration = TimeSpan.FromMinutes(10),
		};

		_store = new PostgreSqlWorkflowStore(_dataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await _store.CreateIfNotExistsAsync().ConfigureAwait(false);
		await _store.StartAsync().ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_store is not null)
		{
			await _store.StopAsync(isForced: true).ConfigureAwait(false);
			await _store.DeleteAsync().ConfigureAwait(false);
			await _store.DisposeAsync().ConfigureAwait(false);
		}

		if (_dataSource is not null)
		{
			await _dataSource.DisposeAsync().ConfigureAwait(false);
		}

		GC.SuppressFinalize(this);
	}

	/// <summary>Gets the store under test. Every SPI member is implemented explicitly, so it is only reachable through the interface.</summary>
	private IWorkflowStore Store => _store!;

	private IWorkflowEntityStore Entities => _store!;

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

	#region Leased instances

	/// <summary>
	/// A message sent to a claimed instance leaves its visibility at the lease expiry, so that it stays out of the range the
	/// claim index is scanned over, and the checkpoint that releases the claim reveals it again from its inbox.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_ToALeasedInstance_KeepsItsVisibilityAtTheLeaseExpiryUntilTheCheckpoint()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = $"leased-{Guid.NewGuid():N}";
		WorkflowClaim claim = await CreateAndClaimAsync(instanceId, WorkflowWorkItemKind.Workflow, ct).ConfigureAwait(true);
		Visibility leased = await ReadVisibilityAsync(instanceId, ct).ConfigureAwait(true);
		DateTime sentAt = PastInstant();

		await Store.SendMessagesAsync([EventMessage(instanceId, sentAt)], ct).ConfigureAwait(true);

		Visibility afterSend = await ReadVisibilityAsync(instanceId, ct).ConfigureAwait(true);
		Assert.Equal(leased.VisibleAt, afterSend.VisibleAt);
		Assert.Equal(sentAt, afterSend.PendingAt);
		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(200), ct).ConfigureAwait(true));

		await Store.CheckpointWorkflowAsync(BuildCheckpoint(claim, workflowMessages: [], stepMessages: [], customStatus: null), ct).ConfigureAwait(true);

		Assert.Equal(sentAt, (await ReadVisibilityAsync(instanceId, ct).ConfigureAwait(true)).VisibleAt);
		WorkflowClaim? next = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(CLAIM_TIMEOUT_SECONDS), ct).ConfigureAwait(true);
		Assert.Equal(instanceId, next?.InstanceId);
	}

	/// <summary>The same rule for a message another instance's checkpoint queues to a claimed instance.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_MessagingALeasedInstance_KeepsItsVisibilityAtTheLeaseExpiry()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string targetId = $"leased-target-{Guid.NewGuid():N}";
		_ = await CreateAndClaimAsync(targetId, WorkflowWorkItemKind.Workflow, ct).ConfigureAwait(true);
		Visibility leased = await ReadVisibilityAsync(targetId, ct).ConfigureAwait(true);
		WorkflowClaim sender = await CreateAndClaimAsync($"leased-sender-{Guid.NewGuid():N}", WorkflowWorkItemKind.Workflow, ct).ConfigureAwait(true);
		DateTime sentAt = PastInstant();

		await Store.CheckpointWorkflowAsync(
			BuildCheckpoint(sender, workflowMessages: [EventMessage(targetId, sentAt)], stepMessages: [], customStatus: null),
			ct).ConfigureAwait(true);

		Visibility after = await ReadVisibilityAsync(targetId, ct).ConfigureAwait(true);
		Assert.Equal(leased.VisibleAt, after.VisibleAt);
		Assert.Equal(sentAt, after.PendingAt);
	}

	/// <summary>The same rule for the decision an approval resolution queues to the instance that asked while it is claimed.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ResolveApproval_OfALeasedInstance_KeepsItsVisibilityAtTheLeaseExpiry()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = $"leased-approval-{Guid.NewGuid():N}";
		string approvalId = Guid.NewGuid().ToString("N");
		WorkflowClaim opening = await CreateAndClaimAsync(instanceId, WorkflowWorkItemKind.Workflow, ct).ConfigureAwait(true);
		DateTime expiresAt = DateTime.UtcNow.AddHours(1);

		await Store.CheckpointWorkflowAsync(
			BuildCheckpoint(opening, workflowMessages: [], stepMessages: [], customStatus: null) with
			{
				Approvals = new WorkflowStoreApprovalChanges
				{
					Opened =
					[
						new WorkflowStoreApprovalOpening
						{
							Approval = new WorkflowApprovalRequest
							{
								ApprovalId = approvalId,
								InstanceId = instanceId,
								ExecutionId = opening.ExecutionId,
								TaskScheduledId = 0,
								GroupName = "operations",
								Description = "Visibility test approval",
								RequestedAt = DateTime.UtcNow,
								ExpiresAt = expiresAt,
							},
							TimeoutMessage = EventMessage(instanceId, expiresAt),
						},
					],
					Closed = [],
				},
			},
			ct).ConfigureAwait(true);
		await Store.SendMessagesAsync([EventMessage(instanceId, PastInstant())], ct).ConfigureAwait(true);
		_ = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(CLAIM_TIMEOUT_SECONDS), ct).ConfigureAwait(true);
		Visibility leased = await ReadVisibilityAsync(instanceId, ct).ConfigureAwait(true);

		WorkflowApprovalResolveResult resolved = await ((IWorkflowApprovalStore)_store!).ResolveApprovalAsync(
			new WorkflowStoreApprovalResolution
			{
				ApprovalId = approvalId,
				Result = new ApprovalResult(ApprovalDecision.Approve),
				Message = EventMessage(instanceId, PastInstant()),
			},
			ct).ConfigureAwait(true);

		Assert.Equal(WorkflowApprovalResolveResult.Accepted, resolved);
		Assert.Equal(leased.VisibleAt, (await ReadVisibilityAsync(instanceId, ct).ConfigureAwait(true)).VisibleAt);
	}

	/// <summary>A checkpoint that carries no lock token is refused as a lost lease, even against an instance nobody has claimed.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_WithANullLockToken_IsRefusedAsALostLease()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		CreateWorkflowRequest request = NewCreateRequest($"unclaimed-{Guid.NewGuid():N}");
		await Store.CreateWorkflowAsync(request, ct).ConfigureAwait(true);

		// The store's checkpoint always carries a token, so the procedure is called directly: the four identity arguments, the
		// NULL token, and NULL for each of the other 32 arguments that have no default.
		NpgsqlCommand command = fixture.DataSource.CreateCommand(
			$"CALL workflow.sp_checkpoint_workflow(@hub, @id, @execution, @created, NULL{string.Concat(Enumerable.Repeat(", NULL", 32))})");
		await using (command.ConfigureAwait(true))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("id", request.InstanceId);
			_ = command.Parameters.AddWithValue("execution", request.ExecutionId);
			_ = command.Parameters.AddWithValue("created", request.ExecutionCreatedAt);

			PostgresException refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(ct)).ConfigureAwait(true);

			Assert.Equal("DT001", refused.SqlState);
		}
	}

	/// <summary>A checkpoint consumes only messages of its own instance: an id of another instance's message fails the call, which applies nothing.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_ConsumingAnotherInstancesMessage_FailsAndDeletesNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string ownId = $"consume-own-{Guid.NewGuid():N}";
		string otherId = $"consume-other-{Guid.NewGuid():N}";
		WorkflowClaim claim = await CreateAndClaimAsync(ownId, WorkflowWorkItemKind.Workflow, ct).ConfigureAwait(true);
		await Store.CreateWorkflowAsync(NewCreateRequest(otherId), ct).ConfigureAwait(true);
		string foreignMessageId = (await ScalarStringAsync(
			"SELECT message_id::text FROM workflow.messages WHERE hub = @hub AND target_instance_id = @id", otherId, ct).ConfigureAwait(true))!;
		WorkflowStoreCheckpoint checkpoint = BuildCheckpoint(claim, workflowMessages: [], stepMessages: [], customStatus: null);

		WorkflowStoreException failed = await Assert.ThrowsAnyAsync<WorkflowStoreException>(() => Store.CheckpointWorkflowAsync(
			checkpoint with { ConsumedMessageIds = [.. checkpoint.ConsumedMessageIds, foreignMessageId] },
			ct)).ConfigureAwait(true);

		Assert.Equal("22023", failed.ProviderErrorCode);
		const string COUNT = "SELECT COUNT(*) FROM workflow.messages WHERE hub = @hub AND target_instance_id = @id";
		Assert.Equal(1L, await CountAsync(COUNT, otherId, ct).ConfigureAwait(true));
		Assert.Equal(1L, await CountAsync(COUNT, ownId, ct).ConfigureAwait(true));
	}

	#endregion

	#region Entity cleanup

	/// <summary>
	/// A checkpoint that holds an empty entity's row for its signal makes the cleanup of that entity pass over it without waiting, and
	/// leaves the entity: no message is left for a deleted entity. The checkpoint messages the entity and eight plain
	/// instances, the entity listed last and the plain ones in descending order, and waits at the fifth plain one, which a raw session
	/// holds. The entity sorts before all of them, so the checkpoint has its row by then if it takes its rows in ascending order. To
	/// leave no room for chance, the test also requires that the call holds exactly the four plain instances before the held one and
	/// none after it, which an arbitrary order would produce in about one case in 500.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EntityCleanup_AfterACheckpointLockedTheEntityForItsSignal_SkipsItAndLeavesTheEntityWithItsSignal()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string parent = $"mid-{Guid.NewGuid():N}";
		string entity = EntityInstanceId.Format("alpha", Guid.NewGuid().ToString("N"));
		string targetPrefix = $"zulu-{Guid.NewGuid():N}";
		string[] targets = [.. Enumerable.Range(0, CHECKPOINT_PLAIN_TARGETS).Select(index => $"{targetPrefix}-{index}")];
		await AssertAscendingAsync([entity, parent, .. targets], ct).ConfigureAwait(true);

		WorkflowClaim claim = await CreateAndClaimAsync(parent, WorkflowWorkItemKind.Workflow, ct).ConfigureAwait(true);
		await SeedEmptyEntityAsync(entity, ct).ConfigureAwait(true);
		foreach (string target in targets)
		{
			await Store.CreateWorkflowAsync(NewCreateRequest(target), ct).ConfigureAwait(true);
		}

		Task? checkpoint = null;
		EntityCleanupApplyResult? result = null;
		bool keyShareFree = false;
		try
		{
			RawSession holder = await OpenSessionAsync(ct).ConfigureAwait(true);
			await using (holder.ConfigureAwait(true))
			{
				// The checkpoint takes the entity (the smallest key), its own row, and the four plain targets before the held one, and then waits.
				await HoldInstanceAsync(holder, targets[4], ct).ConfigureAwait(true);
				DateTime eventAt = PastInstant();
				List<WorkflowOutboundMessage> messages = [.. Enumerable.Reverse(targets).Select(target => EventMessage(target, eventAt)), EntitySignal(entity)];
				Task checkpointCall = Store.CheckpointWorkflowAsync(BuildCheckpoint(claim, workflowMessages: messages, stepMessages: [], customStatus: null), ct);
				checkpoint = checkpointCall;
				int? checkpointBackend = await WaitUntilBlockedAsync(checkpointCall, CHECKPOINT_PROCEDURE, holder.ProcessId, ct).ConfigureAwait(true);
				Assert.True(checkpointBackend is not null, "The checkpoint finished without waiting for the row a raw session holds.");

				string[] free = await FreeInstancesAsync(targets, ct).ConfigureAwait(true);
				Assert.Equal(targets[5..], free);

				// The cleanup finds the row taken, with a lock its own FOR UPDATE conflicts with, and passes over it.
				result = await Entities.ApplyEntityCleanupAsync(new EntityCleanupApplyRequest { InstanceIds = [entity] }, ct)
					.WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS), ct).ConfigureAwait(true);

				// Taken now, while the checkpoint holds the row, and judged at the end, after what matters most: a FOR KEY SHARE, which
				// FOR NO KEY UPDATE allows and FOR UPDATE does not, takes the row at once if the checkpoint's lock is the weaker one.
				keyShareFree = await IsFreeAsync(
					"SELECT 1 FROM WORKFLOW.INSTANCES WHERE HUB = @hub AND INSTANCE_ID = @id FOR KEY SHARE NOWAIT",
					parameters =>
					{
						_ = parameters.AddWithValue("hub", _hub);
						_ = parameters.AddWithValue("id", entity);
					},
					ct).ConfigureAwait(true);
				await holder.CommitAsync(ct).ConfigureAwait(true);
				await checkpointCall.WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS), ct).ConfigureAwait(true);
			}
		}
		finally
		{
			await ObserveAsync(checkpoint).ConfigureAwait(true);
		}

		Assert.DoesNotContain(entity, result!.DeletedInstanceIds, StringComparer.Ordinal);
		Assert.True(await InstanceExistsAsync(entity, ct).ConfigureAwait(true), "The entity was deleted under the signal.");
		Assert.Equal(1L, await CountAsync("SELECT COUNT(*) FROM WORKFLOW.MESSAGES WHERE HUB = @hub AND TARGET_INSTANCE_ID = @id", entity, ct).ConfigureAwait(true));
		Assert.True(keyShareFree, "The checkpoint holds the entity row with FOR UPDATE; its signal needs only FOR NO KEY UPDATE.");
	}

	/// <summary>A cleanup that has deleted an empty entity and not yet committed makes a checkpoint's signal wait, and the signal then creates the entity afresh: the message is never left for a deleted entity.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EntityCleanup_BeforeACheckpointReachedTheEntity_LeavesTheSignalWithAnEntity()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string parent = $"mid-{Guid.NewGuid():N}";
		string entity = EntityInstanceId.Format("alpha", Guid.NewGuid().ToString("N"));
		await AssertAscendingAsync(entity, parent, ct).ConfigureAwait(true);

		WorkflowClaim claim = await CreateAndClaimAsync(parent, WorkflowWorkItemKind.Workflow, ct).ConfigureAwait(true);
		await SeedEmptyEntityAsync(entity, ct).ConfigureAwait(true);
		WorkflowOutboundMessage signal = EntitySignal(entity);
		string signalExecutionId = signal.TargetInstanceBootstrap!.ExecutionId;

		Task? checkpoint = null;
		try
		{
			RawSession cleanup = await OpenSessionAsync(ct).ConfigureAwait(true);
			await using (cleanup.ConfigureAwait(true))
			{
				// The routine itself, inside a transaction that stays open: the entity is deleted, and nothing is committed.
				NpgsqlCommand command = cleanup.CreateCommand("CALL WORKFLOW.SP_APPLY_ENTITY_CLEANUP(@P_HUB, NULL, NULL, NULL, @P_INSTANCE_IDS)");
				await using (command.ConfigureAwait(true))
				{
					_ = command.Parameters.AddWithValue("P_HUB", _hub);
					_ = command.Parameters.AddWithValue("P_INSTANCE_IDS", new[] { entity });
					string[]? deleted = (string[]?)await command.ExecuteScalarAsync(ct).ConfigureAwait(true);
					Assert.Contains(entity, deleted ?? [], StringComparer.Ordinal);
				}

				Task checkpointCall = Store.CheckpointWorkflowAsync(
					BuildCheckpoint(claim, workflowMessages: [signal], stepMessages: [], customStatus: null),
					ct);
				checkpoint = checkpointCall;
				int? backend = await WaitUntilBlockedAsync(checkpointCall, CHECKPOINT_PROCEDURE, cleanup.ProcessId, ct).ConfigureAwait(true);
				Assert.True(backend is not null, "The checkpoint finished without waiting for the cleanup's uncommitted delete of the entity.");

				await cleanup.CommitAsync(ct).ConfigureAwait(true);
				await checkpointCall.WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS), ct).ConfigureAwait(true);
			}
		}
		finally
		{
			await ObserveAsync(checkpoint).ConfigureAwait(true);
		}

		// The signal was queued for an entity that exists: the one its own bootstrap created after the cleanup deleted the old one.
		Assert.True(await InstanceExistsAsync(entity, ct).ConfigureAwait(true), "The signal was queued for a deleted entity.");
		Assert.Equal(signalExecutionId, await ScalarStringAsync("SELECT CURRENT_EXECUTION_ID FROM WORKFLOW.INSTANCES WHERE HUB = @hub AND INSTANCE_ID = @id", entity, ct).ConfigureAwait(true));
		Assert.Equal(1L, await CountAsync("SELECT COUNT(*) FROM WORKFLOW.MESSAGES WHERE HUB = @hub AND TARGET_INSTANCE_ID = @id", entity, ct).ConfigureAwait(true));
	}

	#endregion

	#region Hub deletion

	/// <summary>
	/// Deleting a hub takes the rows of its instances before it removes anything: while a session that behaves like a checkpoint
	/// holds one instance, the deletion waits for it having deleted nothing, so the instance's execution row is still free to take.
	/// A deletion that emptied the tables first would be holding the execution rows it had deleted and not committed.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteHub_WaitingForAnInstanceRowHeldByACheckpoint_HasDeletedNothingYet()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		HubDeleteOutcome outcome = await DeleteHubWhileACheckpointHoldsAnInstanceAsync(ct).ConfigureAwait(true);

		TestReport.Write(outcome.Describe());
		Assert.True(outcome.ExecutionRowFreeWhileWaiting, "The hub deletion holds execution rows it has deleted while it waits for an instance row: it empties the tables before it takes the instance rows.");
	}

	/// <summary>
	/// A checkpoint holds an instance and then upserts that instance's execution row; the hub is deleted meanwhile. Both calls
	/// finish without a deadlock, because the deletion waits at the instance row, before it has deleted any execution row the
	/// checkpoint needs, and the hub is empty afterwards. Where the deletion empties the tables first, the checkpoint waits for the
	/// execution row the deletion removed and has not committed, while the deletion waits for the instance row the checkpoint holds,
	/// and the server ends one of the two with SQLSTATE 40P01.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteHub_WhileACheckpointHoldsAnInstanceAndThenWritesItsExecution_BothFinishWithoutADeadlockAndTheHubIsEmpty()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		HubDeleteOutcome outcome = await DeleteHubWhileACheckpointHoldsAnInstanceAsync(ct).ConfigureAwait(true);

		TestReport.Write(outcome.Describe());
		Assert.False(outcome.Deadlocked, $"The hub deletion and a checkpoint deadlocked: checkpoint write {outcome.UpsertAbort?.Message}; hub deletion {outcome.DeleteAbort?.Message}");
		Assert.True(outcome.UpsertAbort is null, $"The checkpoint's write to its execution failed: {outcome.UpsertAbort}");
		Assert.True(outcome.DeleteAbort is null, $"The hub deletion failed: {outcome.DeleteAbort}");
		Assert.Equal(0L, outcome.RowsLeft);
	}

	/// <summary>
	/// A writer that creates rows of a hub holds the hub's own row until it commits, so a deletion waits for it and then
	/// removes what it wrote. Without that lock the deletion finishes first and the rows outlive their hub.
	/// </summary>
	[Theory]
	[InlineData("create")]
	[InlineData("send")]
	[InlineData("register")]
	[InlineData("key")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteHub_WhileAWriterOfTheHubIsUncommitted_WaitsForItAndRemovesWhatItWrote(string writer)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RawSession session = await OpenSessionAsync(ct).ConfigureAwait(true);
		await using (session.ConfigureAwait(true))
		{
			await WriteToHubAsync(session, writer, ct).ConfigureAwait(true);

			Task delete = Store.DeleteAsync(ct);
			int? waiting = await WaitUntilBlockedAsync(delete, DELETE_HUB_PROCEDURE, session.ProcessId, ct).ConfigureAwait(true);
			await session.CommitAsync(ct).ConfigureAwait(true);
			await delete.ConfigureAwait(true);

			Assert.True(waiting is not null, "The hub deletion finished while the writer had not committed.");
			Assert.Equal(0L, await CountForHubAsync("""
				SELECT (SELECT count(*) FROM workflow.instances WHERE hub = @hub)
					+ (SELECT count(*) FROM workflow.messages WHERE hub = @hub)
					+ (SELECT count(*) FROM workflow.workers WHERE hub = @hub)
					+ (SELECT count(*) FROM workflow.api_keys WHERE hub_name = @hub AND is_active)
				""", ct).ConfigureAwait(true));
		}
	}

	/// <summary>
	/// A writer that saw the hub's row and finds it gone after waiting for the deletion fails with the hub error and leaves
	/// nothing under the name of the deleted hub.
	/// </summary>
	[Theory]
	[InlineData("create", "SP_CREATE_WORKFLOW")]
	[InlineData("send", SEND_PROCEDURE)]
	[InlineData("logs", "SP_APPEND_LOGS")]
	[InlineData("register", "SP_REGISTER_WORKER")]
	[InlineData("key", "SP_CREATE_API_KEY")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AWriterOfAHub_ThatLosesToADeletionOfTheHub_FailsWithTheHubErrorAndLeavesNoRow(string writer, string procedure)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		CreateWorkflowRequest existing = NewCreateRequest("hub-existing");
		await Store.CreateWorkflowAsync(existing, ct).ConfigureAwait(true);

		Task? call = null;
		try
		{
			RawSession deletion = await OpenSessionAsync(ct).ConfigureAwait(true);
			await using (deletion.ConfigureAwait(true))
			{
				NpgsqlCommand delete = deletion.CreateCommand("CALL workflow.sp_delete_hub(@hub)");
				await using (delete.ConfigureAwait(true))
				{
					_ = delete.Parameters.AddWithValue("hub", _hub);
					_ = await delete.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
				}

				Task write = WriteThroughStoreAsync(writer, existing, ct);
				call = write;
				int? backend = await WaitUntilBlockedAsync(write, procedure, deletion.ProcessId, ct).ConfigureAwait(true);
				Assert.True(backend is not null, "The writer did not wait for the hub deletion.");

				await deletion.CommitAsync(ct).ConfigureAwait(true);
				HubNotFoundException error = await Assert.ThrowsAsync<HubNotFoundException>(() => write.WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS), ct)).ConfigureAwait(true);
				Assert.Equal("DT003", error.ProviderErrorCode);
			}
		}
		finally
		{
			await ObserveAsync(call).ConfigureAwait(true);
		}

		Assert.Equal(0L, await CountForHubAsync("""
			SELECT (SELECT count(*) FROM workflow.hubs WHERE name = @hub)
				+ (SELECT count(*) FROM workflow.instances WHERE hub = @hub)
				+ (SELECT count(*) FROM workflow.executions WHERE hub = @hub)
				+ (SELECT count(*) FROM workflow.history WHERE hub = @hub)
				+ (SELECT count(*) FROM workflow.messages WHERE hub = @hub)
				+ (SELECT count(*) FROM workflow.log_streams WHERE hub = @hub)
				+ (SELECT count(*) FROM workflow.log_entries WHERE hub = @hub)
				+ (SELECT count(*) FROM workflow.workers WHERE hub = @hub)
				+ (SELECT count(*) FROM workflow.api_keys WHERE hub_name = @hub AND is_active)
			""", ct).ConfigureAwait(true));
	}

	/// <summary>A writer that never saw a row for its hub is not refused: a client need not register the hub before it writes.</summary>
	[Theory]
	[InlineData("create")]
	[InlineData("send")]
	[InlineData("register")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AWriterOfAHubWithoutARow_IsNotRefused(string writer)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await Store.DeleteAsync(ct).ConfigureAwait(true);

		await WriteThroughStoreAsync(writer, NewCreateRequest("hub-existing"), ct).ConfigureAwait(true);

		Assert.Equal(1L, await CountForHubAsync("""
			SELECT (SELECT count(*) FROM workflow.instances WHERE hub = @hub)
				+ (SELECT count(*) FROM workflow.workers WHERE hub = @hub)
				+ (SELECT count(*) FROM workflow.messages WHERE hub = @hub AND target_instance_id = 'hub-unknown')
			""", ct).ConfigureAwait(true));
	}

	#endregion

	#region Scenarios

	/// <summary>
	/// Sends one message to a key that does not exist yet and one to an existing key that a raw session holds, so that the call
	/// passes the first and waits at the second; creates the first key meanwhile; and optionally has another session take it. In
	/// that case the holder of the second key lets go, so that the call finds the key it passed taken by another transaction,
	/// discards its first attempt and starts over, and the scenario looks at the rows while the call waits for that key.
	/// </summary>
	private async Task<LateKeyOutcome> SendWhileAKeyAppearsAsync(bool anotherTransactionHoldsTheKey, CancellationToken cancellationToken)
	{
		string lateKey = $"alpha-{Guid.NewGuid():N}";
		string heldKey = $"zulu-{Guid.NewGuid():N}";
		await AssertAscendingAsync(lateKey, heldKey, cancellationToken).ConfigureAwait(false);
		await Store.CreateWorkflowAsync(NewCreateRequest(heldKey), cancellationToken).ConfigureAwait(false);
		Visibility heldBefore = await ReadVisibilityAsync(heldKey, cancellationToken).ConfigureAwait(false);
		DateTime eventAt = PastInstant();

		Visibility lateBefore;
		Exception? abort = null;
		BlockedObservation? whileBlocked = null;
		Task? call = null;
		try
		{
			RawSession holder = await OpenSessionAsync(cancellationToken).ConfigureAwait(false);
			await using (holder.ConfigureAwait(false))
			{
				await HoldInstanceAsync(holder, heldKey, cancellationToken).ConfigureAwait(false);

				Task send = Store.SendMessagesAsync([EventMessage(lateKey, eventAt), EventMessage(heldKey, eventAt)], cancellationToken);
				call = send;
				int? backend = await WaitUntilBlockedAsync(send, SEND_PROCEDURE, holder.ProcessId, cancellationToken).ConfigureAwait(false);
				Assert.True(backend is not null, "The send finished without waiting for the row a raw session holds: it never reached its ordered locks.");

				// The key appears while the send waits at the larger one: created, committed, and then maybe taken by another session.
				await Store.CreateWorkflowAsync(NewCreateRequest(lateKey), cancellationToken).ConfigureAwait(false);
				lateBefore = await ReadVisibilityAsync(lateKey, cancellationToken).ConfigureAwait(false);

				if (anotherTransactionHoldsTheKey)
				{
					RawSession latecomer = await OpenSessionAsync(cancellationToken).ConfigureAwait(false);
					await using (latecomer.ConfigureAwait(false))
					{
						await HoldInstanceAsync(latecomer, lateKey, cancellationToken).ConfigureAwait(false);

						// The larger key is let go: the call takes it, sends, finds the key that appeared held, and starts over, and
						// by then it waits for that key in the order it takes keys in, which is the first it takes.
						await holder.CommitAsync(cancellationToken).ConfigureAwait(false);
						int? waiting = await WaitUntilBlockedAsync(send, SEND_PROCEDURE, latecomer.ProcessId, cancellationToken).ConfigureAwait(false);
						if (waiting is not null)
						{
							whileBlocked = new BlockedObservation(
								await CountMessagesWithPayloadAsync(EVENT_PAYLOAD, cancellationToken).ConfigureAwait(false),
								await ReadVisibilityAsync(heldKey, cancellationToken).ConfigureAwait(false),
								await ReadVisibilityAsync(lateKey, cancellationToken).ConfigureAwait(false),
								await IsInstanceFreeAsync(heldKey, cancellationToken).ConfigureAwait(false),
								OwnRowFree: null);
						}

						abort = await ReleaseAndAwaitAsync(latecomer, send, cancellationToken).ConfigureAwait(false);
					}
				}
				else
				{
					abort = await ReleaseAndAwaitAsync(holder, send, cancellationToken).ConfigureAwait(false);
				}
			}
		}
		finally
		{
			await ObserveAsync(call).ConfigureAwait(false);
		}

		return new LateKeyOutcome(
			abort,
			whileBlocked,
			heldBefore,
			await ReadVisibilityAsync(heldKey, cancellationToken).ConfigureAwait(false),
			lateBefore,
			await ReadVisibilityAsync(lateKey, cancellationToken).ConfigureAwait(false),
			await CountMessagesWithPayloadAsync(EVENT_PAYLOAD, cancellationToken).ConfigureAwait(false),
			eventAt);
	}

	/// <summary>Turns the missing observation of a call that never waited for the late key's holder into the failure that says so.</summary>
	/// <exception cref="Xunit.Sdk.XunitException">The call ended without ever waiting for the holder of the key that appeared.</exception>
	private static BlockedObservation RequireBlocked(LateKeyOutcome outcome)
	{
		if (outcome.WhileBlocked is not null)
		{
			return outcome.WhileBlocked;
		}

		string ended = outcome.Abort is null
			? "completed, so the key that appeared was either taken in the wrong order or never told of the message"
			: $"ended with {outcome.Abort.GetType().Name}: {outcome.Abort.Message}";
		throw new Xunit.Sdk.XunitException($"The call never waited for the transaction that holds the key that appeared; it {ended}.");
	}

	/// <summary>Lets the call that waits for the held row go on, by ending the holder's transaction, and waits for the call to end.</summary>
	/// <returns>The transient exception the call ended with, or <see langword="null"/> when it succeeded.</returns>
	private static async Task<Exception?> ReleaseAndAwaitAsync(RawSession holder, Task send, CancellationToken cancellationToken)
	{
		await holder.CommitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			await send.WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS), cancellationToken).ConfigureAwait(false);
			return null;
		}
		catch (TransientWorkflowStoreException ex)
		{
			return ex;
		}
	}

	/// <summary>
	/// Checkpoints a claimed instance that messages a key that does not exist yet and an existing key that a raw session holds,
	/// the first sorting before the claimed instance and the claimed instance before the second: the call passes the first, takes
	/// its own row and waits at the second. The first key is created meanwhile and taken by another session; the holder of the
	/// second key lets go, so that the call finds the key it passed taken, discards its first attempt and starts over, and the
	/// scenario looks at the rows while the call waits for that key. The call takes that key before its own row, in the order.
	/// </summary>
	private async Task<LateKeyOutcome> CheckpointWhileAKeyAppearsAsync(CancellationToken cancellationToken)
	{
		string lateKey = $"alpha-{Guid.NewGuid():N}";
		string ownId = $"mike-{Guid.NewGuid():N}";
		string heldKey = $"zulu-{Guid.NewGuid():N}";
		await AssertAscendingAsync([lateKey, ownId, heldKey], cancellationToken).ConfigureAwait(false);

		WorkflowClaim claim = await CreateAndClaimAsync(ownId, WorkflowWorkItemKind.Workflow, cancellationToken).ConfigureAwait(false);
		await Store.CreateWorkflowAsync(NewCreateRequest(heldKey), cancellationToken).ConfigureAwait(false);
		Visibility heldBefore = await ReadVisibilityAsync(heldKey, cancellationToken).ConfigureAwait(false);
		DateTime eventAt = PastInstant();

		Visibility lateBefore;
		Exception? abort = null;
		BlockedObservation? whileBlocked = null;
		Task? call = null;
		try
		{
			RawSession holder = await OpenSessionAsync(cancellationToken).ConfigureAwait(false);
			await using (holder.ConfigureAwait(false))
			{
				await HoldInstanceAsync(holder, heldKey, cancellationToken).ConfigureAwait(false);

				Task checkpoint = Store.CheckpointWorkflowAsync(
					BuildCheckpoint(claim, workflowMessages: [EventMessage(lateKey, eventAt), EventMessage(heldKey, eventAt)], stepMessages: [], customStatus: null),
					cancellationToken);
				call = checkpoint;
				int? backend = await WaitUntilBlockedAsync(checkpoint, CHECKPOINT_PROCEDURE, holder.ProcessId, cancellationToken).ConfigureAwait(false);
				Assert.True(backend is not null, "The checkpoint finished without waiting for the row a raw session holds: it never reached its ordered locks.");

				await Store.CreateWorkflowAsync(NewCreateRequest(lateKey), cancellationToken).ConfigureAwait(false);
				lateBefore = await ReadVisibilityAsync(lateKey, cancellationToken).ConfigureAwait(false);

				RawSession latecomer = await OpenSessionAsync(cancellationToken).ConfigureAwait(false);
				await using (latecomer.ConfigureAwait(false))
				{
					await HoldInstanceAsync(latecomer, lateKey, cancellationToken).ConfigureAwait(false);

					await holder.CommitAsync(cancellationToken).ConfigureAwait(false);
					int? waiting = await WaitUntilBlockedAsync(checkpoint, CHECKPOINT_PROCEDURE, latecomer.ProcessId, cancellationToken).ConfigureAwait(false);
					if (waiting is not null)
					{
						whileBlocked = new BlockedObservation(
							await CountMessagesWithPayloadAsync(EVENT_PAYLOAD, cancellationToken).ConfigureAwait(false),
							await ReadVisibilityAsync(heldKey, cancellationToken).ConfigureAwait(false),
							await ReadVisibilityAsync(lateKey, cancellationToken).ConfigureAwait(false),
							await IsInstanceFreeAsync(heldKey, cancellationToken).ConfigureAwait(false),
							await IsInstanceFreeAsync(ownId, cancellationToken).ConfigureAwait(false));
					}

					abort = await ReleaseAndAwaitAsync(latecomer, checkpoint, cancellationToken).ConfigureAwait(false);
				}
			}
		}
		finally
		{
			await ObserveAsync(call).ConfigureAwait(false);
		}

		return new LateKeyOutcome(
			abort,
			whileBlocked,
			heldBefore,
			await ReadVisibilityAsync(heldKey, cancellationToken).ConfigureAwait(false),
			lateBefore,
			await ReadVisibilityAsync(lateKey, cancellationToken).ConfigureAwait(false),
			await CountMessagesWithPayloadAsync(EVENT_PAYLOAD, cancellationToken).ConfigureAwait(false),
			eventAt);
	}

	/// <summary>
	/// Checkpoints a claimed instance that messages one existing instance, while a raw session holds that instance, and reports
	/// whether the claimed instance's own row is free by the time the call waits.
	/// </summary>
	private async Task<bool> CheckpointWhileATargetIsHeldAsync(string ownId, string targetId, CancellationToken cancellationToken)
	{
		WorkflowClaim claim = await CreateAndClaimAsync(ownId, WorkflowWorkItemKind.Workflow, cancellationToken).ConfigureAwait(false);
		await Store.CreateWorkflowAsync(NewCreateRequest(targetId), cancellationToken).ConfigureAwait(false);

		bool ownRowFree;
		Task? call = null;
		try
		{
			RawSession holder = await OpenSessionAsync(cancellationToken).ConfigureAwait(false);
			await using (holder.ConfigureAwait(false))
			{
				await HoldInstanceAsync(holder, targetId, cancellationToken).ConfigureAwait(false);

				Task checkpoint = Store.CheckpointWorkflowAsync(
					BuildCheckpoint(claim, workflowMessages: [EventMessage(targetId, PastInstant())], stepMessages: [], customStatus: null),
					cancellationToken);
				call = checkpoint;
				int? backend = await WaitUntilBlockedAsync(checkpoint, CHECKPOINT_PROCEDURE, holder.ProcessId, cancellationToken).ConfigureAwait(false);
				Assert.True(backend is not null, "The checkpoint finished without waiting for the row a raw session holds.");

				ownRowFree = await IsInstanceFreeAsync(ownId, cancellationToken).ConfigureAwait(false);

				await holder.CommitAsync(cancellationToken).ConfigureAwait(false);
				await checkpoint.WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS), cancellationToken).ConfigureAwait(false);
			}
		}
		finally
		{
			await ObserveAsync(call).ConfigureAwait(false);
		}

		return ownRowFree;
	}

	/// <summary>Makes an entity that cleanup may delete: created, claimed as an entity, and checkpointed with an empty custom status and nothing in its inbox.</summary>
	private async Task SeedEmptyEntityAsync(string entityId, CancellationToken cancellationToken)
	{
		WorkflowClaim claim = await CreateAndClaimAsync(entityId, WorkflowWorkItemKind.Entity, cancellationToken).ConfigureAwait(false);
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(claim, workflowMessages: [], stepMessages: [], customStatus: "{}"), cancellationToken).ConfigureAwait(false);
	}

	private async Task<WorkflowClaim> CreateAndClaimAsync(string instanceId, WorkflowWorkItemKind kind, CancellationToken cancellationToken)
	{
		await Store.CreateWorkflowAsync(NewCreateRequest(instanceId), cancellationToken).ConfigureAwait(false);
		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(kind, TimeSpan.FromSeconds(CLAIM_TIMEOUT_SECONDS), cancellationToken).ConfigureAwait(false);
		if (claim is null || !string.Equals(claim.InstanceId, instanceId, StringComparison.Ordinal))
		{
			throw new InvalidOperationException($"Setup meant to claim '{instanceId}' and got '{claim?.InstanceId ?? "nothing"}': the hub held an instance it should not.");
		}

		return claim;
	}

	/// <summary>
	/// A raw session that behaves like a checkpoint holds an instance's row with <c>FOR NO KEY UPDATE</c>, and the hub is deleted
	/// through the store while it does. The deletion is observed while it waits, then the session does the write a checkpoint makes
	/// after its pass, an upsert of the instance's execution row, and commits. Both calls are given a bounded time, so that a cycle
	/// ends in the server's deadlock error within seconds and is recorded, not waited for.
	/// </summary>
	private async Task<HubDeleteOutcome> DeleteHubWhileACheckpointHoldsAnInstanceAsync(CancellationToken cancellationToken)
	{
		string instanceId = $"hubdelete-{Guid.NewGuid():N}";
		await Store.CreateWorkflowAsync(NewCreateRequest(instanceId), cancellationToken).ConfigureAwait(false);

		bool executionRowFree;
		Exception? upsertAbort = null;
		Exception? deleteAbort = null;
		Task? deletion = null;
		try
		{
			RawSession checkpoint = await OpenSessionAsync(cancellationToken).ConfigureAwait(false);
			await using (checkpoint.ConfigureAwait(false))
			{
				await HoldInstanceWithoutKeyChangeAsync(checkpoint, instanceId, cancellationToken).ConfigureAwait(false);

				Task deleteCall = _store!.DeleteAsync(cancellationToken);
				deletion = deleteCall;
				int? backend = await WaitUntilBlockedAsync(deleteCall, DELETE_HUB_PROCEDURE, checkpoint.ProcessId, cancellationToken).ConfigureAwait(false);
				Assert.True(backend is not null, "The hub deletion finished without waiting for the instance row a raw session holds.");

				// A deletion that took the instance rows first has touched nothing else yet; one that emptied the tables first holds the
				// execution rows it has deleted and not committed.
				executionRowFree = await IsFreeAsync(
					"SELECT 1 FROM WORKFLOW.EXECUTIONS WHERE HUB = @hub AND INSTANCE_ID = @id FOR UPDATE NOWAIT",
					parameters =>
					{
						_ = parameters.AddWithValue("hub", _hub);
						_ = parameters.AddWithValue("id", instanceId);
					},
					cancellationToken).ConfigureAwait(false);

				try
				{
					await UpsertExecutionAsync(checkpoint, instanceId, cancellationToken).WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS), cancellationToken).ConfigureAwait(false);
					await checkpoint.CommitAsync(cancellationToken).ConfigureAwait(false);
				}
				catch (PostgresException ex)
				{
					upsertAbort = ex;
					await checkpoint.RollbackAsync(cancellationToken).ConfigureAwait(false);
				}

				try
				{
					await deleteCall.WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS), cancellationToken).ConfigureAwait(false);
				}
				catch (WorkflowStoreException ex)
				{
					deleteAbort = ex;
				}
			}
		}
		finally
		{
			await ObserveAsync(deletion).ConfigureAwait(false);
		}

		long rowsLeft =
			await CountForHubAsync("SELECT COUNT(*) FROM WORKFLOW.INSTANCES WHERE HUB = @hub", cancellationToken).ConfigureAwait(false)
			+ await CountForHubAsync("SELECT COUNT(*) FROM WORKFLOW.EXECUTIONS WHERE HUB = @hub", cancellationToken).ConfigureAwait(false)
			+ await CountForHubAsync("SELECT COUNT(*) FROM WORKFLOW.MESSAGES WHERE HUB = @hub", cancellationToken).ConfigureAwait(false)
			+ await CountForHubAsync("SELECT COUNT(*) FROM WORKFLOW.HUBS WHERE NAME = @hub", cancellationToken).ConfigureAwait(false);
		return new HubDeleteOutcome(executionRowFree, upsertAbort, deleteAbort, rowsLeft);
	}

	#endregion

	#region Raw sessions and probes

	/// <summary>
	/// Makes one write of a hub through the store: a new instance, a message to an ID with no instance, log entries of the
	/// existing instance, an API key, or a worker registration.
	/// </summary>
	private Task WriteThroughStoreAsync(string writer, CreateWorkflowRequest existing, CancellationToken cancellationToken)
		=> writer switch
		{
			"create" => Store.CreateWorkflowAsync(NewCreateRequest("hub-writer"), cancellationToken),
			"send" => Store.SendMessagesAsync([EventMessage("hub-unknown", PastInstant())], cancellationToken),
			"logs" => ((IWorkflowLogStore)_store!).AppendLogsAsync(
				new WorkflowLogAppendRequest
				{
					InstanceId = existing.InstanceId,
					ExecutionId = existing.ExecutionId,
					Entries = [new WorkflowLogEntry { Timestamp = PastInstant(), Level = WorkflowLogLevel.Information, Category = "category", Message = "message" }],
				},
				cancellationToken),
			"key" => ApiKeyStoreTestPlatform.CreateStore(_dataSource!).CreateKeyAsync(_hub, "hub-writer", "scope", cancellationToken),
			_ => ((IWorkflowWorkerRegistry)_store!).RegisterWorkerAsync(
				new WorkflowWorkerRegistration { WorkerId = "hub-writer", HeartbeatInterval = TimeSpan.FromSeconds(30) },
				cancellationToken),
		};

	/// <summary>Creates rows of the test's hub in the session's open transaction, through one of the routines that do so.</summary>
	private async Task WriteToHubAsync(RawSession session, string writer, CancellationToken cancellationToken)
	{
		string sql = writer switch
		{
			"create" => "CALL workflow.sp_create_workflow(@hub, 'hub-writer', 'execution', CURRENT_TIMESTAMP, 'Name', '1.0', 'start', NULL, NULL, ARRAY[]::TEXT[])",
			"send" => """
				CALL workflow.sp_send_messages(@hub, ARRAY['hub-writer'], ARRAY['event'], ARRAY[CURRENT_TIMESTAMP], ARRAY[FALSE],
					ARRAY[NULL]::TEXT[], ARRAY[NULL]::TIMESTAMPTZ[], ARRAY[NULL]::TEXT[], ARRAY[NULL]::TEXT[])
				""",
			"key" => "CALL workflow.sp_create_api_key(@hub, 'hub-writer', 'scope', left(md5(@hub), 12), sha256('hub-writer'), 1::SMALLINT, NULL, NULL, NULL)",
			_ => "CALL workflow.sp_register_worker(@hub, 'hub-writer', INTERVAL '30 seconds', '[]'::JSONB)",
		};

		NpgsqlCommand command = session.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <returns><see langword="true"/> once the backend waits for the blocker; <see langword="false"/> when the call finished first.</returns>
	private async Task<bool> WaitUntilBlockedByAsync(Task call, int processId, int blockerProcessId, CancellationToken cancellationToken)
	{
		DateTime deadline = DateTime.UtcNow.AddSeconds(WAIT_SECONDS);
		while (!call.IsCompleted)
		{
			NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT @blocker = ANY(pg_blocking_pids(@pid))");
			await using (command.ConfigureAwait(false))
			{
				_ = command.Parameters.AddWithValue("blocker", blockerProcessId);
				_ = command.Parameters.AddWithValue("pid", processId);
				if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true)
				{
					return true;
				}
			}

			if (DateTime.UtcNow > deadline)
			{
				throw new TimeoutException($"The call neither waited for process {blockerProcessId} nor finished within {WAIT_SECONDS} s.");
			}

			await Task.Delay(POLL_MILLISECONDS, cancellationToken).ConfigureAwait(false);
		}

		return false;
	}

	private async Task<RawSession> OpenSessionAsync(CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = await fixture.DataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		RawSession session = new(connection);
		await session.BeginAsync(cancellationToken).ConfigureAwait(false);
		return session;
	}

	/// <summary>Takes the row of an instance with <c>FOR UPDATE</c> in the session's transaction, and keeps it until the session ends the transaction.</summary>
	private async Task HoldInstanceAsync(RawSession session, string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = session.CreateCommand("SELECT 1 FROM WORKFLOW.INSTANCES WHERE HUB = @hub AND INSTANCE_ID = @id FOR UPDATE");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("id", instanceId);
			if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is null)
			{
				throw new InvalidOperationException($"Setup meant to hold the row of '{instanceId}', which does not exist.");
			}
		}
	}

	/// <summary>
	/// Takes the row of an instance with <c>FOR NO KEY UPDATE</c> in the session's transaction, the lock a checkpoint takes on
	/// every instance it addresses but its own, and keeps it until the session ends the transaction.
	/// </summary>
	private async Task HoldInstanceWithoutKeyChangeAsync(RawSession session, string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = session.CreateCommand("SELECT 1 FROM WORKFLOW.INSTANCES WHERE HUB = @hub AND INSTANCE_ID = @id FOR NO KEY UPDATE");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("id", instanceId);
			if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is null)
			{
				throw new InvalidOperationException($"Setup meant to hold the row of '{instanceId}', which does not exist.");
			}
		}
	}

	/// <summary>
	/// Writes the execution row of an instance the way a checkpoint does after its pass: an upsert on the execution's key, run in
	/// the session's open transaction. The key is read by the statement itself, so that no client-side time has to equal what the
	/// database stored.
	/// </summary>
	private async Task UpsertExecutionAsync(RawSession session, string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = session.CreateCommand("""
			INSERT INTO WORKFLOW.EXECUTIONS AS E (HUB, INSTANCE_ID, EXECUTION_ID, EXECUTION_CREATED_AT, NAME, VERSION, RUN_STATUS, TAGS, LAST_UPDATED_AT)
			SELECT S.HUB, S.INSTANCE_ID, S.EXECUTION_ID, S.EXECUTION_CREATED_AT, S.NAME, S.VERSION, S.RUN_STATUS, S.TAGS, CURRENT_TIMESTAMP
			FROM WORKFLOW.EXECUTIONS S
			WHERE S.HUB = @hub AND S.INSTANCE_ID = @id
			ON CONFLICT (HUB, INSTANCE_ID, EXECUTION_ID, EXECUTION_CREATED_AT)
			DO UPDATE SET RUN_STATUS = EXCLUDED.RUN_STATUS, LAST_UPDATED_AT = CURRENT_TIMESTAMP
			""");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("id", instanceId);
			int written = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			if (written != 1)
			{
				throw new InvalidOperationException($"Setup meant to write the execution row of '{instanceId}' and wrote {written} rows.");
			}
		}
	}

	/// <summary>Inserts the rows that starting an instance inserts, in the session's open transaction, without committing them.</summary>
	private async Task InsertInstanceAsync(RawSession session, string instanceId, string executionId, CancellationToken cancellationToken)
	{
		DateTime createdAt = DateTime.UtcNow;
		NpgsqlCommand instance = session.CreateCommand("""
			INSERT INTO WORKFLOW.INSTANCES (HUB, INSTANCE_ID, CURRENT_EXECUTION_ID, CURRENT_EXECUTION_CREATED_AT, RUN_STATUS)
			VALUES (@hub, @id, @execution, @created, 'Pending')
			""");
		await using (instance.ConfigureAwait(false))
		{
			_ = instance.Parameters.AddWithValue("hub", _hub);
			_ = instance.Parameters.AddWithValue("id", instanceId);
			_ = instance.Parameters.AddWithValue("execution", executionId);
			_ = instance.Parameters.AddWithValue("created", createdAt);
			_ = await instance.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}

		NpgsqlCommand execution = session.CreateCommand("""
			INSERT INTO WORKFLOW.EXECUTIONS (HUB, INSTANCE_ID, EXECUTION_ID, EXECUTION_CREATED_AT, NAME, VERSION, RUN_STATUS, TAGS)
			VALUES (@hub, @id, @execution, @created, @name, @version, 'Pending', '{}'::JSONB)
			""");
		await using (execution.ConfigureAwait(false))
		{
			_ = execution.Parameters.AddWithValue("hub", _hub);
			_ = execution.Parameters.AddWithValue("id", instanceId);
			_ = execution.Parameters.AddWithValue("execution", executionId);
			_ = execution.Parameters.AddWithValue("created", createdAt);
			_ = execution.Parameters.AddWithValue("name", WORKFLOW_NAME);
			_ = execution.Parameters.AddWithValue("version", VERSION);
			_ = await execution.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Waits until the backend that runs <paramref name="procedure"/> for this class's data source waits for a lock, and, when
	/// <paramref name="blockerProcessId"/> is not zero, is blocked by that backend.
	/// </summary>
	/// <returns>The call's process id, or <see langword="null"/> when <paramref name="call"/> finished without ever waiting.</returns>
	/// <exception cref="TimeoutException">The call neither waited nor finished in time.</exception>
	private async Task<int?> WaitUntilBlockedAsync(Task call, string procedure, int blockerProcessId, CancellationToken cancellationToken)
	{
		DateTime deadline = DateTime.UtcNow.AddSeconds(WAIT_SECONDS);
		while (true)
		{
			int? processId = await FindBlockedBackendAsync(procedure, blockerProcessId, cancellationToken).ConfigureAwait(false);
			if (processId is not null)
			{
				return processId;
			}

			if (call.IsCompleted)
			{
				return null;
			}

			if (DateTime.UtcNow > deadline)
			{
				throw new TimeoutException($"{procedure} neither waited for a lock held by process {blockerProcessId} nor finished within {WAIT_SECONDS} s.");
			}

			await Task.Delay(POLL_MILLISECONDS, cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task<int?> FindBlockedBackendAsync(string procedure, int blockerProcessId, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("""
			SELECT A.PID
			FROM PG_STAT_ACTIVITY A
			WHERE A.APPLICATION_NAME = @application
				AND A.QUERY LIKE @pattern
				AND A.WAIT_EVENT_TYPE = 'Lock'
				AND (@blocker = 0 OR @blocker = ANY (PG_BLOCKING_PIDS(A.PID)))
			LIMIT 1
			""");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("application", _applicationName);
			_ = command.Parameters.AddWithValue("pattern", $"%CALL WORKFLOW.{procedure}(%");
			_ = command.Parameters.AddWithValue("blocker", blockerProcessId);
			object? processId = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
			return processId is null ? null : Convert.ToInt32(processId, CultureInfo.InvariantCulture);
		}
	}

	/// <summary>Tries to take a row with a statement that ends in <c>NOWAIT</c>, in a session of its own, and gives it back at once.</summary>
	/// <returns><see langword="true"/> when the row was free; <see langword="false"/> when another transaction held it.</returns>
	private async Task<bool> IsFreeAsync(string nowaitSql, Action<NpgsqlParameterCollection> parameters, CancellationToken cancellationToken)
	{
		RawSession probe = await OpenSessionAsync(cancellationToken).ConfigureAwait(false);
		await using (probe.ConfigureAwait(false))
		{
			NpgsqlCommand command = probe.CreateCommand(nowaitSql);
			await using (command.ConfigureAwait(false))
			{
				parameters(command.Parameters);
				try
				{
					_ = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
					return true;
				}
				catch (PostgresException ex) when (string.Equals(ex.SqlState, LOCK_NOT_AVAILABLE_SQL_STATE, StringComparison.Ordinal))
				{
					return false;
				}
				finally
				{
					await probe.RollbackAsync(cancellationToken).ConfigureAwait(false);
				}
			}
		}
	}

	/// <summary>Tries to take the row of an instance with <c>FOR UPDATE NOWAIT</c>, in a session of its own, and gives it back at once.</summary>
	/// <returns><see langword="true"/> when the row was free; <see langword="false"/> when another transaction held it.</returns>
	private Task<bool> IsInstanceFreeAsync(string instanceId, CancellationToken cancellationToken)
		=> IsFreeAsync(
			"SELECT 1 FROM WORKFLOW.INSTANCES WHERE HUB = @hub AND INSTANCE_ID = @id FOR UPDATE NOWAIT",
			parameters =>
			{
				_ = parameters.AddWithValue("hub", _hub);
				_ = parameters.AddWithValue("id", instanceId);
			},
			cancellationToken);

	/// <summary>Returns the instances among <paramref name="instanceIds"/> that a <c>FOR UPDATE SKIP LOCKED</c> takes, which are those nobody holds.</summary>
	private async Task<string[]> FreeInstancesAsync(string[] instanceIds, CancellationToken cancellationToken)
	{
		RawSession probe = await OpenSessionAsync(cancellationToken).ConfigureAwait(false);
		await using (probe.ConfigureAwait(false))
		{
			NpgsqlCommand command = probe.CreateCommand("SELECT INSTANCE_ID FROM WORKFLOW.INSTANCES WHERE HUB = @hub AND INSTANCE_ID = ANY (@ids) ORDER BY INSTANCE_ID FOR UPDATE SKIP LOCKED");
			await using (command.ConfigureAwait(false))
			{
				_ = command.Parameters.AddWithValue("hub", _hub);
				_ = command.Parameters.AddWithValue("ids", instanceIds);
				List<string> free = [];
				try
				{
					NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
					await using (reader.ConfigureAwait(false))
					{
						while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
						{
							free.Add(reader.GetString(0));
						}
					}
				}
				finally
				{
					await probe.RollbackAsync(cancellationToken).ConfigureAwait(false);
				}

				return [.. free];
			}
		}
	}

	/// <summary>
	/// Waits, for a bounded time, for a call that may still be running when a test ends early, so that nothing is left behind. What
	/// the call ends with is observed and not rethrown: the test has already reported what matters, or does not care.
	/// </summary>
	private static async Task ObserveAsync(Task? call)
	{
		if (call is null)
		{
			return;
		}

		_ = await Task.WhenAny(call, Task.Delay(TimeSpan.FromSeconds(WAIT_SECONDS))).ConfigureAwait(false);
		if (call.IsFaulted)
		{
			_ = call.Exception;
		}
	}

	/// <summary>Checks, in the server, that the first id sorts before the second in the database's default collation, which is the order the routines take locks in.</summary>
	private async Task AssertAscendingAsync(string smaller, string larger, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT @smaller::VARCHAR < @larger::VARCHAR");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("smaller", smaller);
			_ = command.Parameters.AddWithValue("larger", larger);
			object? ascending = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
			Assert.True(ascending is true, $"'{smaller}' does not sort before '{larger}' in the database's default collation: the test's ids are not in the order it assumes.");
		}
	}

	/// <summary>Checks, in the server, that every id sorts before the next one in the database's default collation.</summary>
	private async Task AssertAscendingAsync(string[] ids, CancellationToken cancellationToken)
	{
		for (int index = 1; index < ids.Length; index++)
		{
			await AssertAscendingAsync(ids[index - 1], ids[index], cancellationToken).ConfigureAwait(false);
		}
	}

	#endregion

	#region Reading the rows

	private async Task<Visibility> ReadVisibilityAsync(string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT PENDING_AT, VISIBLE_AT FROM WORKFLOW.INSTANCES WHERE HUB = @hub AND INSTANCE_ID = @id");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("id", instanceId);
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					throw new InvalidOperationException($"The row of '{instanceId}' does not exist.");
				}

				return new Visibility(
					await reader.IsDBNullAsync(0, cancellationToken).ConfigureAwait(false) ? null : reader.GetDateTime(0),
					await reader.IsDBNullAsync(1, cancellationToken).ConfigureAwait(false) ? null : reader.GetDateTime(1));
			}
		}
	}

	/// <summary>Counts rows with a statement that takes <c>@hub</c> and <c>@id</c>.</summary>
	private async Task<long> CountAsync(string sql, string id, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("id", id);
			object? count = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
			return Convert.ToInt64(count, CultureInfo.InvariantCulture);
		}
	}

	/// <summary>Counts rows with a statement that takes <c>@hub</c> only.</summary>
	private async Task<long> CountForHubAsync(string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			object? count = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
			return Convert.ToInt64(count, CultureInfo.InvariantCulture);
		}
	}

	private async Task<long> CountMessagesWithPayloadAsync(string payload, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT COUNT(*) FROM WORKFLOW.MESSAGES WHERE HUB = @hub AND PAYLOAD = @payload");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("payload", payload);
			object? count = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
			return Convert.ToInt64(count, CultureInfo.InvariantCulture);
		}
	}

	private async Task<string?> ScalarStringAsync(string sql, string id, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("id", id);
			return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
		}
	}

	private async Task<bool> InstanceExistsAsync(string instanceId, CancellationToken cancellationToken)
		=> await CountAsync("SELECT COUNT(*) FROM WORKFLOW.INSTANCES WHERE HUB = @hub AND INSTANCE_ID = @id", instanceId, cancellationToken).ConfigureAwait(false) > 0;

	#endregion

	#region Requests

	/// <summary>A time an hour ago, to the millisecond, which the database stores exactly: earlier than anything the routines stamp now.</summary>
	private static DateTime PastInstant()
	{
		DateTime past = DateTime.UtcNow.AddHours(-1);
		return new DateTime(past.Ticks - (past.Ticks % TimeSpan.TicksPerMillisecond), DateTimeKind.Utc);
	}

	private static CreateWorkflowRequest NewCreateRequest(string instanceId) => new()
	{
		InstanceId = instanceId,
		ExecutionId = Guid.NewGuid().ToString("N"),
		ExecutionCreatedAt = DateTime.UtcNow,
		Name = WORKFLOW_NAME,
		Version = VERSION,
		StartMessagePayload = START_PAYLOAD,
		DedupeStatuses = [],
	};

	private static WorkflowOutboundMessage EventMessage(string targetInstanceId, DateTime availableAt) => new()
	{
		TargetInstanceId = targetInstanceId,
		Payload = EVENT_PAYLOAD,
		AvailableAt = availableAt,
	};

	/// <summary>A message that starts its target, as a send does that creates an instance under a caller-chosen id.</summary>
	private static WorkflowOutboundMessage StartMessage(string targetInstanceId, string executionId, DateTime availableAt) => new()
	{
		TargetInstanceId = targetInstanceId,
		Payload = EVENT_PAYLOAD,
		AvailableAt = availableAt,
		TargetInstanceBootstrap = NewBootstrap(WORKFLOW_NAME, executionId),
	};

	/// <summary>A signal to an entity with a bootstrap, which is how the engine sends one, since its sender cannot know whether the entity exists.</summary>
	private static WorkflowOutboundMessage EntitySignal(string entityId) => new()
	{
		TargetInstanceId = entityId,
		Payload = EVENT_PAYLOAD,
		TargetInstanceBootstrap = NewBootstrap(ENTITY_TYPE_NAME, Guid.NewGuid().ToString("N")),
	};

	private static WorkflowInstanceBootstrap NewBootstrap(string name, string executionId) => new()
	{
		ExecutionId = executionId,
		ExecutionCreatedAt = DateTime.UtcNow,
		Name = name,
		Version = VERSION,
	};

	private static WorkflowStoreCheckpoint BuildCheckpoint(
		WorkflowClaim claim,
		IReadOnlyList<WorkflowOutboundMessage> workflowMessages,
		IReadOnlyList<WorkflowOutboundMessage> stepMessages,
		string? customStatus) => new()
		{
			InstanceId = claim.InstanceId,
			ExecutionId = claim.ExecutionId,
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = workflowMessages,
			TimerMessages = [],
			StepMessages = stepMessages,
			State = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = claim.InstanceId, ExecutionId = claim.ExecutionId },
				Name = WORKFLOW_NAME,
				Version = VERSION,
				Status = WorkflowStatus.Running,
				CreatedTime = claim.ExecutionCreatedAt,
				LastUpdatedTime = DateTime.UtcNow,
				CustomStatus = customStatus,
			},
		};

	#endregion
}
