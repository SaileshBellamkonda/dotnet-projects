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
/// <strong>Step limits need a server that enforces them.</strong> A checkpoint or a send with a step that has a limit, a
/// priority or a fairness key takes a route of its own. A server that predates it answers <c>404</c>, and one whose store
/// enforces no limits answers <c>501</c>; both surface as <see cref="WorkflowStoreConfigurationException"/> with nothing
/// written. This class does not offer <see cref="IWorkflowLimitStore"/>, so limits and fairness are declared on the server.
/// Upgrade the schema, then the API, then every worker, before the first step with a limit.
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
/// <strong>Connectors are read and never written.</strong> This class offers <see cref="IWorkflowConnectorStore"/> and not
/// <see cref="IWorkflowConnectorPublishingStore"/>, and the store plane has no route that would publish. A refused read, a
/// server without the routes and a store without connectors surface as <see cref="WorkflowStoreConfigurationException"/>;
/// any other failure as <see cref="TransientWorkflowStoreException"/>.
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
internal sealed partial class HttpWorkflowStore(IWorkflowStoreApiClient client, HttpClient httpClient, string hubName, TimeSpan httpClientTimeout, IMeterFactory? meterFactory = null) : IWorkflowStore, IWorkflowApprovalStore, IWorkflowStepQueueStore, IWorkflowLogStore, IWorkflowWorkerRegistry, IWorkflowConnectorStore, IDisposable, IAsyncDisposable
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

	#region IWorkflowStore

	/// <inheritdoc/>
	/// <remarks>
	/// A checkpoint with a step that has a limit, a priority or a fairness key takes a route of its own, which only a server
	/// that enforces them has. Otherwise one carrying approvals takes another, which only a server that applies them has.
	/// </remarks>
	/// <exception cref="WorkflowStoreConfigurationException">The server cannot enforce the limits or apply the approvals of the checkpoint; nothing was applied.</exception>
	public async Task CheckpointWorkflowAsync(WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(checkpoint);

		bool carriesLimits = CarriesStepLimits(checkpoint.StepMessages)
			|| CarriesStepLimits(checkpoint.WorkflowMessages)
			|| CarriesStepLimits(checkpoint.TimerMessages);
		bool carriesApprovals = checkpoint.Approvals is not null;
		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_CHECKPOINT_WORKFLOW,
			ct => carriesLimits
				? client.CheckpointWorkflowWithLimitsAsync(HubName, checkpoint, ct)
				: carriesApprovals
					? client.CheckpointWorkflowWithApprovalsAsync(HubName, checkpoint, ct)
					: client.CheckpointWorkflowAsync(HubName, checkpoint, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			// A lost lease is a 409 on every route; the 404 and 501 of the other two routes mean something of their own.
			throw response.StatusCode == HttpStatusCode.Conflict ? TranslateLeaseFailure(response)
				: carriesLimits ? TranslateLimitFailure(response)
				: carriesApprovals ? TranslateApprovalFailure(response)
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
}
