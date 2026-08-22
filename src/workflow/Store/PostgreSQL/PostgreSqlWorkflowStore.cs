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
/// <see cref="IWorkflowWorkerRegistry"/> and <see cref="IWorkflowChangeFeed"/> capabilities.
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
	/// connection; a watch begun later opens one again.
	/// </remarks>
	public async Task StopAsync(bool isForced, CancellationToken cancellationToken = default)
	{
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
	/// rest of the pass.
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

	#region Parameter builders

	/// <summary>
	/// Builds a <c>TEXT[]</c> parameter, always a real (possibly empty) array.
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="values">The values to send.</param>
	/// <returns>The configured parameter.</returns>
	private static NpgsqlParameter TextArrayParameter(string name, IEnumerable<string> values) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = values.ToArray() };

	/// <summary>
	/// Builds a <c>TEXT[]</c> parameter that is <c>NULL</c> when there is no list, as distinct from an empty one.
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="values">The values to send, or <see langword="null"/> for <c>NULL</c>.</param>
	/// <returns>The configured parameter.</returns>
	private static NpgsqlParameter OptionalTextArrayParameter(string name, IEnumerable<string>? values) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = (object?)values?.ToArray() ?? DBNull.Value };

	/// <summary>
	/// Builds a <c>VARCHAR[]</c> parameter of nullable strings, always a real (possibly empty) array — used for
	/// the parallel bootstrap-identity arrays, where <see langword="null"/> at a given position means "this
	/// message doesn't start a new instance."
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="values">The values to send; each element may itself be <see langword="null"/>.</param>
	/// <returns>The configured parameter.</returns>
	private static NpgsqlParameter NullableTextArrayParameter(string name, IEnumerable<string?> values) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = values.ToArray() };

	/// <summary>
	/// Builds a <c>BIGINT[]</c> parameter, always a real (possibly empty) array.
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="values">The values to send.</param>
	/// <returns>The configured parameter.</returns>
	private static NpgsqlParameter BigIntArrayParameter(string name, IEnumerable<long> values) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.Bigint) { Value = values.ToArray() };

	/// <summary>
	/// Builds an <c>INTEGER[]</c> parameter, always a real (possibly empty) array.
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="values">The values to send.</param>
	/// <returns>The configured parameter.</returns>
	private static NpgsqlParameter IntegerArrayParameter(string name, IEnumerable<int> values) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.Integer) { Value = values.ToArray() };

	/// <summary>
	/// Builds an <c>INTEGER[]</c> parameter of nullable integers, always a real (possibly empty) array — used for the
	/// parallel bootstrap-parent array, where <see langword="null"/> at a given position means "this message names no
	/// parent task."
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="values">The values to send; each element may itself be <see langword="null"/>.</param>
	/// <returns>The configured parameter.</returns>
	private static NpgsqlParameter NullableIntegerArrayParameter(string name, IEnumerable<int?> values) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.Integer) { Value = values.ToArray() };

	/// <summary>
	/// Builds a <c>UUID[]</c> parameter, always a real (possibly empty) array.
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="values">The values to send.</param>
	/// <returns>The configured parameter.</returns>
	private static NpgsqlParameter UuidArrayParameter(string name, IEnumerable<Guid> values) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = values.ToArray() };

	/// <summary>Gets the data source the <c>LISTEN</c> connections are opened from, saying once when it is the store's own.</summary>
	/// <returns>The listener data source.</returns>
	private NpgsqlDataSource GetListenerDataSource()
	{
		if (ListenerDataSource is { } listenerDataSource)
		{
			return listenerDataSource;
		}

		if (Interlocked.Exchange(ref _listenerFallbackLogged, 1) == 0)
		{
			Logger.LogWorkflowStoreListenerDataSourceMissing(HubName);
		}

		return DataSource;
	}

	/// <summary>
	/// Builds a <c>TIMESTAMPTZ[]</c> parameter of nullable timestamps, always a real (possibly empty) array, each value
	/// normalized to UTC.
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="values">The values to send; each element may itself be <see langword="null"/>.</param>
	/// <returns>The configured parameter.</returns>
	private static NpgsqlParameter TimestampArrayParameter(string name, IEnumerable<DateTime?> values) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.TimestampTz) { Value = values.Select(value => AsUtc(value)).ToArray() };

	/// <summary>
	/// Builds a <c>BOOLEAN[]</c> parameter, always a real (possibly empty) array.
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="values">The values to send.</param>
	/// <returns>The configured parameter.</returns>
	private static NpgsqlParameter BooleanArrayParameter(string name, IEnumerable<bool> values) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.Boolean) { Value = values.ToArray() };

	/// <summary>
	/// Computes the <c>LISTEN</c>/<c>NOTIFY</c> channel name for this store's hub and a work-item kind,
	/// mirroring <c>WORKFLOW.FN_NOTIFY_CHANNEL</c>.
	/// </summary>
	/// <param name="isEntity">Whether this is the entity channel.</param>
	/// <returns>The channel name.</returns>
	[SuppressMessage("Security", "CA5351:Do not use broken cryptographic algorithms",
		Justification = "MD5 is used only to derive a deterministic, collision-resistant channel name — never for a security purpose — and must exactly match WORKFLOW.FN_NOTIFY_CHANNEL's own MD5(...) computation, which this mirrors.")]
	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase",
		Justification = "Lowercase is required here: PostgreSQL's MD5() built-in always returns lowercase hex, and this must byte-for-byte match WORKFLOW.FN_NOTIFY_CHANNEL's channel name for LISTEN/NOTIFY to agree.")]
	private string ComputeChannelName(bool isEntity)
	{
		string suffix = isEntity ? "entity" : "workflow";
		byte[] hash = System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes($"{HubName}:{suffix}"));
		return "workflow_" + Convert.ToHexString(hash).ToLowerInvariant();
	}

	/// <summary>
	/// Keeps a dedicated <see cref="NpgsqlConnection"/> listening on one work-item kind's channel, reconnecting
	/// with backoff on connection loss. Runs until <paramref name="stoppingToken"/> is canceled.
	/// </summary>
	/// <param name="listenerDataSource">The data source the connection is taken from.</param>
	/// <param name="kind">The work-item kind this loop listens for.</param>
	/// <param name="stoppingToken">The token observed to stop the loop.</param>
	/// <remarks>
	/// The connection is opened via <see cref="NpgsqlDataSource.OpenConnectionAsync(CancellationToken)"/>, not by
	/// reconstructing one from <see cref="NpgsqlDataSource.ConnectionString"/> — that string omits the password
	/// unless the original connection string set <c>Persist Security Info=true</c>, so a connection built from it
	/// fails SASL/SCRAM authentication against any password-protected server. A data source carries its real, unredacted
	/// credentials; the connection is held open for this loop's entire lifetime and never returned to its pool while
	/// listening, which is why <see cref="ListenerDataSource"/> is the place to take it from.
	/// </remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Any failure on the dedicated LISTEN connection (network drop, server restart, timeout) must trigger the same reconnect-with-backoff path; correctness never depends on this loop, only latency.")]
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "The channel name is computed exclusively from an MD5 hash (ComputeChannelName) — never from external input — and LISTEN does not support bind parameters for its channel name.")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "connection is unconditionally disposed in the finally block below (the exact try/finally-with-local-declared-before-try pattern CA2000's own message recommends) — verified false positive against the nested catch/break control flow in this loop.")]
	private async Task ListenLoopAsync(NpgsqlDataSource listenerDataSource, WorkflowWorkItemKind kind, CancellationToken stoppingToken)
	{
		string channel = ComputeChannelName(kind == WorkflowWorkItemKind.Entity);

		while (!stoppingToken.IsCancellationRequested)
		{
			NpgsqlConnection? connection = null;
			try
			{
				connection = await listenerDataSource.OpenConnectionAsync(stoppingToken).ConfigureAwait(false);
				connection.Notification += (_, _) => SignalWaiters(kind);

				using (NpgsqlCommand listenCommand = new($"LISTEN \"{channel}\";", connection))
				{
					await listenCommand.ExecuteNonQueryAsync(stoppingToken).ConfigureAwait(false);
				}

				while (!stoppingToken.IsCancellationRequested)
				{
					using CancellationTokenSource keepaliveCancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
					keepaliveCancellation.CancelAfter(_listenKeepaliveInterval);

					try
					{
						await connection.WaitAsync(keepaliveCancellation.Token).ConfigureAwait(false);
					}
					catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
					{
						// The keepalive interval elapsed with no notification - not necessarily a problem, but a
						// silently half-open connection (e.g. a dropped NAT/firewall mapping with no RST/FIN) would
						// look identical from here, and WaitAsync alone never detects that on its own. A trivial
						// round trip confirms the socket is genuinely alive; if it isn't, this throws into the
						// same reconnect-with-backoff path below as any other connection loss would.
						using NpgsqlCommand keepaliveCommand = new("SELECT 1;", connection);
						await keepaliveCommand.ExecuteScalarAsync(stoppingToken).ConfigureAwait(false);
					}
				}
			}
			catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
			{
				break;
			}
			catch (Exception ex)
			{
				Logger.LogWorkflowStoreListenConnectionLost(kind.ToString(), ex);
				SignalWaiters(kind);
				Metrics.RecordListenReconnect();

				try
				{
					await Task.Delay(ComputeListenReconnectDelay(), TimeProvider, stoppingToken).ConfigureAwait(false);
				}
				catch (OperationCanceledException)
				{
					break;
				}
			}
			finally
			{
				if (connection is not null)
				{
					await connection.DisposeAsync().ConfigureAwait(false);
				}
			}
		}
	}

	/// <summary>Computes the next LISTEN reconnect delay: a fixed base plus random jitter.</summary>
	/// <returns>A delay in <c>[<see cref="_listenReconnectBaseDelay"/>, <see cref="_listenReconnectBaseDelay"/> + <see cref="_listenReconnectMaxJitter"/>)</c>.</returns>
	/// <remarks>
	/// Without jitter, every connection a mass event (e.g. a failover) drops at once reconnects on the exact same
	/// schedule, turning one outage into a synchronized reconnect storm against the server that just recovered.
	/// </remarks>
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness",
		Justification = "This jitter only avoids a synchronized reconnect storm; it is not a security control, so Random.Shared is appropriate.")]
	internal static TimeSpan ComputeListenReconnectDelay()
		=> _listenReconnectBaseDelay + (_listenReconnectMaxJitter * Random.Shared.NextDouble());

	/// <summary>
	/// Registers a waiter for <see cref="WaitForWorkAsync"/> against a work-item kind.
	/// </summary>
	/// <param name="kind">The kind to wait on.</param>
	/// <param name="waiter">The completion source to register.</param>
	private void RegisterWaiter(WorkflowWorkItemKind kind, TaskCompletionSource waiter)
	{
		lock (_waiterLock)
		{
			if (!_waiters.TryGetValue(kind, out List<TaskCompletionSource>? list))
			{
				list = [];
				_waiters[kind] = list;
			}

			list.Add(waiter);
		}
	}

	/// <summary>
	/// Removes a waiter previously registered via <see cref="RegisterWaiter"/>.
	/// </summary>
	/// <param name="kind">The kind the waiter was registered against.</param>
	/// <param name="waiter">The completion source to remove.</param>
	private void UnregisterWaiter(WorkflowWorkItemKind kind, TaskCompletionSource waiter)
	{
		lock (_waiterLock)
		{
			if (_waiters.TryGetValue(kind, out List<TaskCompletionSource>? list))
			{
				list.Remove(waiter);
			}
		}
	}

	/// <summary>
	/// Completes every currently-registered waiter for a work-item kind.
	/// </summary>
	/// <param name="kind">The kind to signal.</param>
	private void SignalWaiters(WorkflowWorkItemKind kind)
	{
		List<TaskCompletionSource>? toSignal = null;
		lock (_waiterLock)
		{
			if (_waiters.TryGetValue(kind, out List<TaskCompletionSource>? list) && list.Count > 0)
			{
				toSignal = [.. list];
				list.Clear();
			}
		}

		if (toSignal is null)
		{
			return;
		}

		foreach (TaskCompletionSource waiter in toSignal)
		{
			waiter.TrySetResult();
		}
	}

	#endregion

	#region Partition maintenance

	/// <summary>
	/// Finalizes any <c>DETACH PARTITION ... CONCURRENTLY</c> that was interrupted mid-detach (still attached,
	/// but marked pending in <c>pg_inherits.inhdetachpending</c>) — an interrupted detach blocks all further
	/// concurrent detaches until finalized.
	/// </summary>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <returns>The first refusal for lack of privilege, or <see langword="null"/>.</returns>
	private async Task<PartitionMaintenanceRefusedException?> FinalizePendingDetachesAsync(CancellationToken cancellationToken)
	{
		const string sql = """
			SELECT P.RELNAME AS PARENT_NAME, C.RELNAME AS PARTITION_NAME
			FROM PG_INHERITS I
			JOIN PG_CLASS C ON I.INHRELID = C.OID
			JOIN PG_CLASS P ON I.INHPARENT = P.OID
			JOIN PG_NAMESPACE N ON C.RELNAMESPACE = N.OID
			WHERE N.NSPNAME = 'workflow' AND I.INHDETACHPENDING = TRUE
			""";

		List<(string ParentName, string PartitionName)> pending = [];
		await foreach ((string parentName, string partitionName) in DataSource.ExecuteReaderStreamAsync(
			sql,
			record => Task.FromResult((record.GetFieldValue<string>(0), record.GetFieldValue<string>(1))),
			cancellationToken: cancellationToken).ConfigureAwait(false))
		{
			pending.Add((parentName, partitionName));
		}

		PartitionMaintenanceRefusedException? refused = null;
		foreach ((string parentName, string partitionName) in pending)
		{
			if (!PostgreSqlIdentifiers.IsPartition(parentName, partitionName))
			{
				Logger.LogWorkflowStoreForeignPartitionSkipped(partitionName);
				continue;
			}

			try
			{
				await PartitionDdlDataSource.ExecuteNonQueryAsync(
					$"ALTER TABLE {PostgreSqlIdentifiers.PartitionedTable(parentName)} DETACH PARTITION {PostgreSqlIdentifiers.Partition(partitionName)} FINALIZE;",
					cancellationToken: cancellationToken).ConfigureAwait(false);
			}
			catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InsufficientPrivilege)
			{
				PartitionMaintenanceRefusedException refusal = Refused(partitionName, ex);
				refused ??= refusal;
			}
			catch (Exception ex) when (ex is PostgresException or NpgsqlException)
			{
				Logger.LogWorkflowStorePartitionMaintenanceFailed(partitionName, ex);
			}
		}

		return refused;
	}

	/// <summary>
	/// Drops any <c>EXECUTIONS_*</c>/<c>HISTORY_*</c> table already fully detached (per <c>WORKFLOW.FN_LIST_ORPHANED_PARTITIONS</c>)
	/// but never dropped — the signature of a crash between <c>DETACH</c> completing and <c>DROP TABLE</c> running.
	/// </summary>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <returns>The first refusal for lack of privilege, or <see langword="null"/>.</returns>
	private async Task<PartitionMaintenanceRefusedException?> DropOrphanedPartitionsAsync(CancellationToken cancellationToken)
	{
		List<string> orphaned = [];
		await foreach (string tableName in DataSource.ExecuteReaderStreamAsync(
			"SELECT * FROM WORKFLOW.FN_LIST_ORPHANED_PARTITIONS()",
			record => Task.FromResult(record.GetFieldValue<string>(0)),
			cancellationToken: cancellationToken).ConfigureAwait(false))
		{
			orphaned.Add(tableName);
		}

		PartitionMaintenanceRefusedException? refused = null;
		foreach (string tableName in orphaned)
		{
			try
			{
				await PartitionDdlDataSource.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {PostgreSqlIdentifiers.Partition(tableName)};", cancellationToken: cancellationToken).ConfigureAwait(false);
			}
			catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InsufficientPrivilege)
			{
				PartitionMaintenanceRefusedException refusal = Refused(tableName, ex);
				refused ??= refusal;
			}
			catch (Exception ex) when (ex is PostgresException or NpgsqlException)
			{
				Logger.LogWorkflowStorePartitionMaintenanceFailed(tableName, ex);
			}
		}

		return refused;
	}

	/// <summary>
	/// Purges the genuinely idle/terminal <c>INSTANCES</c> rows in every partition <c>WORKFLOW.FN_LIST_DROPPABLE_PARTITIONS</c>
	/// reports as past the configured retention window, then detaches and drops that month's partitions once none remain.
	/// </summary>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <remarks>
	/// A partition whose purge fails is skipped for this pass rather than dropped anyway — dropping it with
	/// unpurged <c>INSTANCES</c> rows still in range is exactly the orphan this ordering exists to prevent. The
	/// next maintenance pass retries it from <c>FN_LIST_DROPPABLE_PARTITIONS</c> fresh.
	/// <para>
	/// The history month is dropped only when the executions month is gone or was detached just now: dropping it under
	/// executions rows that stay would leave them without their history. A month that has only one of the two partitions,
	/// as a round that ended between the drops leaves it, has that one dropped.
	/// </para>
	/// </remarks>
	/// <returns>The first refusal for lack of privilege, or <see langword="null"/>.</returns>
	private async Task<PartitionMaintenanceRefusedException?> DropRetentionEligiblePartitionsAsync(CancellationToken cancellationToken)
	{
		List<(string Suffix, DateTime LowerBound, DateTime UpperBound, bool HasExecutions, bool HasHistory)> months = [];
		await foreach ((string, DateTime, DateTime, bool, bool) month in DataSource.ExecuteReaderStreamAsync(
			"SELECT * FROM WORKFLOW.FN_LIST_DROPPABLE_PARTITIONS(@P_RETENTION)",
			record => Task.FromResult((
				record.GetFieldValue<string>(record.GetOrdinal("partition_suffix")),
				record.GetFieldValue<DateTime>(record.GetOrdinal("partition_lower_bound")),
				record.GetFieldValue<DateTime>(record.GetOrdinal("partition_upper_bound")),
				record.GetFieldValue<bool>(record.GetOrdinal("has_executions_partition")),
				record.GetFieldValue<bool>(record.GetOrdinal("has_history_partition")))),
			parameterConfigurator: parameters => parameters.AddWithValue("P_RETENTION", Options.PartitionRetention),
			cancellationToken: cancellationToken).ConfigureAwait(false))
		{
			months.Add(month);
		}

		PartitionMaintenanceRefusedException? refused = null;
		foreach ((string suffix, DateTime lowerBound, DateTime upperBound, bool hasExecutions, bool hasHistory) in months)
		{
			if (!await PurgePartitionInstancesAsync(suffix, lowerBound, upperBound, cancellationToken).ConfigureAwait(false))
			{
				continue;
			}

			if (hasExecutions)
			{
				(bool detached, PartitionMaintenanceRefusedException? executionsRefusal) = await DetachAndDropAsync("executions", suffix, cancellationToken).ConfigureAwait(false);
				refused ??= executionsRefusal;
				if (!detached)
				{
					continue;
				}
			}

			if (hasHistory)
			{
				(_, PartitionMaintenanceRefusedException? historyRefusal) = await DetachAndDropAsync("history", suffix, cancellationToken).ConfigureAwait(false);
				refused ??= historyRefusal;
			}
		}

		return refused;
	}

	/// <summary>
	/// Purges every genuinely idle/terminal <c>INSTANCES</c> row (and its <c>MESSAGES</c>/<c>STEP_MESSAGES</c>) whose
	/// current execution falls in <c>[lowerBound, upperBound)</c>, one <see cref="PostgreSqlWorkflowStoreOptions.PartitionPurgeBatchSize"/>
	/// batch at a time, until none remain.
	/// </summary>
	/// <param name="suffix">The partition's suffix, for diagnostics only.</param>
	/// <param name="lowerBound">The partition's inclusive lower bound.</param>
	/// <param name="upperBound">The partition's exclusive upper bound.</param>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <returns><see langword="true"/> if no <c>INSTANCES</c> row is left in the range; <see langword="false"/> if one is, because it was in use or is not finished, or if a batch failed.</returns>
	private async Task<bool> PurgePartitionInstancesAsync(string suffix, DateTime lowerBound, DateTime upperBound, CancellationToken cancellationToken)
	{
		const string sql = "CALL WORKFLOW.SP_PURGE_PARTITION_INSTANCES(@P_LOWER_BOUND, @P_UPPER_BOUND, @P_LIMIT, 0, FALSE)";

		while (true)
		{
			(int DeletedCount, bool HasRemaining) batch;
			try
			{
				batch = await DataSource.ExecuteReaderFirstAsync(
					sql,
					record => Task.FromResult((record.GetFieldValue<int>(0), record.GetFieldValue<bool>(1))),
					parameterConfigurator: parameters =>
					{
						parameters.AddWithValue("P_LOWER_BOUND", AsUtc(lowerBound));
						parameters.AddWithValue("P_UPPER_BOUND", AsUtc(upperBound));
						parameters.AddWithValue("P_LIMIT", Options.PartitionPurgeBatchSize);
					},
					cancellationToken: cancellationToken).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is PostgresException or NpgsqlException)
			{
				Logger.LogWorkflowStorePartitionMaintenanceFailed(suffix, ex);
				return false;
			}

			if (batch.DeletedCount == 0)
			{
				// A row skipped because it was in use keeps its partition for a later round.
				return !batch.HasRemaining;
			}
		}
	}

	/// <summary>
	/// Deletes every <c>INSTANCES</c> row <c>WORKFLOW.SP_DELETE_HEADLESS_INSTANCES</c> reports as headless — orphaned
	/// by a partition drop that predates <c>SP_PURGE_PARTITION_INSTANCES</c> — one batch at a time, until none remain.
	/// </summary>
	/// <remarks>
	/// The calls of a round pass <c>P_FULL</c> alike: true when this store has completed no full pass yet or 24 hours
	/// have gone by on <see cref="TimeProvider"/> since the last one, which reads every instance, and false otherwise,
	/// which reads only the creation times no attached partition covers. A month that was dropped and created again has
	/// a partition but none of its executions, so only a full pass finds its orphans. The time of a full pass is kept
	/// only when its batch loop ended without an error, and it is kept in this object, so a restart makes a full pass
	/// again.
	/// </remarks>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	private async Task DeleteHeadlessInstancesAsync(CancellationToken cancellationToken)
	{
		const string sql = "CALL WORKFLOW.SP_DELETE_HEADLESS_INSTANCES(@P_LIMIT, 0, @P_FULL)";

		DateTimeOffset roundStartedAt = TimeProvider.GetUtcNow();
		long lastFullPass = Interlocked.Read(ref _lastFullHeadlessPassUtcTicks);
		bool full = lastFullPass == NO_FULL_HEADLESS_PASS
			|| roundStartedAt - new DateTimeOffset(lastFullPass, TimeSpan.Zero) >= _fullHeadlessPassInterval;

		while (true)
		{
			int deletedCount;
			try
			{
				deletedCount = await DataSource.ExecuteReaderFirstAsync(
					sql,
					record => Task.FromResult(record.GetFieldValue<int>(0)),
					parameterConfigurator: parameters =>
					{
						parameters.AddWithValue("P_LIMIT", Options.PartitionPurgeBatchSize);
						parameters.AddWithValue("P_FULL", full);
					},
					cancellationToken: cancellationToken).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is PostgresException or NpgsqlException)
			{
				Logger.LogWorkflowStorePartitionMaintenanceFailed("headless-instances", ex);
				return;
			}

			if (deletedCount == 0)
			{
				if (full)
				{
					_ = Interlocked.Exchange(ref _lastFullHeadlessPassUtcTicks, roundStartedAt.UtcTicks);
				}

				return;
			}
		}
	}

	/// <summary>
	/// Detaches (concurrently) and drops one partition table.
	/// </summary>
	/// <param name="parentTable">The unqualified parent table name (<c>executions</c> or <c>history</c>), in lower case as the catalog holds it.</param>
	/// <param name="suffix">The partition's month suffix.</param>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <returns>
	/// Whether the partition was detached, which holds even when the drop after it failed, and the refusal for lack of
	/// privilege or <see langword="null"/>.
	/// </returns>
	private async Task<(bool Detached, PartitionMaintenanceRefusedException? Refusal)> DetachAndDropAsync(string parentTable, string suffix, CancellationToken cancellationToken)
	{
		string partitionTable = $"{parentTable}_{suffix}";
		bool detached = false;
		try
		{
			await PartitionDdlDataSource.ExecuteNonQueryAsync(
				$"ALTER TABLE {PostgreSqlIdentifiers.PartitionedTable(parentTable)} DETACH PARTITION {PostgreSqlIdentifiers.Partition(partitionTable)} CONCURRENTLY;",
				cancellationToken: cancellationToken).ConfigureAwait(false);
			detached = true;
			await PartitionDdlDataSource.ExecuteNonQueryAsync(
				$"DROP TABLE IF EXISTS {PostgreSqlIdentifiers.Partition(partitionTable)};",
				cancellationToken: cancellationToken).ConfigureAwait(false);
		}
		catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InsufficientPrivilege)
		{
			return (detached, Refused(partitionTable, ex));
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			Logger.LogWorkflowStorePartitionMaintenanceFailed(partitionTable, ex);
		}

		return (detached, null);
	}

	/// <summary>Gets the data source the partition maintenance statements run on.</summary>
	private NpgsqlDataSource PartitionDdlDataSource => MaintenanceDataSource ?? DataSource;

	/// <summary>Logs a partition statement the database refused, and builds the exception the round ends with.</summary>
	/// <param name="partitionName">The partition the statement was about.</param>
	/// <param name="exception">The refusal.</param>
	/// <returns>The exception.</returns>
	private PartitionMaintenanceRefusedException Refused(string partitionName, PostgresException exception)
	{
		Logger.LogWorkflowStorePartitionMaintenanceRefused(partitionName, exception);

		string connection = MaintenanceDataSource is null
			? "the store's own data source, because no maintenance data source is registered"
			: "the maintenance data source";
		return new PartitionMaintenanceRefusedException(
			$"Partition maintenance was refused permission to detach or drop workflow.{partitionName}. The role of the maintenance connection "
			+ $"({connection}) must be a member of goldbull_owner: {exception.MessageText}",
			exception.SqlState,
			exception);
	}

	#endregion
}
