// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// An <see cref="IWorkflowStore"/> that talks to a remote <c>Workflow.Api</c> deployment's store plane entirely
/// over HTTP, via <see cref="IWorkflowStoreApiClient"/>.
/// </summary>
/// <remarks>
/// <strong>A thin, faithful proxy — no local storage, no caching.</strong> Every member forwards directly to one
/// store-plane route and translates the HTTP result back into this provider's own return shape or exception. The
/// remote deployment owns every atomicity/fencing guarantee this interface promises (e.g.
/// <see cref="CheckpointWorkflowAsync"/>'s all-or-nothing contract) — this class adds nothing beyond the wire hop.
/// <para>
/// <strong>Approvals need a server that carries them.</strong> This class always offers
/// <see cref="IWorkflowApprovalStore"/>, since it cannot know what the server's store offers until it asks. A server
/// that predates the approval routes answers <c>404</c>, and one whose store lacks the facet answers <c>501</c>; both
/// surface as <see cref="WorkflowStoreConfigurationException"/>, and a checkpoint refused that way has applied nothing.
/// Upgrade the schema, then the API, then every worker, before the first workflow asks for an approval. Whoever holds a
/// store API key can write any history, approval results included, so treat store keys as fully trusted.
/// </para>
/// <para>
/// <strong>Running again needs a server that delivers it.</strong> The request travels on a route of its own, so a
/// server that predates it answers <c>404</c> instead of queueing a message it would never deliver. Upgrade the schema,
/// then the API, then every worker, before the first run again.
/// </para>
/// <para>
/// <strong>Hidden instances need a server that knows them.</strong> The flag travels inside the create request, the
/// bootstrap of a message and the query, and nothing asks the server whether it reads it: one that predates it drops the
/// field without an error, so an instance is created visible. Upgrade the schema, then the API, then every worker, before
/// the first hidden instance.
/// </para>
/// <para>
/// <strong>The step queue is read only where the server can read it.</strong> This class always offers
/// <see cref="IWorkflowStepQueueStore"/>; a server that predates its route, or whose store lacks the facet, gives
/// <see langword="null"/>, which says the state of the steps is not known.
/// </para>
/// <para>
/// <strong>Logs are kept only where the server can keep them.</strong> This class always offers
/// <see cref="IWorkflowLogStore"/>. Against a server that predates its routes, or whose store lacks the facet, an
/// append is dropped without an error, and a read gives <see langword="null"/>, which says the logs are not known. After
/// such an answer appends are dropped here, unsent, for five minutes: a worker captures logs unless told not to, and
/// must not send every batch to a server that keeps none.
/// </para>
/// <para>
/// <strong>The worker registry is kept only where the server can keep it.</strong> This class always offers
/// <see cref="IWorkflowWorkerRegistry"/>. Against a server that predates its routes, or whose store lacks the facet, a
/// registration and a removal are dropped without an error, a heartbeat finds no worker, and a list gives
/// <see langword="null"/>, which says the workers are not known.
/// </para>
/// <para>
/// <strong>The change feed follows the server's change stream.</strong> This class always offers
/// <see cref="IWorkflowChangeFeed"/>, reading <c>GET /v1/api/{taskHub}/store/changes</c>, which needs no scope beyond the
/// store plane's own. Against a server that predates the route, or whose store has no change feed, a watch is told to read
/// once and then hears nothing, and tries again after five minutes. See <see cref="WatchAsync"/>.
/// </para>
/// <para>
/// <strong>Lifecycle members reach the admin plane, which is JWT-bearer-only by design.</strong>
/// <see cref="CreateIfNotExistsAsync"/> and <see cref="DeleteAsync"/> call <c>/v1/api/{taskHub}/admin/*</c>, not
/// the store plane — and that plane explicitly rejects API-key authentication (see
/// <c>WorkflowApiPolicies.ADMIN</c>'s remarks on the server). A worker's ordinary store credential
/// (<see cref="HttpWorkflowStoreOptions.ApiKey"/>) therefore cannot provision or destroy a hub on its own; calling
/// either method without also attaching admin credentials via <c>AddHttpWorkflowStore</c>'s <c>configureClient</c>
/// hook surfaces as a translated <c>403</c> failure, not a silent no-op. This mirrors the trust-boundary the admin
/// plane's own server-side remarks describe: "a worker's ordinary store credential authorizes claiming and
/// checkpointing work, not destroying a hub's entire history."
/// </para>
/// <para>
/// <strong><see cref="DeleteAsync"/> also revokes the credential this store was configured with.</strong> Deleting a
/// hub revokes every dynamic API key issued for it, so an <see cref="HttpWorkflowStoreOptions.ApiKey"/> that was
/// issued through the admin plane stops working the moment the delete succeeds — re-creating the hub with
/// <see cref="CreateIfNotExistsAsync"/> does not bring it back. Every later store call fails with a translated
/// <c>401</c> until the operator issues a new key and the store is configured with it (a static key from the
/// deployment's configuration is not a dynamic key and is unaffected).
/// </para>
/// </remarks>
/// <param name="client">The Refit client backing every HTTP call.</param>
/// <param name="httpClient">
/// The underlying <see cref="HttpClient"/> — owned by this instance and disposed with it, since it was created
/// specifically for <paramref name="client"/> rather than resolved from <c>IHttpClientFactory</c>. See
/// <c>WorkflowStoreHttpServiceCollectionExtensions</c> for why.
/// </param>
/// <param name="hubName">The hub this store instance is bound to.</param>
/// <param name="httpClientTimeout">
/// The underlying <see cref="HttpClient.Timeout"/> the caller configured — checked against every claim call's
/// <c>receiveTimeout</c> before the call is made. See <see cref="HttpWorkflowStoreOptions.HttpClientTimeout"/>.
/// </param>
/// <param name="meterFactory">Optional factory for creating this instance's telemetry meter — see <see cref="StoreMetrics"/>.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "Instantiated via dependency injection and registered as IWorkflowStore.")]
internal sealed partial class HttpWorkflowStore(IWorkflowStoreApiClient client, HttpClient httpClient, string hubName, TimeSpan httpClientTimeout, IMeterFactory? meterFactory = null) : IWorkflowStore, IWorkflowApprovalStore, IWorkflowStepQueueStore, IWorkflowLogStore, IWorkflowWorkerRegistry, IDisposable, IAsyncDisposable
{
	/// <summary>The problem type the store plane gives a query whose continuation token belongs to the other sort order.</summary>
	private const string CONTINUATION_TOKEN_MISMATCH_PROBLEM_TYPE = "urn:goldbull:workflow:continuation-token-mismatch";

	/// <summary>The problem type of a <c>404</c> for a write that found its hub deleted.</summary>
	private const string HUB_NOT_FOUND_PROBLEM_TYPE = "urn:goldbull:workflow:hub-not-found";

	/// <summary>How long log appends stay unsent after the server answered that it cannot keep them.</summary>
	private static readonly TimeSpan _logAppendPause = TimeSpan.FromMinutes(5);

	private readonly StoreMetrics _metrics = new(meterFactory);
	private bool _disposed;

	// The timestamp of the last append the server could not keep, or zero while it keeps them.
	private long _logAppendRefusedAt;

	/// <summary>Gets the clock the pause of log appends is measured on.</summary>
	internal TimeProvider TimeProvider { get; init; } = TimeProvider.System;

	/// <inheritdoc/>
	public string HubName { get; } = hubName;

	/// <summary>Disposes the owned <see cref="HttpClient"/>.</summary>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		// The watches first: they read through the client that is disposed next.
		EndChangeFeeds(permanently: true);
		_changeFeedStop.Dispose();
		httpClient.Dispose();
		_disposed = true;
	}

	/// <summary>
	/// Disposes the owned <see cref="HttpClient"/>. <c>HttpClient.Dispose()</c> is inherently synchronous,
	/// so this delegates to <see cref="Dispose"/> rather than duplicating the teardown — provided for callers
	/// (including <c>Workflow.Store.ConformanceKit</c>'s own teardown) that only look for <see cref="IAsyncDisposable"/>.
	/// </summary>
	public ValueTask DisposeAsync()
	{
		Dispose();
		return ValueTask.CompletedTask;
	}

	#region IWorkflowStoreLifecycle

	/// <inheritdoc/>
	/// <exception cref="WorkflowStoreException">The underlying HTTP call failed, including a <c>403</c> when only a store-plane API key is configured — see this type's remarks.</exception>
	public async Task CreateIfNotExistsAsync(CancellationToken cancellationToken = default)
	{
		ApiResponse<string> response = await ExecuteAsync(StoreMetrics.OPERATION_CREATE_HUB, ct => client.CreateHubAsync(HubName, ct), cancellationToken).ConfigureAwait(false);
		if (!response.IsSuccessStatusCode)
		{
			throw TranslateFailure(response);
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Revokes every dynamic API key issued for the hub — including this store's own
	/// <see cref="HttpWorkflowStoreOptions.ApiKey"/> when it was issued through the admin plane. After a successful
	/// delete, store-plane calls return <c>401</c> (translated to <see cref="WorkflowStoreException"/>) until a new key
	/// is issued and configured, even if the hub is created again; see this type's remarks.
	/// </remarks>
	/// <exception cref="WorkflowStoreException">The underlying HTTP call failed, including a <c>403</c> when only a store-plane API key is configured — see this type's remarks.</exception>
	public async Task DeleteAsync(CancellationToken cancellationToken = default)
	{
		ApiResponse<string> response = await ExecuteAsync(StoreMetrics.OPERATION_DELETE_HUB, ct => client.DeleteHubAsync(HubName, ct), cancellationToken).ConfigureAwait(false);
		if (!response.IsSuccessStatusCode)
		{
			throw TranslateFailure(response);
		}
	}

	/// <inheritdoc/>
	/// <remarks>A no-op: an HTTP-backed store holds no background connection or listener to start.</remarks>
	public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

	/// <inheritdoc/>
	/// <remarks>Holds no connection to close, for the reason given on <see cref="StartAsync"/>, but ends every watch of the change feed: they end without an error, and a watch begun later runs.</remarks>
	public Task StopAsync(bool isForced, CancellationToken cancellationToken = default)
	{
		EndChangeFeeds(permanently: false);
		return Task.CompletedTask;
	}

	#endregion

	#region IWorkflowMessageTransport

	/// <inheritdoc/>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="receiveTimeout"/> would meet or exceed <see cref="HttpWorkflowStoreOptions.HttpClientTimeout"/> — see that property's remarks.</exception>
	public async Task<WorkflowClaim?> TryClaimWorkflowAsync(WorkflowWorkItemKind kind, TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
	{
		GuardReceiveTimeout(receiveTimeout);

		ApiResponse<WorkflowClaim> response = await ExecuteAsync(
			StoreMetrics.OPERATION_CLAIM_WORKFLOW,
			ct => client.ClaimWorkflowAsync(HubName, new ClaimWorkflowRequest { Kind = kind, ReceiveTimeout = receiveTimeout }, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NoContent => null,
			_ when response.IsSuccessStatusCode => response.Content,
			_ => throw TranslateFailure(response),
		};
	}

	/// <inheritdoc/>
	public async Task<DateTime> RenewWorkflowLockAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		ApiResponse<RenewLockResponse> response = await ExecuteAsync(
			StoreMetrics.OPERATION_RENEW_WORKFLOW_LOCK,
			ct => client.RenewWorkflowLockAsync(HubName, new WorkflowLockRequest { InstanceId = instanceId, LockToken = lockToken }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateLeaseFailure(response);
		}

		return response.Content!.LockedUntil;
	}

	/// <inheritdoc/>
	public async Task AbandonWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_ABANDON_WORKFLOW,
			ct => client.AbandonWorkflowAsync(HubName, new WorkflowLockRequest { InstanceId = instanceId, LockToken = lockToken }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateFailure(response);
		}
	}

	/// <inheritdoc/>
	public async Task AbandonWorkflowAsync(string instanceId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_ABANDON_WORKFLOW,
			ct => client.AbandonWorkflowAsync(HubName, new WorkflowLockRequest { InstanceId = instanceId, LockToken = lockToken, RetryDelay = retryDelay }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateFailure(response);
		}
	}

	/// <inheritdoc/>
	public async Task ReleaseWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_RELEASE_WORKFLOW,
			ct => client.ReleaseWorkflowAsync(HubName, new WorkflowLockRequest { InstanceId = instanceId, LockToken = lockToken }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateFailure(response);
		}
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="receiveTimeout"/> would meet or exceed <see cref="HttpWorkflowStoreOptions.HttpClientTimeout"/> — see that property's remarks.</exception>
	public async Task<StepClaim?> TryClaimStepAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
	{
		GuardReceiveTimeout(receiveTimeout);

		ApiResponse<StepClaim> response = await ExecuteAsync(
			StoreMetrics.OPERATION_CLAIM_STEP,
			ct => client.ClaimStepAsync(HubName, new ClaimStepRequest { ReceiveTimeout = receiveTimeout }, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NoContent => null,
			_ when response.IsSuccessStatusCode => response.Content,
			_ => throw TranslateFailure(response),
		};
	}

	/// <inheritdoc/>
	public async Task<DateTime> RenewStepLockAsync(string messageId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(messageId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		ApiResponse<RenewLockResponse> response = await ExecuteAsync(
			StoreMetrics.OPERATION_RENEW_STEP_LOCK,
			ct => client.RenewStepLockAsync(HubName, new StepLockRequest { MessageId = messageId, LockToken = lockToken }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateLeaseFailure(response);
		}

		return response.Content!.LockedUntil;
	}

	/// <inheritdoc/>
	public async Task AbandonStepAsync(string messageId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(messageId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_ABANDON_STEP,
			ct => client.AbandonStepAsync(HubName, new StepLockRequest { MessageId = messageId, LockToken = lockToken }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateFailure(response);
		}
	}

	/// <inheritdoc/>
	public async Task AbandonStepAsync(string messageId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(messageId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_ABANDON_STEP,
			ct => client.AbandonStepAsync(HubName, new StepLockRequest { MessageId = messageId, LockToken = lockToken, RetryDelay = retryDelay }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateFailure(response);
		}
	}

	/// <inheritdoc/>
	/// <remarks>Messages that ask a finished instance to run again take a route of their own, which only a server that delivers them has.</remarks>
	/// <exception cref="WorkflowStoreConfigurationException">A message asks for a run again and the server cannot deliver it; nothing was sent.</exception>
	public async Task SendMessagesAsync(IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(messages);

		if (messages.Count == 0)
		{
			return;
		}

		bool asksToRunAgain = messages.Any(static message => message.RevivesForRerun);
		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_SEND_MESSAGES,
			ct => asksToRunAgain
				? client.SendRerunMessagesAsync(HubName, messages, ct)
				: client.SendMessagesAsync(HubName, messages, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw asksToRunAgain ? TranslateRerunFailure(response) : TranslateFailure(response);
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Always <see langword="true"/>, since this class cannot know what the server's store offers until it sends. A server
	/// that predates the route answers <c>404</c>, and one whose store cannot revive answers <c>501</c>; both surface from
	/// <see cref="SendMessagesAsync"/> with nothing sent.
	/// </remarks>
	public bool CanReviveForRerun => true;

	#endregion

	#region IWorkflowStore

	/// <inheritdoc/>
	/// <remarks>A checkpoint carrying approvals takes a route of its own, which only a server that applies them has.</remarks>
	/// <exception cref="WorkflowStoreConfigurationException">The checkpoint carries approvals and the server cannot apply them; nothing was applied.</exception>
	public async Task CheckpointWorkflowAsync(WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(checkpoint);

		bool carriesApprovals = checkpoint.Approvals is not null;
		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_CHECKPOINT_WORKFLOW,
			ct => carriesApprovals
				? client.CheckpointWorkflowWithApprovalsAsync(HubName, checkpoint, ct)
				: client.CheckpointWorkflowAsync(HubName, checkpoint, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			// A lost lease is a 409 on either route; only the approval route's 404 and 501 mean anything of their own.
			throw carriesApprovals && response.StatusCode != HttpStatusCode.Conflict
				? TranslateApprovalFailure(response)
				: TranslateLeaseFailure(response);
		}
	}

	/// <inheritdoc/>
	public async Task CompleteStepAsync(StepCompletion completion, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(completion);

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_COMPLETE_STEP,
			ct => client.CompleteStepAsync(HubName, completion, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateLeaseFailure(response);
		}
	}

	/// <inheritdoc/>
	public async Task CreateWorkflowAsync(CreateWorkflowRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_CREATE_WORKFLOW,
			ct => client.CreateWorkflowAsync(HubName, request, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateCreateFailure(response);
		}
	}

	#endregion

	#region IWorkflowStateStore

	/// <inheritdoc/>
	/// <remarks>
	/// A <c>404</c> here means "no such instance or execution," per this member's own contract — never translated
	/// into <see cref="HubNotFoundException"/>. The store-plane route answers an identical bare <c>404</c> for an
	/// unknown hub, which this single-hub-bound client cannot distinguish from "not found" on a read route (the
	/// local providers this interface also describes have the same limitation: a store already bound to one hub
	/// has no way to report "hub not found" from a state read either).
	/// </remarks>
	public async Task<WorkflowSnapshot?> GetWorkflowStateAsync(string instanceId, string? executionId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		ApiResponse<WorkflowSnapshot> response = await ExecuteAsync(
			StoreMetrics.OPERATION_GET_WORKFLOW_STATE,
			ct => client.GetWorkflowStateAsync(HubName, instanceId, executionId, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NotFound => null,
			_ when response.IsSuccessStatusCode => response.Content,
			_ => throw TranslateFailure(response),
		};
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<WorkflowSnapshot>> GetAllExecutionStatesAsync(string instanceId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		ApiResponse<IReadOnlyList<WorkflowSnapshot>> response = await ExecuteAsync(
			StoreMetrics.OPERATION_GET_ALL_EXECUTION_STATES,
			ct => client.GetAllExecutionStatesAsync(HubName, instanceId, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NotFound => [],
			_ when response.IsSuccessStatusCode => response.Content ?? [],
			_ => throw TranslateFailure(response),
		};
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<WorkflowHistoryEnvelope>> GetHistoryEventsAsync(string instanceId, string executionId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(executionId);

		ApiResponse<IReadOnlyList<WorkflowHistoryEnvelope>> response = await ExecuteAsync(
			StoreMetrics.OPERATION_GET_HISTORY_EVENTS,
			ct => client.GetHistoryEventsAsync(HubName, instanceId, executionId, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NotFound => [],
			_ when response.IsSuccessStatusCode => response.Content ?? [],
			_ => throw TranslateFailure(response),
		};
	}

	/// <inheritdoc/>
	/// <exception cref="ContinuationTokenMismatchException">The continuation token was issued for the other sort order (the store plane's <c>400</c> of that problem type).</exception>
	/// <exception cref="WorkflowStoreException">The underlying HTTP call failed.</exception>
	public async Task<WorkflowQueryResult> QueryAsync(WorkflowQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);

		ApiResponse<WorkflowQueryResult> response = await ExecuteAsync(
			StoreMetrics.OPERATION_QUERY,
			ct => client.QueryAsync(HubName, query, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateQueryFailure(response);
		}

		return response.Content!;
	}

	/// <inheritdoc/>
	public async Task<WorkflowCountResult> CountAsync(WorkflowQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);

		ApiResponse<WorkflowCountResult> response = await ExecuteAsync(
			StoreMetrics.OPERATION_COUNT,
			ct => client.CountAsync(HubName, query, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateFailure(response);
		}

		return response.Content!;
	}

	/// <inheritdoc/>
	public async Task<WorkflowPurgeResult> PurgeInstancesAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(filter);

		ApiResponse<WorkflowPurgeResult> response = await ExecuteAsync(
			StoreMetrics.OPERATION_PURGE,
			ct => client.PurgeInstancesAsync(HubName, filter, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateFailure(response);
		}

		return response.Content!;
	}

	#endregion

	#region IWorkflowStepQueueStore

	/// <inheritdoc/>
	/// <remarks>
	/// <see langword="null"/> when the server answers <c>404</c>, as one that predates the route does, or <c>501</c>, as one
	/// whose store lacks the facet does. A read for display has nothing to retry or fail in either case.
	/// </remarks>
	public async Task<IReadOnlyList<WorkflowStepQueueEntry>?> GetStepQueueAsync(string instanceId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		ApiResponse<IReadOnlyList<WorkflowStepQueueEntry>> response = await ExecuteAsync(
			StoreMetrics.OPERATION_GET_STEP_QUEUE,
			ct => client.GetStepQueueAsync(HubName, instanceId, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NotFound or HttpStatusCode.NotImplemented => null,
			_ when response.IsSuccessStatusCode => response.Content ?? [],
			_ => throw TranslateFailure(response),
		};
	}

	#endregion

	#region IWorkflowLogStore

	/// <inheritdoc/>
	/// <remarks>
	/// Dropped without an error when the server answers <c>404</c>, as one that predates the route does, or <c>501</c>, as
	/// one whose store lacks the facet does: logs are kept on a best-effort basis. Appends made in the five minutes after
	/// such an answer are dropped without being sent; the first one after that asks again, so an upgraded server is
	/// picked up without restarting the caller. A <c>404</c> that says the hub was deleted throws
	/// <see cref="HubNotFoundException"/> instead.
	/// </remarks>
	public async Task AppendLogsAsync(WorkflowLogAppendRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		long refusedAt = Volatile.Read(ref _logAppendRefusedAt);
		if (refusedAt != 0 && TimeProvider.GetElapsedTime(refusedAt) < _logAppendPause)
		{
			return;
		}

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_APPEND_LOGS,
			ct => client.AppendLogsAsync(HubName, request, ct),
			cancellationToken).ConfigureAwait(false);

		if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NotImplemented && !IsDeletedHub(response))
		{
			Volatile.Write(ref _logAppendRefusedAt, TimeProvider.GetTimestamp());
			return;
		}

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateFailure(response);
		}

		Volatile.Write(ref _logAppendRefusedAt, 0);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <see langword="null"/> when the server answers <c>404</c>, as one that predates the route does, or <c>501</c>, as one
	/// whose store lacks the facet does.
	/// </remarks>
	public async Task<IReadOnlyList<WorkflowLogEntry>?> GetLogsAsync(WorkflowLogQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);

		ApiResponse<IReadOnlyList<WorkflowLogEntry>> response = await ExecuteAsync(
			StoreMetrics.OPERATION_GET_LOGS,
			ct => client.GetLogsAsync(HubName, query, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NotFound or HttpStatusCode.NotImplemented => null,
			_ when response.IsSuccessStatusCode => response.Content ?? [],
			_ => throw TranslateFailure(response),
		};
	}

	#endregion

	#region IWorkflowApprovalStore

	/// <inheritdoc/>
	/// <exception cref="WorkflowStoreConfigurationException">The server cannot serve approvals.</exception>
	public async Task<WorkflowApproval?> GetApprovalAsync(string approvalId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(approvalId);

		ApiResponse<WorkflowApproval> response = await ExecuteAsync(
			StoreMetrics.OPERATION_GET_APPROVAL,
			ct => client.GetApprovalAsync(HubName, approvalId, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NoContent => null,
			_ when response.IsSuccessStatusCode => response.Content,
			_ => throw TranslateApprovalFailure(response),
		};
	}

	/// <inheritdoc/>
	/// <exception cref="WorkflowStoreConfigurationException">The server cannot serve approvals.</exception>
	public async Task<WorkflowApprovalQueryResult> QueryApprovalsAsync(WorkflowApprovalQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);

		ApiResponse<WorkflowApprovalQueryResult> response = await ExecuteAsync(
			StoreMetrics.OPERATION_QUERY_APPROVALS,
			ct => client.QueryApprovalsAsync(HubName, query, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateApprovalFailure(response);
		}

		return response.Content!;
	}

	/// <inheritdoc/>
	/// <exception cref="WorkflowStoreConfigurationException">The server cannot serve approvals.</exception>
	public async Task<WorkflowApprovalResolveResult> ResolveApprovalAsync(WorkflowStoreApprovalResolution resolution, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(resolution);

		ApiResponse<ResolveApprovalResponse> response = await ExecuteAsync(
			StoreMetrics.OPERATION_RESOLVE_APPROVAL,
			ct => client.ResolveApprovalAsync(HubName, resolution, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateApprovalFailure(response);
		}

		return response.Content!.Result;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="receiveTimeout"/> would meet or exceed <see cref="HttpWorkflowStoreOptions.HttpClientTimeout"/> — see that property's remarks.</exception>
	/// <exception cref="WorkflowStoreConfigurationException">The server cannot serve approvals.</exception>
	public async Task<WorkflowApprovalNoticeClaim?> TryClaimApprovalNoticeAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
	{
		GuardReceiveTimeout(receiveTimeout);

		ApiResponse<WorkflowApprovalNoticeClaim> response = await ExecuteAsync(
			StoreMetrics.OPERATION_CLAIM_APPROVAL_NOTICE,
			ct => client.ClaimApprovalNoticeAsync(HubName, new ClaimApprovalNoticeRequest { ReceiveTimeout = receiveTimeout }, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NoContent => null,
			_ when response.IsSuccessStatusCode => response.Content,
			_ => throw TranslateApprovalFailure(response),
		};
	}

	/// <inheritdoc/>
	/// <exception cref="LeaseLostException">The notice was claimed again since, or no longer exists (the store plane's <c>409</c>).</exception>
	/// <exception cref="WorkflowStoreConfigurationException">The server cannot serve approvals.</exception>
	public async Task AcknowledgeApprovalNoticeAsync(string noticeId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(noticeId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_ACKNOWLEDGE_APPROVAL_NOTICE,
			ct => client.AcknowledgeApprovalNoticeAsync(HubName, new ApprovalNoticeLockRequest { NoticeId = noticeId, LockToken = lockToken }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw response.StatusCode == HttpStatusCode.Conflict
				? TranslateLeaseFailure(response)
				: TranslateApprovalFailure(response);
		}
	}

	/// <inheritdoc/>
	/// <exception cref="WorkflowStoreConfigurationException">The server cannot serve approvals.</exception>
	public async Task AbandonApprovalNoticeAsync(string noticeId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(noticeId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_ABANDON_APPROVAL_NOTICE,
			ct => client.AbandonApprovalNoticeAsync(HubName, new ApprovalNoticeLockRequest { NoticeId = noticeId, LockToken = lockToken, RetryDelay = retryDelay }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateApprovalFailure(response);
		}
	}

	#endregion

	#region IWorkflowWorkerRegistry

	/// <inheritdoc/>
	/// <remarks>
	/// Dropped without an error when the server answers <c>404</c>, as one that predates the route does, or <c>501</c>, as
	/// one whose store lacks the facet does. A <c>404</c> that says the hub was deleted throws
	/// <see cref="HubNotFoundException"/> instead.
	/// </remarks>
	public async Task RegisterWorkerAsync(WorkflowWorkerRegistration registration, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(registration);
		if (WorkflowWorkerRegistryLimits.Validate(registration) is { } problem)
		{
			throw new ArgumentException(problem, nameof(registration));
		}

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_REGISTER_WORKER,
			ct => client.RegisterWorkerAsync(HubName, registration, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode
			&& (response.StatusCode is not (HttpStatusCode.NotFound or HttpStatusCode.NotImplemented) || IsDeletedHub(response)))
		{
			throw TranslateFailure(response);
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <see langword="false"/> when the server answers <c>404</c> or <c>501</c>, so that a server upgraded while the
	/// worker runs is registered with at the next heartbeat.
	/// </remarks>
	public async Task<bool> HeartbeatWorkerAsync(string workerId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(workerId);

		ApiResponse<WorkerHeartbeatResponse> response = await ExecuteAsync(
			StoreMetrics.OPERATION_HEARTBEAT_WORKER,
			ct => client.HeartbeatWorkerAsync(HubName, new WorkerIdRequest { WorkerId = workerId }, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NotFound or HttpStatusCode.NotImplemented => false,
			_ when response.IsSuccessStatusCode => response.Content?.Known ?? false,
			_ => throw TranslateFailure(response),
		};
	}

	/// <inheritdoc/>
	/// <remarks>Does nothing when the server answers <c>404</c> or <c>501</c>.</remarks>
	public async Task RemoveWorkerAsync(string workerId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(workerId);

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_REMOVE_WORKER,
			ct => client.RemoveWorkerAsync(HubName, new WorkerIdRequest { WorkerId = workerId }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode && response.StatusCode is not (HttpStatusCode.NotFound or HttpStatusCode.NotImplemented))
		{
			throw TranslateFailure(response);
		}
	}

	/// <inheritdoc/>
	/// <remarks><see langword="null"/> when the server answers <c>404</c> or <c>501</c>.</remarks>
	public async Task<IReadOnlyList<WorkflowWorkerInfo>?> ListWorkersAsync(CancellationToken cancellationToken = default)
	{
		ApiResponse<IReadOnlyList<WorkflowWorkerInfo>> response = await ExecuteAsync(
			StoreMetrics.OPERATION_LIST_WORKERS,
			ct => client.ListWorkersAsync(HubName, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NotFound or HttpStatusCode.NotImplemented => null,
			_ when response.IsSuccessStatusCode => response.Content ?? [],
			_ => throw TranslateFailure(response),
		};
	}

	#endregion

	#region Transport and translation

	/// <summary>
	/// Ensures a claim's requested wait cannot outlast the client's own transport timeout — see
	/// <see cref="HttpWorkflowStoreOptions.HttpClientTimeout"/>.
	/// </summary>
	/// <param name="receiveTimeout">The caller's requested wait.</param>
	private void GuardReceiveTimeout(TimeSpan receiveTimeout)
	{
		if (receiveTimeout >= httpClientTimeout)
		{
			throw new ArgumentOutOfRangeException(
				nameof(receiveTimeout),
				receiveTimeout,
				$"The requested receive timeout ({receiveTimeout}) must be shorter than {nameof(HttpWorkflowStoreOptions)}.{nameof(HttpWorkflowStoreOptions.HttpClientTimeout)} " +
				$"({httpClientTimeout}), or a legitimate empty-queue wait is aborted by the transport before the server would have answered.");
		}
	}

	/// <summary>
	/// Runs one Refit call, translating a transport-level failure (as opposed to a non-success HTTP status, which
	/// <see cref="ApiResponse{T}"/> already represents without throwing) into <see cref="TransientWorkflowStoreException"/>.
	/// </summary>
	/// <typeparam name="T">The response payload type.</typeparam>
	/// <param name="operation">One of <see cref="StoreMetrics"/>'s <c>OPERATION_*</c> values.</param>
	/// <param name="call">The Refit call to run.</param>
	/// <param name="cancellationToken">The caller's own cancellation token, so a genuine caller-requested cancellation is never mistaken for a transport timeout.</param>
	private async Task<ApiResponse<T>> ExecuteAsync<T>(string operation, Func<CancellationToken, Task<ApiResponse<T>>> call, CancellationToken cancellationToken)
	{
		long start = Stopwatch.GetTimestamp();
		try
		{
			ApiResponse<T> response = await call(cancellationToken).ConfigureAwait(false);
			_metrics.RecordRequest(operation, StoreMetrics.OUTCOME_SUCCESS, start);
			return response;
		}
		catch (HttpRequestException ex)
		{
			_metrics.RecordRequest(operation, StoreMetrics.OUTCOME_TRANSPORT_ERROR, start);
			throw new TransientWorkflowStoreException(ex.Message, ex.HttpRequestError.ToString(), ex);
		}
		catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
		{
			_metrics.RecordRequest(operation, StoreMetrics.OUTCOME_TRANSPORT_ERROR, start);

			// The transport's own HttpClient.Timeout fired rather than the caller's token - always transient.
			throw new TransientWorkflowStoreException("The request to the store plane timed out.", providerErrorCode: null, ex);
		}
	}

	/// <summary>Translates a non-success response into the generic failure family: <c>404</c> → hub not found, <c>5xx</c> → transient, anything else → the base exception.</summary>
	/// <param name="response">The failed response.</param>
	/// <returns>The translated exception.</returns>
	private static WorkflowStoreException TranslateFailure<T>(ApiResponse<T> response)
	{
		string message = DescribeFailure(response);

		return response.StatusCode switch
		{
			HttpStatusCode.NotFound => new HubNotFoundException(message, response.StatusCode.ToString()),
			>= HttpStatusCode.InternalServerError => new TransientWorkflowStoreException(message, response.StatusCode.ToString()),
			_ => new WorkflowStoreException(message, response.StatusCode.ToString()),
		};
	}

	/// <summary>Like <see cref="TranslateFailure{T}"/>, but a <c>409</c> means the claim's lease was lost.</summary>
	/// <param name="response">The failed response.</param>
	/// <returns>The translated exception.</returns>
	private static WorkflowStoreException TranslateLeaseFailure<T>(ApiResponse<T> response)
		=> response.StatusCode == HttpStatusCode.Conflict
			? new LeaseLostException(DescribeFailure(response), response.StatusCode.ToString())
			: TranslateFailure(response);

	/// <summary>
	/// Like <see cref="TranslateFailure{T}"/>, but for a route a server need not have: a <c>404</c> or <c>501</c> means
	/// this server cannot serve approvals for the hub.
	/// </summary>
	/// <param name="response">The failed response.</param>
	/// <returns>The translated exception.</returns>
	/// <remarks>
	/// A configuration failure rather than <see cref="HubNotFoundException"/>: the engine retries it without counting it
	/// against the workflow, which has done nothing wrong and carries on once the server is upgraded.
	/// </remarks>
	private static WorkflowStoreException TranslateApprovalFailure<T>(ApiResponse<T> response)
		=> response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NotImplemented
			? new WorkflowStoreConfigurationException(
				$"The store plane cannot serve approvals for this task hub: the hub is unknown, the server predates approvals, or its store does not implement them. {DescribeFailure(response)}",
				response.StatusCode.ToString())
			: TranslateFailure(response);

	/// <summary>Like <see cref="TranslateApprovalFailure{T}"/>, for the route that takes a request to run again.</summary>
	/// <param name="response">The failed response.</param>
	/// <returns>The translated exception.</returns>
	private static WorkflowStoreException TranslateRerunFailure<T>(ApiResponse<T> response)
		=> response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NotImplemented && !IsDeletedHub(response)
			? new WorkflowStoreConfigurationException(
				$"The store plane cannot deliver a request to run again for this task hub: the hub is unknown, the server predates running again, or its store cannot revive a finished instance. Nothing was sent. {DescribeFailure(response)}",
				response.StatusCode.ToString())
			: TranslateFailure(response);

	/// <summary>Like <see cref="TranslateFailure{T}"/>, but a <c>409</c> means an instance with that id already exists and a <c>400</c> means the dedupe statuses were invalid.</summary>
	/// <param name="response">The failed response.</param>
	/// <returns>The translated exception.</returns>
	private static WorkflowStoreException TranslateCreateFailure<T>(ApiResponse<T> response)
		=> response.StatusCode switch
		{
			HttpStatusCode.Conflict => new WorkflowInstanceAlreadyExistsException(DescribeFailure(response), response.StatusCode.ToString()),
			HttpStatusCode.BadRequest => new InvalidDedupeStatusException(DescribeFailure(response), response.StatusCode.ToString()),
			_ => TranslateFailure(response),
		};

	/// <summary>Like <see cref="TranslateFailure{T}"/>, but a <c>400</c> of the token-mismatch problem type means the continuation token belongs to the other sort order.</summary>
	/// <param name="response">The failed response.</param>
	/// <returns>The translated exception.</returns>
	private static WorkflowStoreException TranslateQueryFailure<T>(ApiResponse<T> response)
		=> response.StatusCode == HttpStatusCode.BadRequest && HasProblemType(response, CONTINUATION_TOKEN_MISMATCH_PROBLEM_TYPE)
			? new ContinuationTokenMismatchException(DescribeFailure(response), response.StatusCode.ToString())
			: TranslateFailure(response);

	/// <summary>Determines whether a failed response says the task hub was deleted, rather than that the server has no such route.</summary>
	/// <param name="response">The failed response.</param>
	/// <returns><see langword="true"/> for a <c>404</c> of the hub-not-found problem type.</returns>
	private static bool IsDeletedHub<T>(ApiResponse<T> response)
		=> response.StatusCode == HttpStatusCode.NotFound && HasProblemType(response, HUB_NOT_FOUND_PROBLEM_TYPE);

	/// <summary>Determines whether a failed response carries problem details of one particular type.</summary>
	/// <param name="response">The failed response.</param>
	/// <param name="problemType">The problem type to look for.</param>
	/// <returns><see langword="true"/> when the body is a JSON object whose <c>type</c> is <paramref name="problemType"/>.</returns>
	private static bool HasProblemType<T>(ApiResponse<T> response, string problemType)
	{
		if (!response.HasResponseError(out ApiException? apiException) || apiException?.Content is not { Length: > 0 } content)
		{
			return false;
		}

		try
		{
			using JsonDocument problem = JsonDocument.Parse(content);
			return problem.RootElement.ValueKind == JsonValueKind.Object
				&& problem.RootElement.TryGetProperty("type", out JsonElement type)
				&& type.ValueKind == JsonValueKind.String
				&& type.ValueEquals(problemType);
		}
		catch (JsonException)
		{
			// A body that is not the store plane's, such as a proxy's error page.
			return false;
		}
	}

	/// <summary>Builds a diagnostic message from a failed response's problem-details body, falling back to the bare status code.</summary>
	/// <param name="response">The failed response.</param>
	/// <returns>The message.</returns>
	private static string DescribeFailure<T>(ApiResponse<T> response)
	{
		if (response.HasResponseError(out ApiException? apiException))
		{
			return apiException?.Content is { Length: > 0 } content
				? content
				: $"The store plane returned {(int?)response.StatusCode} {response.StatusCode}.";
		}
		return response.Error?.Message
			?? "The request to the store plane failed, but no further error details were captured.";
	}
	#endregion
}
