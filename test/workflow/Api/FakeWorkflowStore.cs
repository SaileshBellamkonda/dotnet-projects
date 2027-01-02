// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using EntityCleanupApplyRequest = GoldBull.Workflow.Store.EntityCleanupApplyRequest;
using EntityCleanupRequest = GoldBull.Workflow.Store.EntityCleanupRequest;

namespace GoldBull.Workflow.Api;

/// <summary>
/// A store that answers every path <see cref="Endpoints.WorkflowEndpoints"/> and
/// <see cref="Endpoints.WorkflowStoreEndpoints"/> use.
/// </summary>
/// <remarks>
/// State and entity reads are scripted through settable result properties; the store-plane (claim/lease/
/// checkpoint) surface added for <c>WorkflowStoreEndpointTests</c> follows the identical shape — a settable
/// result plus a private-set <c>Last*</c> capture property per operation. Client-backed handlers are faked
/// separately through <c>IWorkflowClient</c>; see <c>FakeWorkflowClient</c>.
/// <para>
/// Public, unlike its original scope: <c>Apps.Workflow.Server.Selenium.Tests</c> reuses this fixture via a
/// <c>ProjectReference</c>, matching this repo's fixture-reuse-over-duplication convention.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Reused from Apps.Workflow.Server.Selenium.Tests via ProjectReference.")]
public class FakeWorkflowStore : IWorkflowStore, IWorkflowStateStore, IWorkflowEntityStore, IWorkflowInsightsStore
{
	/// <summary>Gets or sets the total returned by <see cref="CountEntitiesAsync"/>.</summary>
	public long EntityCount { get; set; }

	/// <summary>Gets the last query this store was asked to count entities for.</summary>
	public WorkflowEntityQuery? LastEntityCountQuery { get; private set; }

	/// <inheritdoc/>
	public Task<long> CountEntitiesAsync(WorkflowEntityQuery query, CancellationToken cancellationToken = default)
	{
		LastEntityCountQuery = query;
		return Task.FromResult(EntityCount);
	}

	/// <summary>Gets or sets the intervals returned by <see cref="GetTrendAsync"/>.</summary>
	public IReadOnlyList<WorkflowTrendBucket> Trend { get; set; } = [];

	/// <summary>Gets the last trend query this store was asked for.</summary>
	public WorkflowTrendQuery? LastTrendQuery { get; private set; }

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<WorkflowTrendBucket>> GetTrendAsync(WorkflowTrendQuery query, CancellationToken cancellationToken = default)
	{
		LastTrendQuery = query;
		return Task.FromResult(Trend);
	}

	/// <summary>Gets the number of times <see cref="GetHistoryPageAsync"/> was called.</summary>
	public int HistoryPageReads { get; private set; }

	private readonly Lock _readsGate = new();
	private readonly List<long?> _historyPageStarts = [];
	private int _stateReads;

	/// <summary>Gets the number of times <see cref="GetWorkflowStateAsync"/> was called, which is once for each read of an instance. Safe to read while requests are served.</summary>
	public int StateReads => Volatile.Read(ref _stateReads);

	/// <summary>Gets where each call of <see cref="GetHistoryPageAsync"/> started: the sequence number it read after, or <see langword="null"/> for the start of the history.</summary>
	public IReadOnlyList<long?> HistoryPageStarts
	{
		get
		{
			lock (_readsGate)
			{
				return [.. _historyPageStarts];
			}
		}
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<WorkflowHistoryEnvelope>> GetHistoryPageAsync(
		string instanceId,
		string executionId,
		long? afterSequence,
		int? pageSize,
		CancellationToken cancellationToken = default)
	{
		HistoryPageReads++;
		lock (_readsGate)
		{
			_historyPageStarts.Add(afterSequence);
		}

		IReadOnlyList<WorkflowHistoryEnvelope> history = HistoriesById is null ? History : HistoriesById.GetValueOrDefault(instanceId) ?? [];
		IEnumerable<WorkflowHistoryEnvelope> following = history.Where(envelope => afterSequence is not { } after || envelope.SequenceNumber > after);
		return Task.FromResult<IReadOnlyList<WorkflowHistoryEnvelope>>([.. pageSize is { } size ? following.Take(size) : following]);
	}

	/// <summary>Gets or sets histories by instance id, which the paged read answers from instead of <see cref="History"/>; an id it lacks has none.</summary>
	public IReadOnlyDictionary<string, IReadOnlyList<WorkflowHistoryEnvelope>>? HistoriesById { get; set; }

	/// <summary>Gets or sets the runs a recent runs read answers from, newest first; a hidden one is returned only when asked for.</summary>
	public IReadOnlyList<WorkflowSnapshot> RecentRuns { get; set; } = [];

	/// <summary>Gets the name and count of the last recent runs read.</summary>
	public (string Name, int Count)? LastRecentRunsRead { get; private set; }

	/// <summary>Gets whether the last recent runs read asked for hidden instances, or <see langword="null"/> before any read.</summary>
	public bool? LastRecentRunsIncludeHidden { get; private set; }

	/// <inheritdoc/>
	public Task<IReadOnlyList<WorkflowSnapshot>> GetRecentRunsAsync(string name, int count, CancellationToken cancellationToken = default)
		=> GetRecentRunsAsync(name, count, includeHidden: false, cancellationToken);

	/// <inheritdoc/>
	public Task<IReadOnlyList<WorkflowSnapshot>> GetRecentRunsAsync(string name, int count, bool includeHidden, CancellationToken cancellationToken = default)
	{
		LastRecentRunsRead = (name, count);
		LastRecentRunsIncludeHidden = includeHidden;
		return Task.FromResult<IReadOnlyList<WorkflowSnapshot>>([.. RecentRuns.Where(run => includeHidden || !run.IsHidden).Take(count)]);
	}

	/// <summary>Gets or sets the page returned by <see cref="QueryChildWorkflowsAsync"/>.</summary>
	public WorkflowQueryResult ChildrenResult { get; set; } = new() { Instances = [] };

	/// <summary>Gets what the last child read asked for.</summary>
	public (string ParentInstanceId, IReadOnlyList<string> ParentExecutionIds, int PageSize, string? ContinuationToken)? LastChildRead { get; private set; }

	/// <summary>Gets or sets an exception <see cref="QueryChildWorkflowsAsync"/> throws instead of returning <see cref="ChildrenResult"/>.</summary>
	public Exception? ChildrenException { get; set; }

	/// <inheritdoc/>
	public Task<WorkflowQueryResult> QueryChildWorkflowsAsync(
		string parentInstanceId,
		IReadOnlyList<string> parentExecutionIds,
		int pageSize,
		string? continuationToken,
		CancellationToken cancellationToken = default)
	{
		LastChildRead = (parentInstanceId, parentExecutionIds, pageSize, continuationToken);
		return ChildrenException is not null ? Task.FromException<WorkflowQueryResult>(ChildrenException) : Task.FromResult(ChildrenResult);
	}

	/// <summary>Gets or sets the result returned by <see cref="QueryAsync"/>.</summary>
	public WorkflowQueryResult QueryResult { get; set; } = new() { Instances = [] };

	/// <summary>Gets or sets the snapshot returned for any instance, or <see langword="null"/> for "not found".</summary>
	public WorkflowSnapshot? Snapshot { get; set; }

	/// <summary>Gets or sets the executions returned for any instance.</summary>
	public IReadOnlyList<WorkflowSnapshot> Executions { get; set; } = [];

	/// <summary>Gets or sets the history returned for any execution.</summary>
	public IReadOnlyList<WorkflowHistoryEnvelope> History { get; set; } = [];

	/// <summary>Gets or sets the entity returned by <see cref="GetEntityAsync"/>.</summary>
	public WorkflowEntityMetadata? Entity { get; set; }

	/// <summary>Gets or sets the result returned by <see cref="QueryEntitiesAsync"/>.</summary>
	public WorkflowEntityQueryResult EntityQueryResult { get; set; } = new() { Entities = [] };

	/// <summary>Gets the last query this store was asked for, so a test can assert on what the handler built.</summary>
	public WorkflowQuery? LastQuery { get; private set; }

	/// <summary>Gets the last entity query this store was asked for.</summary>
	public WorkflowEntityQuery? LastEntityQuery { get; private set; }

	/// <summary>Gets the last instance id whose entity was requested.</summary>
	public string? LastEntityInstanceId { get; private set; }

	/// <inheritdoc/>
	public string HubName => "fake";

	/// <summary>Gets or sets an exception <see cref="QueryAsync"/> throws instead of returning <see cref="QueryResult"/>, or <see langword="null"/> for the ordinary scripted-return behaviour.</summary>
	public Exception? QueryException { get; set; }

	/// <inheritdoc/>
	public virtual Task<WorkflowQueryResult> QueryAsync(WorkflowQuery query, CancellationToken cancellationToken = default)
	{
		LastQuery = query;
		return QueryException is not null ? Task.FromException<WorkflowQueryResult>(QueryException) : Task.FromResult(QueryResult);
	}

	/// <summary>Gets or sets the counts returned by <see cref="CountAsync"/>.</summary>
	public IReadOnlyDictionary<WorkflowStatus, long> Counts { get; set; } = new Dictionary<WorkflowStatus, long>();

	/// <summary>Gets the last query this store was asked to count, so a test can assert the filter was honoured.</summary>
	public WorkflowQuery? LastCountQuery { get; private set; }

	/// <inheritdoc/>
	public virtual Task<WorkflowCountResult> CountAsync(WorkflowQuery query, CancellationToken cancellationToken = default)
	{
		LastCountQuery = query;
		return Task.FromResult(new WorkflowCountResult { CountsByStatus = Counts });
	}

	/// <summary>Gets or sets an exception <see cref="GetWorkflowStateAsync"/> throws instead of returning <see cref="Snapshot"/>, or <see langword="null"/> for the ordinary scripted-return behaviour.</summary>
	/// <remarks>Scripts an unreachable/misbehaving store — e.g. for <c>WorkflowStoreHealthCheckTests</c>, which has no other way to make this fake report unhealthy.</remarks>
	public Exception? GetWorkflowStateException { get; set; }

	/// <summary>Gets or sets snapshots by instance id. When set, state reads are answered from it instead of <see cref="Snapshot"/>, and an id it lacks is "not found".</summary>
	public IReadOnlyDictionary<string, WorkflowSnapshot>? SnapshotsById { get; set; }

	/// <summary>Gets or sets snapshots by execution id. When set, a state read that names an execution is answered from it, and an id it lacks is "not found".</summary>
	public IReadOnlyDictionary<string, WorkflowSnapshot>? SnapshotsByExecutionId { get; set; }

	/// <summary>Gets or sets the one instance id whose state read fails with a store exception, or <see langword="null"/> for none.</summary>
	public string? UnreadableInstanceId { get; set; }

	/// <inheritdoc/>
	public Task<WorkflowSnapshot?> GetWorkflowStateAsync(string instanceId, string? executionId, CancellationToken cancellationToken = default)
	{
		Interlocked.Increment(ref _stateReads);

		if (GetWorkflowStateException is not null)
		{
			return Task.FromException<WorkflowSnapshot?>(GetWorkflowStateException);
		}

		if (string.Equals(instanceId, UnreadableInstanceId, StringComparison.Ordinal))
		{
			return Task.FromException<WorkflowSnapshot?>(new WorkflowStoreException("The store could not be read."));
		}

		if (executionId is not null && SnapshotsByExecutionId is not null)
		{
			return Task.FromResult(SnapshotsByExecutionId.GetValueOrDefault(executionId));
		}

		return Task.FromResult(SnapshotsById is null ? Snapshot : SnapshotsById.GetValueOrDefault(instanceId));
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<WorkflowSnapshot>> GetAllExecutionStatesAsync(string instanceId, CancellationToken cancellationToken = default)
		=> Task.FromResult(Executions);

	/// <summary>Gets the execution whose whole history was last read, or <see langword="null"/> when none was.</summary>
	public string? LastHistoryExecutionId { get; private set; }

	/// <inheritdoc/>
	public Task<IReadOnlyList<WorkflowHistoryEnvelope>> GetHistoryEventsAsync(string instanceId, string executionId, CancellationToken cancellationToken = default)
	{
		LastHistoryExecutionId = executionId;
		return Task.FromResult(History);
	}

	/// <summary>Gets or sets the count reported by <see cref="PurgeInstancesAsync"/>.</summary>
	public int PurgeCount { get; set; }

	/// <summary>Gets the last purge filter this store was given, so a test can assert on what the handler built.</summary>
	public WorkflowPurgeFilter? LastPurgeFilter { get; private set; }

	/// <inheritdoc/>
	public Task<WorkflowPurgeResult> PurgeInstancesAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken = default)
	{
		LastPurgeFilter = filter;
		return Task.FromResult(new WorkflowPurgeResult(PurgeCount));
	}

	/// <inheritdoc/>
	public Task<WorkflowEntityMetadata?> GetEntityAsync(string instanceId, bool includeState, CancellationToken cancellationToken = default)
	{
		LastEntityInstanceId = instanceId;
		return Task.FromResult(Entity);
	}

	/// <inheritdoc/>
	public Task<WorkflowEntityQueryResult> QueryEntitiesAsync(WorkflowEntityQuery query, CancellationToken cancellationToken = default)
	{
		LastEntityQuery = query;
		return Task.FromResult(EntityQueryResult);
	}

	/// <summary>Gets or sets the messages returned by <see cref="ListEntityBacklogAsync"/>.</summary>
	public IReadOnlyList<EntityBacklogMessageEnvelope> Backlog { get; set; } = [];

	/// <inheritdoc/>
	public Task<IReadOnlyList<EntityBacklogMessageEnvelope>> ListEntityBacklogAsync(string instanceId, int limit, CancellationToken cancellationToken = default)
	{
		LastEntityInstanceId = instanceId;
		return Task.FromResult(Backlog);
	}

	/// <inheritdoc/>
	public Task<EntityCleanupResult> ListEntitiesForCleanupAsync(EntityCleanupRequest request, CancellationToken cancellationToken = default)
	{
		LastCleanupRequest = request;
		return Task.FromResult(new EntityCleanupResult { InstanceIdsWithOrphanedLocks = [], EmptyEntityInstanceIds = [] });
	}

	/// <summary>Gets the last cleanup report request this store was asked for.</summary>
	public EntityCleanupRequest? LastCleanupRequest { get; private set; }

	/// <summary>Gets or sets the entities that match the empty-entity cleanup predicate and have not been deleted, in the order they qualify.</summary>
	/// <remarks>A cleanup apply deletes from this list only what its request names, as the store contract says, so what is left is what survived.</remarks>
	public IReadOnlyList<string> EmptyEntities { get; set; } = [];

	/// <summary>Gets the last apply-cleanup request this store was given, so a test can assert on what the handler built.</summary>
	public EntityCleanupApplyRequest? LastApplyEntityCleanupRequest { get; private set; }

	/// <summary>Gets how many times <see cref="ApplyEntityCleanupAsync"/> was called.</summary>
	public int ApplyEntityCleanupCalls { get; private set; }

	/// <inheritdoc/>
	public Task<EntityCleanupApplyResult> ApplyEntityCleanupAsync(EntityCleanupApplyRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.InstanceIds);

		ApplyEntityCleanupCalls++;
		LastApplyEntityCleanupRequest = request;

		// The contract in miniature: only a named entity that still matches goes, however many others match.
		IEnumerable<string> named = EmptyEntities.Where(entity => request.InstanceIds.Contains(entity, StringComparer.Ordinal));
		List<string> deleted = [.. request.Limit is { } limit ? named.Take(limit) : named];

		EmptyEntities = [.. EmptyEntities.Where(entity => !deleted.Contains(entity))];

		return Task.FromResult(new EntityCleanupApplyResult { DeletedInstanceIds = deleted });
	}

	// ---- Store-plane surface. Scripted like every read above, for WorkflowStoreEndpointTests. ----

	/// <summary>Gets or sets the claim returned by <see cref="TryClaimWorkflowAsync"/>, or <see langword="null"/> for "nothing available".</summary>
	public WorkflowClaim? WorkflowClaimResult { get; set; }

	/// <summary>Gets or sets the claim returned by <see cref="TryClaimStepAsync"/>, or <see langword="null"/> for "nothing available".</summary>
	public StepClaim? StepClaimResult { get; set; }

	/// <summary>Gets or sets the expiry returned by <see cref="RenewWorkflowLockAsync"/>/<see cref="RenewStepLockAsync"/>.</summary>
	public DateTime RenewedLockedUntil { get; set; }

	/// <summary>Gets or sets an exception the lease-bearing store operations throw instead of completing, or <see langword="null"/> for the ordinary scripted-return behaviour.</summary>
	/// <remarks>Scripts a lost lease — e.g. <see cref="Exceptions.LeaseLostException"/> — for the 409 path <c>WorkflowStoreEndpointTests</c> exercises.</remarks>
	public Exception? StoreLeaseException { get; set; }

	/// <summary>Gets or sets an exception <see cref="CreateWorkflowAsync"/> throws instead of completing, or <see langword="null"/> for the ordinary scripted-return behaviour.</summary>
	public Exception? CreateWorkflowException { get; set; }

	/// <summary>Gets the last claim kind and timeout <see cref="TryClaimWorkflowAsync"/> was asked for.</summary>
	public (WorkflowWorkItemKind Kind, TimeSpan ReceiveTimeout)? LastWorkflowClaimRequest { get; private set; }

	/// <summary>Gets the last timeout <see cref="TryClaimStepAsync"/> was asked for.</summary>
	public TimeSpan? LastStepClaimTimeout { get; private set; }

	/// <summary>Gets the last instance id and lock token a workflow lease operation (renew, abandon, release) was given.</summary>
	public (string InstanceId, string LockToken)? LastWorkflowLock { get; private set; }

	/// <summary>Gets the last message id and lock token a step lease operation (renew, abandon) was given.</summary>
	public (string MessageId, string LockToken)? LastStepLock { get; private set; }

	/// <summary>Gets the retry delay the last workflow abandon call was given, or <see langword="null"/> if it used the immediate overload.</summary>
	public TimeSpan? LastWorkflowAbandonRetryDelay { get; private set; }

	/// <summary>Gets the retry delay the last step abandon call was given, or <see langword="null"/> if it used the immediate overload.</summary>
	public TimeSpan? LastStepAbandonRetryDelay { get; private set; }

	/// <summary>Gets the last checkpoint <see cref="CheckpointWorkflowAsync"/> was given.</summary>
	public WorkflowStoreCheckpoint? LastCheckpoint { get; private set; }

	/// <summary>Gets the last completion <see cref="CompleteStepAsync"/> was given.</summary>
	public StepCompletion? LastStepCompletion { get; private set; }

	/// <summary>Gets the last request <see cref="CreateWorkflowAsync"/> was given.</summary>
	public CreateWorkflowRequest? LastCreateWorkflowRequest { get; private set; }

	/// <summary>Gets the last messages <see cref="SendMessagesAsync"/> was given.</summary>
	public IReadOnlyList<WorkflowOutboundMessage>? LastSentMessages { get; private set; }

	/// <summary>Gets or sets an exception <see cref="SendMessagesAsync"/> throws instead of recording the messages.</summary>
	public Exception? SendMessagesException { get; set; }

	/// <inheritdoc/>
	public bool CanReviveForRerun { get; set; }

	/// <inheritdoc/>
	public bool SupportsStepLimits { get; set; }

	/// <inheritdoc/>
	public Task CreateWorkflowAsync(CreateWorkflowRequest request, CancellationToken cancellationToken = default)
	{
		LastCreateWorkflowRequest = request;
		return CreateWorkflowException is not null ? Task.FromException(CreateWorkflowException) : Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task CheckpointWorkflowAsync(WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default)
	{
		LastCheckpoint = checkpoint;
		return StoreLeaseException is not null ? Task.FromException(StoreLeaseException) : Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task CompleteStepAsync(StepCompletion completion, CancellationToken cancellationToken = default)
	{
		LastStepCompletion = completion;
		return StoreLeaseException is not null ? Task.FromException(StoreLeaseException) : Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task SendMessagesAsync(IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default)
	{
		if (SendMessagesException is not null)
		{
			return Task.FromException(SendMessagesException);
		}

		LastSentMessages = messages;
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task<WorkflowClaim?> TryClaimWorkflowAsync(WorkflowWorkItemKind kind, TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
	{
		LastWorkflowClaimRequest = (kind, receiveTimeout);
		return Task.FromResult(WorkflowClaimResult);
	}

	/// <inheritdoc/>
	public Task<StepClaim?> TryClaimStepAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
	{
		LastStepClaimTimeout = receiveTimeout;
		return Task.FromResult(StepClaimResult);
	}

	/// <inheritdoc/>
	public Task AbandonWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
	{
		LastWorkflowLock = (instanceId, lockToken);
		LastWorkflowAbandonRetryDelay = null;
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task AbandonWorkflowAsync(string instanceId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
	{
		LastWorkflowLock = (instanceId, lockToken);
		LastWorkflowAbandonRetryDelay = retryDelay;
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task AbandonStepAsync(string messageId, string lockToken, CancellationToken cancellationToken = default)
	{
		LastStepLock = (messageId, lockToken);
		LastStepAbandonRetryDelay = null;
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task AbandonStepAsync(string messageId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
	{
		LastStepLock = (messageId, lockToken);
		LastStepAbandonRetryDelay = retryDelay;
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task ReleaseWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
	{
		LastWorkflowLock = (instanceId, lockToken);
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task<DateTime> RenewWorkflowLockAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
	{
		LastWorkflowLock = (instanceId, lockToken);
		return StoreLeaseException is not null ? Task.FromException<DateTime>(StoreLeaseException) : Task.FromResult(RenewedLockedUntil);
	}

	/// <inheritdoc/>
	public Task<DateTime> RenewStepLockAsync(string messageId, string lockToken, CancellationToken cancellationToken = default)
	{
		LastStepLock = (messageId, lockToken);
		return StoreLeaseException is not null ? Task.FromException<DateTime>(StoreLeaseException) : Task.FromResult(RenewedLockedUntil);
	}

	/// <summary>Gets whether <see cref="CreateIfNotExistsAsync"/> was called, so a test can assert the admin endpoint reached the store.</summary>
	public bool CreateIfNotExistsCalled { get; private set; }

	/// <summary>Gets whether <see cref="DeleteAsync"/> was called, so a test can assert the admin endpoint reached the store.</summary>
	public bool DeleteCalled { get; private set; }

	/// <inheritdoc/>
	public Task CreateIfNotExistsAsync(CancellationToken cancellationToken = default)
	{
		CreateIfNotExistsCalled = true;
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task DeleteAsync(CancellationToken cancellationToken = default)
	{
		DeleteCalled = true;
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

	/// <inheritdoc/>
	public Task StopAsync(bool isForced, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
