// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// PostgreSQL implementation of <see cref="IWorkflowStore"/>: the atomic aggregate combining durable state
/// (inherited from <see cref="PostgreSqlWorkflowStateStore"/>) with dispatch/queue mechanics, plus the optional
/// <see cref="IWorkAvailableSignal"/>, <see cref="IWorkflowStoreMaintenance"/>,
/// <see cref="IWorkflowApprovalStore"/>, <see cref="IWorkflowStepQueueStore"/>, <see cref="IWorkflowLogStore"/>,
/// <see cref="IWorkflowWorkerRegistry"/>, <see cref="IWorkflowChangeFeed"/> and <see cref="IWorkflowScheduleStore"/>
/// capabilities.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and registered as IWorkflowStore, so it is not actually unused.")]
internal sealed partial class PostgreSqlWorkflowStore : PostgreSqlWorkflowStateStore, IWorkflowStoreMaintenance, IAsyncDisposable
{
	/// <summary>The advisory lock a maintenance round holds, as the bytes of <c>GBWFMAIN</c>.</summary>
	/// <remarks>One key for every hub: partition maintenance works on the whole database, whichever hub's store runs it.</remarks>
	internal const long MAINTENANCE_LOCK_KEY = 0x4742_5746_4D41_494E;

	private static readonly TimeSpan _pollInterval = TimeSpan.FromSeconds(1);
	private static readonly TimeSpan _listenReconnectBaseDelay = TimeSpan.FromSeconds(5);
	private static readonly TimeSpan _listenReconnectMaxJitter = TimeSpan.FromSeconds(2);
	private static readonly TimeSpan _listenKeepaliveInterval = TimeSpan.FromSeconds(30);
	private static readonly TimeSpan _fullHeadlessPassInterval = TimeSpan.FromHours(24);

	/// <summary>The value of <see cref="_lastFullHeadlessPassUtcTicks"/> before this store has completed a full pass.</summary>
	private const long NO_FULL_HEADLESS_PASS = long.MinValue;

	private readonly Lock _waiterLock = new();
	private readonly Dictionary<WorkflowWorkItemKind, List<TaskCompletionSource>> _waiters = [];
	private CancellationTokenSource? _listenLoopCancellation;
	private Task? _workflowListenLoop;
	private Task? _entityListenLoop;
	private bool _disposed;
	private int _listenerFallbackLogged;
	private long _lastFullHeadlessPassUtcTicks = NO_FULL_HEADLESS_PASS;

	/// <summary>The claims of a step this store made, which picks the level the next one looks at first.</summary>
	private int _stepClaimTurn;

	/// <summary>
	/// Initializes a new instance of the <see cref="PostgreSqlWorkflowStore"/> class.
	/// </summary>
	/// <param name="dataSource">The <see cref="NpgsqlDataSource"/> for database connections.</param>
	/// <param name="options">The store's configuration options.</param>
	/// <param name="logger">The logger.</param>
	/// <param name="meterFactory">Optional factory for creating this instance's telemetry meter — see <see cref="PostgreSqlWorkflowStateStore"/>'s constructor.</param>
	public PostgreSqlWorkflowStore(NpgsqlDataSource dataSource, IOptions<PostgreSqlWorkflowStoreOptions> options, ILogger<PostgreSqlWorkflowStore> logger, IMeterFactory? meterFactory = null)
		: base(dataSource, options, logger, meterFactory)
	{
	}

	/// <summary>Gets the time provider driving the claim poll loops' deadline arithmetic. Defaults to <see cref="System.TimeProvider.System"/>.</summary>
	public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

	/// <summary>
	/// Gets the data source the <c>LISTEN</c> connections are opened from, so that they hold no connection of the pool
	/// the store's commands use. <see langword="null"/>, the default, opens them from the store's own data source.
	/// </summary>
	/// <value>A data source of the same database, or <see langword="null"/>.</value>
	/// <remarks>
	/// Up to three connections are held open for as long as they are listened on: two for the work-available signals of
	/// <see cref="StartAsync"/> and one for the change feed. The registration sets this to the data source registered by
	/// <see cref="WorkflowStorePostgreSQLServiceCollectionExtensions.AddPostgreSqlWorkflowListenerDataSource"/>. The store
	/// does not dispose it.
	/// </remarks>
	public NpgsqlDataSource? ListenerDataSource { get; init; }

	/// <summary>
	/// Gets the data source <see cref="RunMaintenanceAsync"/> detaches and drops expired partitions on.
	/// <see langword="null"/>, the default, runs those statements on the store's own data source.
	/// </summary>
	/// <value>A data source of the same database, or <see langword="null"/>.</value>
	/// <remarks>
	/// Only the owner of a table may detach or drop its partitions, so the role these statements run as has to be a member
	/// of <c>goldbull_owner</c>, which owns the schema's tables. Giving that role to this data source alone keeps it from
	/// the connections that serve the application. The registration sets this to the data source registered by
	/// <see cref="WorkflowStorePostgreSQLServiceCollectionExtensions.AddPostgreSqlWorkflowMaintenanceDataSource"/>. The
	/// store does not dispose it.
	/// </remarks>
	public NpgsqlDataSource? MaintenanceDataSource { get; init; }

	/// <summary>
	/// Stops the <c>LISTEN</c> connections started by <see cref="StartAsync"/>, if any, and releases the
	/// cancellation source that owns them, and ends every watch of the change feed and closes its connection.
	/// </summary>
	/// <returns>A task that completes once cleanup finishes.</returns>
	public async ValueTask DisposeAsync()
	{
		if (_disposed)
		{
			return;
		}

		await StopAsync(isForced: true, CancellationToken.None).ConfigureAwait(false);
		await DisposeChangeFeedAsync().ConfigureAwait(false);
		await DisposeSignalsAsync().ConfigureAwait(false);
		_disposed = true;
		GC.SuppressFinalize(this);
	}

	#region IWorkflowStoreLifecycle

	/// <inheritdoc />
	/// <exception cref="WorkflowStoreException">Thrown when the underlying database call fails.</exception>
	public async Task CreateIfNotExistsAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			await DataSource.ExecuteNonQueryAsync("CALL WORKFLOW.SP_ENSURE_HUB(@P_NAME)", parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_NAME", HubName);
			}, cancellationToken: cancellationToken).ConfigureAwait(false);

			await EnsurePartitionsCoreAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	/// <exception cref="WorkflowStoreException">Thrown when the underlying database call fails.</exception>
	public async Task DeleteAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			await DataSource.ExecuteNonQueryAsync("CALL WORKFLOW.SP_DELETE_HUB(@P_NAME)", parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_NAME", HubName);
			}, cancellationToken: cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	/// <remarks>
	/// When <see cref="PostgreSqlWorkflowStoreOptions.EnableListenNotify"/> is <see langword="true"/>, starts the two
	/// dedicated <c>LISTEN</c> connections (workflow and entity work-available channels) backing
	/// <see cref="WaitForWorkAsync"/>. Idempotent — calling twice without an intervening <see cref="StopAsync"/> is a no-op.
	/// </remarks>
	public Task StartAsync(CancellationToken cancellationToken = default)
	{
		if (!Options.EnableListenNotify || _listenLoopCancellation is not null)
		{
			return Task.CompletedTask;
		}

		_listenLoopCancellation = new CancellationTokenSource();
		CancellationToken loopToken = _listenLoopCancellation.Token;
		NpgsqlDataSource listenerDataSource = GetListenerDataSource();
		_workflowListenLoop = Task.Run(() => ListenLoopAsync(listenerDataSource, WorkflowWorkItemKind.Workflow, loopToken), CancellationToken.None);
		_entityListenLoop = Task.Run(() => ListenLoopAsync(listenerDataSource, WorkflowWorkItemKind.Entity, loopToken), CancellationToken.None);
		return Task.CompletedTask;
	}

	/// <inheritdoc />
	/// <remarks>
	/// Stops the <c>LISTEN</c> connections started by <see cref="StartAsync"/>, if any. <paramref name="isForced"/>
	/// has no distinct effect here — stopping a <c>LISTEN</c> connection has no in-flight work to drain. Also ends every
	/// watch of the change feed, which is started by watching and not by <see cref="StartAsync"/>, and closes its
	/// connection; a watch begun later opens one again. First sends the notifications that still wait, within a few seconds,
	/// so that the watchers of other processes hear of the writes that have returned; a send that does not finish is reported
	/// and abandoned, never thrown.
	/// </remarks>
	public async Task StopAsync(bool isForced, CancellationToken cancellationToken = default)
	{
		try
		{
			await FlushSignalsAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// The caller gave up waiting; the listeners below still stop.
		}

		await StopChangeFeedAsync().ConfigureAwait(false);

		if (_listenLoopCancellation is null)
		{
			return;
		}

		await _listenLoopCancellation.CancelAsync().ConfigureAwait(false);
		try
		{
			await Task.WhenAll(
				_workflowListenLoop ?? Task.CompletedTask,
				_entityListenLoop ?? Task.CompletedTask).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// Expected: the loops observe the cancellation and exit.
		}
		finally
		{
			_listenLoopCancellation.Dispose();
			_listenLoopCancellation = null;
			_workflowListenLoop = null;
			_entityListenLoop = null;
		}
	}

	#endregion

	#region IWorkflowMessageTransport

	/// <inheritdoc />
	public async Task WaitForWorkAsync(WorkflowWorkItemKind kind, TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		if (timeout <= TimeSpan.Zero)
		{
			return;
		}

		if (_listenLoopCancellation is null)
		{
			// LISTEN/NOTIFY disabled (or not started) — correctness never depends on a signal, so degrade to a plain delay.
			try
			{
				await Task.Delay(timeout, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
			{
				// Should not happen (Task.Delay only observes the passed token), kept for defensive symmetry with the signaled path below.
			}

			return;
		}

		TaskCompletionSource tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RegisterWaiter(kind, tcs);
		try
		{
			using CancellationTokenSource timeoutCts = new(timeout);
			using CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);
			await tcs.Task.WaitAsync(linkedCts.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			// Timed out waiting for a signal — the normal "nothing happened within the window" case, not an error.
		}
		finally
		{
			UnregisterWaiter(kind, tcs);
		}
	}

	#endregion

	#region IWorkflowStoreMaintenance

	/// <inheritdoc />
	/// <remarks>
	/// Runs, in order: finalize any interrupted <c>DETACH PARTITION ... CONCURRENTLY</c>, drop any fully-detached
	/// orphaned partition table, delete any headless <c>INSTANCES</c> row left by a partition drop that predates
	/// <c>SP_PURGE_PARTITION_INSTANCES</c> (a full pass over every instance in this store's first round and then once
	/// every 24 hours on its <see cref="TimeProvider"/>, otherwise only the creation times no partition covers, so the
	/// orphans of a month dropped and created again can stay up to a day), <c>SP_ENSURE_PARTITIONS</c>, remove the workers silent for longer than
	/// <see cref="PostgreSqlWorkflowStoreOptions.WorkerRetention"/>, then purge and detach/drop every partition
	/// <c>FN_LIST_DROPPABLE_PARTITIONS</c> reports. A single partition's failure is logged and does not stop the
	/// rest of the pass. The pass also removes the limit and fairness key rows that no step has needed for a day.
	/// <para>
	/// A detach or drop the database refuses for lack of privilege is not a busy partition that a later round will manage:
	/// the round goes on with everything else it can do and then throws. Those statements run on
	/// <see cref="MaintenanceDataSource"/>, or on the store's own data source when there is none.
	/// </para>
	/// <para>
	/// One round at a time per database: a session-level advisory try-lock is held on a connection of its own for the
	/// whole round, and a call that finds it taken returns <see langword="false"/> without doing anything. A
	/// transaction-level lock could not span the round, because <c>DETACH PARTITION ... CONCURRENTLY</c> cannot run
	/// inside a transaction.
	/// </para>
	/// </remarks>
	/// <exception cref="PartitionMaintenanceRefusedException">The role of the maintenance connection may not detach or drop a partition.</exception>
	public async Task<bool> RunMaintenanceAsync(CancellationToken cancellationToken = default)
	{
		AdvisoryLock? roundLock = await DataSource.TryAcquireAdvisoryLockAsync(MAINTENANCE_LOCK_KEY, cancellationToken).ConfigureAwait(false);
		if (roundLock is null)
		{
			return false;
		}

		await using (roundLock.ConfigureAwait(false))
		{
			try
			{
				PartitionMaintenanceRefusedException? refused = await FinalizePendingDetachesAsync(cancellationToken).ConfigureAwait(false);
				// Awaited on its own: ??= does not evaluate its right side once a refusal is already held.
				PartitionMaintenanceRefusedException? refusedOrphans = await DropOrphanedPartitionsAsync(cancellationToken).ConfigureAwait(false);
				refused ??= refusedOrphans;
				await DeleteHeadlessInstancesAsync(cancellationToken).ConfigureAwait(false);
				await EnsurePartitionsCoreAsync(cancellationToken).ConfigureAwait(false);
				PartitionMaintenanceRefusedException? refusedRetention = await DropRetentionEligiblePartitionsAsync(cancellationToken).ConfigureAwait(false);
				await PruneWorkersAsync(cancellationToken).ConfigureAwait(false);
				await RemoveUnusedLimitKeysAsync(cancellationToken).ConfigureAwait(false);

				if ((refused ?? refusedRetention) is { } refusal)
				{
					throw refusal;
				}
			}
			finally
			{
				await ReleaseMaintenanceLockAsync(roundLock).ConfigureAwait(false);
			}
		}

		return true;
	}

	/// <summary>Releases the lock a maintenance round held, before its connection goes back to the pool.</summary>
	/// <param name="roundLock">The lock to release.</param>
	/// <returns>A task that completes once the lock is released.</returns>
	/// <remarks>
	/// Explicitly, because Npgsql resets a pooled connection only when it is next used: handing the connection back
	/// would leave the session holding the lock, and every later round would find it taken. Not canceled with the round,
	/// which has to release it either way.
	/// </remarks>
	private async Task ReleaseMaintenanceLockAsync(AdvisoryLock roundLock)
	{
		try
		{
			_ = await roundLock.ReleaseAdvisoryLockAsync(MAINTENANCE_LOCK_KEY, CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
		{
			// A broken connection has ended its session, which released the lock. Throwing here would also hide
			// whatever broke the round.
			Logger.LogWorkflowStorePartitionMaintenanceFailed("maintenance-lock", ex);
		}
	}

	#endregion

	#region Claim helpers

	/// <summary>
	/// Runs a write-path action, retrying exactly once after <c>SP_ENSURE_PARTITIONS</c> if it fails with
	/// PostgreSQL's "no partition found for row" condition, and translating any resulting failure.
	/// </summary>
	/// <param name="operation">One of <see cref="StoreMetrics"/>'s <c>OPERATION_*</c> values, timed for the whole call including any retry.</param>
	/// <param name="action">The write action to run.</param>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	private Task ExecuteWritePathAsync(string operation, Func<Task> action, CancellationToken cancellationToken)
		=> Metrics.RecordCommandAsync(operation, () => ExecuteWritePathCoreAsync(action, cancellationToken));

	private async Task ExecuteWritePathCoreAsync(Func<Task> action, CancellationToken cancellationToken)
	{
		try
		{
			await action().ConfigureAwait(false);
		}
		catch (PostgresException ex) when (PostgreSqlPartitionErrors.IsMissingPartition(ex))
		{
			await EnsurePartitionsCoreAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				await action().ConfigureAwait(false);
			}
			catch (Exception retryEx) when (retryEx is PostgresException or NpgsqlException)
			{
				throw TranslateToWorkflowStoreException(retryEx);
			}
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <summary>
	/// Calls <c>WORKFLOW.SP_ENSURE_PARTITIONS</c> using the store's configured month window.
	/// </summary>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	private async Task EnsurePartitionsCoreAsync(CancellationToken cancellationToken)
	{
		await DataSource.ExecuteNonQueryAsync("CALL WORKFLOW.SP_ENSURE_PARTITIONS(@P_MONTHS_BACK, @P_MONTHS_AHEAD)", parameterConfigurator: parameters =>
		{
			parameters.AddWithValue("P_MONTHS_BACK", Options.PartitionMonthsBack);
			parameters.AddWithValue("P_MONTHS_AHEAD", Options.PartitionMonthsAhead);
		}, cancellationToken: cancellationToken).ConfigureAwait(false);
	}

	#endregion
}
