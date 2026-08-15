// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Endpoints;

/// <summary>
/// Maps the store-plane endpoints onto a task-hub-scoped route group: the complete <see cref="Store.IWorkflowStore"/>
/// surface — every <see cref="Store.IWorkflowStateStore"/> read member, every <see cref="Store.IWorkflowMessageTransport"/>
/// member, and the three atomic operations <see cref="Store.IWorkflowStore"/> itself declares — the wire protocol
/// a remote <c>IWorkflowStore</c> client (an <c>HttpWorkflowStore</c>) implements entirely against.
/// </summary>
/// <remarks>
/// <strong>A different trust boundary than <see cref="WorkflowEndpoints"/>, not a bigger control plane.</strong> The
/// control-plane routes serve a human or a service acting on a caller's behalf, with DTOs shaped for that
/// audience; these serve a worker process running the engine's own dispatch loop, with SPI-native types on the
/// wire so a remote store has no fidelity gap versus a local one — gated behind a single coarse
/// <see cref="WorkflowApiPolicies.STORE"/> policy, pinned to API-key authentication only (see
/// <c>WorkflowApiSecurityExtensions</c>), rather than the fine-grained, JWT-or-key set above. A host that only
/// wants the control plane never calls <see cref="WorkflowApiEndpointRouteBuilderExtensions.MapWorkflowStoreApi"/>.
/// <para>
/// <strong>Long-poll, not literal chunked/SSE streaming.</strong> <see cref="Store.IWorkflowMessageTransport.TryClaimWorkflowAsync"/>
/// already tolerates returning <see langword="null"/> after waiting up to <c>receiveTimeout</c> — a held-open HTTP
/// request for that same duration satisfies the SPI's own contract with no new protocol. The claim handlers below
/// are a thin passthrough: await the store, return whatever it returns.
/// </para>
/// <para>
/// SPI types travel on the wire directly wherever a route maps 1:1 onto one — <see cref="Store.WorkflowStoreCheckpoint"/>,
/// <see cref="Store.StepCompletion"/>, <see cref="Store.CreateWorkflowRequest"/>, <see cref="Store.WorkflowOutboundMessage"/>,
/// <see cref="Store.WorkflowClaim"/>, <see cref="Store.StepClaim"/>, <see cref="Store.WorkflowQuery"/>,
/// <see cref="Store.WorkflowQueryResult"/>, <see cref="Store.WorkflowCountResult"/>, <see cref="Store.WorkflowPurgeFilter"/>,
/// <see cref="Store.WorkflowPurgeResult"/>, <see cref="WorkflowSnapshot"/>, <see cref="Store.WorkflowHistoryEnvelope"/>,
/// <see cref="Store.WorkflowStepQueueEntry"/>, <see cref="Store.WorkflowLogAppendRequest"/>, <see cref="Store.WorkflowLogQuery"/>,
/// <see cref="Store.WorkflowLogEntry"/>, <see cref="Store.WorkflowWorkerRegistration"/>, <see cref="Store.WorkflowWorkerInfo"/> —
/// following the same precedent <see cref="WorkflowEndpoints"/> already set for <see cref="Store.WorkflowPurgeFilter"/>
/// and the entity-cleanup requests: this is a faithful proxy to the storage SPI, not a human-facing shape, so there
/// is nothing a hand-mirrored DTO would add. Only the loose scalar parameters a few SPI members take (an
/// instance/message id plus a lock token, a claim kind plus a timeout) get a small named request type, defined in
/// <see cref="Contracts.ClaimWorkflowRequest"/> and its siblings. A decision on an approval is the exception that has a
/// body of its own on the same wire shape, <see cref="Contracts.ResolveApprovalRequest"/>.
/// </para>
/// <para>
/// <strong>An approval's result is queued by resolving the approval, never directly.</strong>
/// <c>/store/send-messages</c>, its <c>rerun</c> twin and <c>/store/complete-step</c> answer <c>400</c> to a message that carries one, which
/// would otherwise answer the workflow without the check that the approval still accepts a decision.
/// </para>
/// <para>
/// <strong>Approvals have routes of their own, the checkpoint that carries them included.</strong>
/// <c>/store/checkpoint/approvals</c> takes the same body as <c>/store/checkpoint</c>: a server that predates approvals
/// answers it with <c>404</c> and applies nothing, where its plain checkpoint route would have applied the batch and
/// dropped the approvals, leaving the workflow waiting forever. Every approval route answers <c>501</c> when the hub's
/// store does not implement <see cref="Store.IWorkflowApprovalStore"/>.
/// </para>
/// <para>
/// <strong>What a worker registers is untrusted.</strong> The registry routes under <c>/store/workers</c> refuse a
/// registration that exceeds <see cref="Store.WorkflowWorkerRegistryLimits"/> with <c>400</c>, and answer <c>501</c> when
/// the hub's store does not implement <see cref="Store.IWorkflowWorkerRegistry"/>.
/// </para>
/// <para>
/// <strong>Changes are followed on a route of their own, <c>/store/changes</c>,</strong> a server-sent event stream of the
/// hub (<see cref="WorkflowEventStreamResult"/>) that answers <c>501</c> when the hub's store does not implement
/// <see cref="Store.IWorkflowChangeFeed"/>. It is here, and not on the control plane, so that a worker's key needs no scope
/// beyond <c>workflow.store</c> to receive change signals.
/// </para>
/// <para>
/// <strong>A request to run again has a send route of its own</strong>, <c>/store/send-messages/rerun</c>, for the same
/// reason: a server that predates it answers <c>404</c> instead of queueing a message it would never deliver. It answers
/// <c>501</c> when the hub's store's <see cref="Store.IWorkflowMessageTransport.CanReviveForRerun"/> is
/// <see langword="false"/>.
/// </para>
/// </remarks>
internal static class WorkflowStoreEndpoints
{
	/// <summary>
	/// The problem type of a query whose continuation token belongs to the other sort order, which tells that
	/// <c>400</c> from every other one the route can answer. The HTTP store provider matches the same text.
	/// </summary>
	private const string CONTINUATION_TOKEN_MISMATCH_PROBLEM_TYPE = "urn:goldbull:workflow:continuation-token-mismatch";

	/// <summary>The longest a claim request is allowed to hold the connection open for.</summary>
	/// <remarks>
	/// A caller-supplied <c>ReceiveTimeout</c> otherwise reaches <see cref="Store.IWorkflowMessageTransport"/>
	/// unbounded — including <see cref="TimeSpan.MaxValue"/>, which overflows the provider's own due-time
	/// arithmetic rather than merely waiting a long time. 60 seconds comfortably exceeds the dispatchers' own
	/// 30-second default fetch timeout, and the SPI already documents a claim as "wait up to", so returning early
	/// is always a contract-honoring answer, never a broken one.
	/// </remarks>
	private static readonly TimeSpan _maxReceiveTimeout = TimeSpan.FromSeconds(60);

	/// <summary>The longest an abandon call may hold an instance or message unclaimable for.</summary>
	/// <remarks>
	/// A caller-supplied <c>RetryDelay</c> otherwise reaches <see cref="Store.IWorkflowMessageTransport"/>
	/// unbounded — including a negative value, or one so large it effectively orphans the claim from every
	/// caller's perspective with nothing left to distinguish "backing off" from "abandoned by the whole system."
	/// 24 hours is generous headroom over any backoff schedule this engine computes on its own.
	/// </remarks>
	private static readonly TimeSpan _maxRetryDelay = TimeSpan.FromHours(24);

	/// <summary>Maps every store-plane endpoint under the task-hub group.</summary>
	/// <param name="group">The <c>{taskHub}</c>-scoped route group.</param>
	/// <returns>The group, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
	public static RouteGroupBuilder MapWorkflowStoreEndpoints(this RouteGroupBuilder group)
	{
		ArgumentNullException.ThrowIfNull(group);

		group.MapClaimEndpoints();
		group.MapLeaseEndpoints();
		group.MapCommitEndpoints();
		group.MapStateEndpoints();
		group.MapLogEndpoints();
		group.MapApprovalEndpoints();
		group.MapApprovalNoticeEndpoints();
		group.MapWorkerEndpoints();
		group.MapChangeEndpoints();

		return group;
	}

	/// <summary>Maps the change stream: what a store's <see cref="IWorkflowChangeFeed"/> signals, as server-sent events.</summary>
	/// <remarks>
	/// The hub's stream, of every instance or of the one named by the optional <c>instanceId</c>, which need not exist yet: a
	/// watch may begin before the instance does, and a worker's credential reads every instance of the hub on this plane
	/// anyway. Written by <see cref="WorkflowEventStreamResult"/>, as the control plane's stream of one instance is, with
	/// the same frames, heartbeat and first <c>resync</c>. <c>501</c> when the hub's store has no change feed.
	/// </remarks>
	private static void MapChangeEndpoints(this RouteGroupBuilder group)
		=> group.MapGet("/store/changes", static Results<WorkflowEventStreamResult, NotFound, ProblemHttpResult> (
				HttpContext context,
				string taskHub,
				string? instanceId) =>
			{
				if (context.ResolveStore(taskHub) is not { } store)
				{
					return TypedResults.NotFound();
				}

				if (store is not IWorkflowChangeFeed feed)
				{
					return WorkflowEventStreamResult.FacetUnavailable();
				}

				if (instanceId is not null && string.IsNullOrWhiteSpace(instanceId))
				{
					return TypedResults.Problem("An instance id to follow must not be empty.", statusCode: StatusCodes.Status400BadRequest);
				}

				return new WorkflowEventStreamResult(feed, new WorkflowChangeFilter { InstanceId = instanceId });
			})
			.WithName("WatchChanges")
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
			.WithSummary("Follows the changes of every workflow instance of the hub, or of the one named, as server-sent events: a resync event first, then a change event for every change.")
			.RequireAuthorization(WorkflowApiPolicies.STORE);

	private static void MapWorkerEndpoints(this RouteGroupBuilder group)
	{
		group.MapPost("/store/workers/register", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkflowWorkerRegistration registration,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowWorkerRegistry registry)
			{
				return WorkerRegistryUnavailable();
			}

			// Refused here with a reason, rather than as a store failure.
			if (WorkflowWorkerRegistryLimits.Validate(registration) is { } problem)
			{
				return TypedResults.Problem(problem, statusCode: StatusCodes.Status400BadRequest);
			}

			await registry.RegisterWorkerAsync(registration, cancellationToken).ConfigureAwait(false);
			return TypedResults.NoContent();
		})
		.WithName("RegisterWorker")
		.WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(WorkflowWorkerRegistryLimits.MAX_REQUEST_BYTES))
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Records a worker and what it can run, replacing whatever is kept under its id.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/workers/heartbeat", static async Task<Results<Ok<WorkerHeartbeatResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkerIdRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowWorkerRegistry registry)
			{
				return WorkerRegistryUnavailable();
			}

			if (!WorkflowWorkerRegistryLimits.IsValidWorkerId(request.WorkerId))
			{
				return WorkerIdRefused();
			}

			bool known = await registry.HeartbeatWorkerAsync(request.WorkerId, cancellationToken).ConfigureAwait(false);
			return TypedResults.Ok(new WorkerHeartbeatResponse { Known = known });
		})
		.WithName("HeartbeatWorker")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Records that a registered worker is still there, and says whether it is registered.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/workers/remove", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkerIdRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowWorkerRegistry registry)
			{
				return WorkerRegistryUnavailable();
			}

			if (!WorkflowWorkerRegistryLimits.IsValidWorkerId(request.WorkerId))
			{
				return WorkerIdRefused();
			}

			await registry.RemoveWorkerAsync(request.WorkerId, cancellationToken).ConfigureAwait(false);
			return TypedResults.NoContent();
		})
		.WithName("RemoveWorker")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Forgets a worker.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapGet("/store/workers", static async Task<Results<Ok<IReadOnlyList<WorkflowWorkerInfo>>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			// A store that is itself a proxy says null when the one behind it keeps no registry.
			IReadOnlyList<WorkflowWorkerInfo>? workers = store is IWorkflowWorkerRegistry registry
				? await registry.ListWorkersAsync(cancellationToken).ConfigureAwait(false)
				: null;

			return workers is null ? WorkerRegistryUnavailable() : TypedResults.Ok(workers);
		})
		.WithName("ListWorkersOnStorePlane")
		.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
		.WithSummary("Lists the workers of a task hub, the stale ones included.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);
	}

	private static void MapClaimEndpoints(this RouteGroupBuilder group)
	{
		group.MapPost("/store/claim/workflow", static async Task<Results<Ok<WorkflowClaim>, NoContent, NotFound>> (
			HttpContext context,
			string taskHub,
			ClaimWorkflowRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			WorkflowClaim? claim = await store.TryClaimWorkflowAsync(request.Kind, ClampReceiveTimeout(request.ReceiveTimeout), cancellationToken).ConfigureAwait(false);
			return claim is null ? TypedResults.NoContent() : TypedResults.Ok(claim);
		})
		.WithName("ClaimWorkflow")
		.WithSummary("Claims the next available batch of workflow or entity messages, waiting up to the given timeout.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/claim/step", static async Task<Results<Ok<StepClaim>, NoContent, NotFound>> (
			HttpContext context,
			string taskHub,
			ClaimStepRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			StepClaim? claim = await store.TryClaimStepAsync(ClampReceiveTimeout(request.ReceiveTimeout), cancellationToken).ConfigureAwait(false);
			return claim is null ? TypedResults.NoContent() : TypedResults.Ok(claim);
		})
		.WithName("ClaimStep")
		.WithSummary("Claims the next available step message, waiting up to the given timeout.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);
	}

	private static void MapLeaseEndpoints(this RouteGroupBuilder group)
	{
		group.MapPost("/store/renew/workflow", static async Task<Results<Ok<RenewLockResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkflowLockRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			try
			{
				DateTime lockedUntil = await store.RenewWorkflowLockAsync(request.InstanceId, request.LockToken, cancellationToken).ConfigureAwait(false);
				return TypedResults.Ok(new RenewLockResponse { LockedUntil = lockedUntil });
			}
			catch (LeaseLostException exception)
			{
				return LeaseLost(exception);
			}
		})
		.WithName("RenewWorkflowLock")
		.ProducesProblemCodes([StatusCodes.Status409Conflict])
		.WithSummary("Extends a claimed workflow instance's lease.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/renew/step", static async Task<Results<Ok<RenewLockResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			StepLockRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			try
			{
				DateTime lockedUntil = await store.RenewStepLockAsync(request.MessageId, request.LockToken, cancellationToken).ConfigureAwait(false);
				return TypedResults.Ok(new RenewLockResponse { LockedUntil = lockedUntil });
			}
			catch (LeaseLostException exception)
			{
				return LeaseLost(exception);
			}
		})
		.WithName("RenewStepLock")
		.ProducesProblemCodes([StatusCodes.Status409Conflict])
		.WithSummary("Extends a claimed step message's lease.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/abandon/workflow", static async Task<Results<NoContent, NotFound>> (
			HttpContext context,
			string taskHub,
			WorkflowLockRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (request.RetryDelay is { } retryDelay)
			{
				await store.AbandonWorkflowAsync(request.InstanceId, request.LockToken, ClampRetryDelay(retryDelay), cancellationToken).ConfigureAwait(false);
			}
			else
			{
				await store.AbandonWorkflowAsync(request.InstanceId, request.LockToken, cancellationToken).ConfigureAwait(false);
			}

			return TypedResults.NoContent();
		})
		.WithName("AbandonWorkflow")
		.WithSummary("Gives up a claimed workflow instance, immediately claimable again unless RetryDelay holds it back.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/abandon/step", static async Task<Results<NoContent, NotFound>> (
			HttpContext context,
			string taskHub,
			StepLockRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (request.RetryDelay is { } retryDelay)
			{
				await store.AbandonStepAsync(request.MessageId, request.LockToken, ClampRetryDelay(retryDelay), cancellationToken).ConfigureAwait(false);
			}
			else
			{
				await store.AbandonStepAsync(request.MessageId, request.LockToken, cancellationToken).ConfigureAwait(false);
			}

			return TypedResults.NoContent();
		})
		.WithName("AbandonStep")
		.WithSummary("Gives up a claimed step message, immediately claimable again unless RetryDelay holds it back.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/release/workflow", static async Task<Results<NoContent, NotFound>> (
			HttpContext context,
			string taskHub,
			WorkflowLockRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			await store.ReleaseWorkflowAsync(request.InstanceId, request.LockToken, cancellationToken).ConfigureAwait(false);
			return TypedResults.NoContent();
		})
		.WithName("ReleaseWorkflow")
		.WithSummary("Gives up a claimed workflow instance because the caller intentionally stopped processing it.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);
	}

	private static void MapCommitEndpoints(this RouteGroupBuilder group)
	{
		group.MapPost("/store/checkpoint", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkflowStoreCheckpoint checkpoint,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			return await ApplyCheckpointAsync(store, checkpoint, cancellationToken).ConfigureAwait(false);
		})
		.WithName("CheckpointWorkflow")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status503ServiceUnavailable])
		.WithSummary("Atomically applies everything one dispatched batch changed.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/complete-step", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			StepCompletion completion,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			// Before the store sees it: a refused completion keeps its claim and queues nothing.
			if (IsApprovalResult(completion.Response))
			{
				return ApprovalResultRefused();
			}

			try
			{
				await store.CompleteStepAsync(completion, cancellationToken).ConfigureAwait(false);
				return TypedResults.NoContent();
			}
			catch (LeaseLostException exception)
			{
				return LeaseLost(exception);
			}
		})
		.WithName("CompleteStep")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict])
		.WithSummary("Atomically records a step's response and consumes the claim that produced it.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/create-workflow", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			CreateWorkflowRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (WorkflowEndpoints.RefuseInstanceId(nameof(request.InstanceId), request.InstanceId) is { } refusal)
			{
				return refusal;
			}

			try
			{
				await store.CreateWorkflowAsync(request, cancellationToken).ConfigureAwait(false);
				return TypedResults.NoContent();
			}
			catch (WorkflowInstanceAlreadyExistsException exception)
			{
				return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status409Conflict);
			}
			catch (InvalidDedupeStatusException exception)
			{
				return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
			}
		})
		.WithName("CreateWorkflow")
		.ProducesProblemCodes([StatusCodes.Status409Conflict, StatusCodes.Status400BadRequest])
		.WithSummary("Atomically creates a workflow instance and enqueues the message that starts it.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/send-messages", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			IReadOnlyList<WorkflowOutboundMessage> messages,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			// The whole batch, so a refused request enqueues nothing rather than everything but the decision.
			if (messages.Any(IsApprovalResult))
			{
				return ApprovalResultRefused();
			}

			if (RefuseTargetInstanceIds(messages) is { } refusal)
			{
				return refusal;
			}

			await store.SendMessagesAsync(messages, cancellationToken).ConfigureAwait(false);
			return TypedResults.NoContent();
		})
		.WithName("SendMessages")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest])
		.WithSummary("Enqueues messages that are not tied to a claim.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/send-messages/rerun", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			IReadOnlyList<WorkflowOutboundMessage> messages,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			// Refused before anything is queued: such a store would keep the message and never deliver it.
			if (!store.CanReviveForRerun)
			{
				return TypedResults.Problem(
					"The configured store for this task hub cannot deliver a request to run a finished instance again.",
					statusCode: StatusCodes.Status501NotImplemented);
			}

			// As on the plain send route: this one queues the same batch, so it must not be a way around that refusal.
			if (messages.Any(IsApprovalResult))
			{
				return ApprovalResultRefused();
			}

			if (RefuseTargetInstanceIds(messages) is { } refusal)
			{
				return refusal;
			}

			await store.SendMessagesAsync(messages, cancellationToken).ConfigureAwait(false);
			return TypedResults.NoContent();
		})
		.WithName("SendRerunMessages")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Enqueues messages of which at least one asks a finished instance to run again.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);
	}

	/// <summary>Maps the <see cref="Store.IWorkflowStateStore"/> read members, newly exposed on this plane with SPI-native fidelity.</summary>
	/// <remarks>
	/// The control plane's read routes (<see cref="WorkflowEndpoints"/>) exist for a human/dashboard caller and
	/// deliberately narrow what they return; these exist so a remote <c>IWorkflowStore</c> has no fidelity gap
	/// versus a local one, and therefore return the SPI's own model types unabridged.
	/// </remarks>
	private static void MapStateEndpoints(this RouteGroupBuilder group)
	{
		group.MapGet("/store/state/{instanceId}", static async Task<Results<Ok<WorkflowSnapshot>, NotFound>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			string? executionId,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			WorkflowSnapshot? snapshot = await store.GetWorkflowStateAsync(instanceId, executionId, cancellationToken).ConfigureAwait(false);
			return snapshot is null ? TypedResults.NotFound() : TypedResults.Ok(snapshot);
		})
		.WithName("GetWorkflowState")
		.WithSummary("Reads one execution's current state.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapGet("/store/state/{instanceId}/executions", static async Task<Results<Ok<IReadOnlyList<WorkflowSnapshot>>, NotFound>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			IReadOnlyList<WorkflowSnapshot> executions = await store.GetAllExecutionStatesAsync(instanceId, cancellationToken).ConfigureAwait(false);
			return TypedResults.Ok(executions);
		})
		.WithName("GetAllExecutionStates")
		.WithSummary("Reads the state of every execution an instance has had.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapGet("/store/state/{instanceId}/executions/{executionId}/history", static async Task<Results<Ok<IReadOnlyList<WorkflowHistoryEnvelope>>, NotFound>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			string executionId,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			IReadOnlyList<WorkflowHistoryEnvelope> events = await store.GetHistoryEventsAsync(instanceId, executionId, cancellationToken).ConfigureAwait(false);
			return TypedResults.Ok(events);
		})
		.WithName("GetHistoryEvents")
		.WithSummary("Reads one execution's history, in order.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapGet("/store/state/{instanceId}/steps", static async Task<Results<Ok<IReadOnlyList<WorkflowStepQueueEntry>>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			// A store that is itself a proxy says null when the one behind it cannot read its queue.
			IReadOnlyList<WorkflowStepQueueEntry>? entries = store is IWorkflowStepQueueStore stepQueue
				? await stepQueue.GetStepQueueAsync(instanceId, cancellationToken).ConfigureAwait(false)
				: null;

			return entries is null ? StepQueueFacetUnavailable() : TypedResults.Ok(entries);
		})
		.WithName("GetStepQueue")
		.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
		.WithSummary("Reads the step messages queued for an instance, and which a worker is running.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/query", static async Task<Results<Ok<WorkflowQueryResult>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkflowQuery query,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			try
			{
				WorkflowQueryResult result = await store
					.QueryAsync(query with { PageSize = WorkflowEndpoints.ClampPageSize(query.PageSize) }, cancellationToken)
					.ConfigureAwait(false);
				return TypedResults.Ok(result);
			}
			catch (ContinuationTokenMismatchException exception)
			{
				return TypedResults.Problem(
					exception.Message,
					statusCode: StatusCodes.Status400BadRequest,
					type: CONTINUATION_TOKEN_MISMATCH_PROBLEM_TYPE);
			}
		})
		.WithName("QueryWorkflows")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest])
		.WithSummary("Queries instances with full predicate fidelity.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/query/counts", static async Task<Results<Ok<WorkflowCountResult>, NotFound>> (
			HttpContext context,
			string taskHub,
			WorkflowQuery query,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			WorkflowCountResult result = await store.CountAsync(query, cancellationToken).ConfigureAwait(false);
			return TypedResults.Ok(result);
		})
		.WithName("CountWorkflowsOnStorePlane")
		.WithSummary("Counts the workflows matching a filter, grouped by run status, with full predicate fidelity.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/purge", static async Task<Results<Ok<WorkflowPurgeResult>, NotFound>> (
			HttpContext context,
			string taskHub,
			WorkflowPurgeFilter filter,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			WorkflowPurgeResult result = await store
				.PurgeInstancesAsync(
					filter with { Limit = Math.Clamp(filter.Limit ?? WorkflowEndpoints.MAX_PAGE_SIZE, 0, WorkflowEndpoints.MAX_PAGE_SIZE) },
					cancellationToken)
				.ConfigureAwait(false);
			return TypedResults.Ok(result);
		})
		.WithName("PurgeWorkflowsOnStorePlane")
		.WithSummary("Permanently deletes the instances a filter selects, with full predicate fidelity.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);
	}

	private static void MapLogEndpoints(this RouteGroupBuilder group)
	{
		group.MapPost("/store/logs", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkflowLogAppendRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowLogStore logs)
			{
				return LogFacetUnavailable();
			}

			if (string.IsNullOrWhiteSpace(request.InstanceId)
				|| string.IsNullOrWhiteSpace(request.ExecutionId)
				|| request.Entries is null
				|| request.Entries.Any(static entry => entry is null)
				|| request.MaxEntryBytes <= 0
				|| request.MaxEntriesPerExecution <= 0)
			{
				return TypedResults.Problem(
					"An append needs an instance id, an execution id, entries, and limits greater than zero.",
					statusCode: StatusCodes.Status400BadRequest);
			}

			// The server's caps, not the caller's: asking for less is honored, asking for more is cut to them.
			WorkflowLogAppendRequest capped = request with
			{
				MaxEntryBytes = Math.Min(request.MaxEntryBytes, WorkflowLogLimits.DEFAULT_MAX_ENTRY_BYTES),
				MaxEntriesPerExecution = Math.Min(request.MaxEntriesPerExecution, WorkflowLogLimits.DEFAULT_MAX_ENTRIES_PER_EXECUTION),
			};

			await logs.AppendLogsAsync(capped, cancellationToken).ConfigureAwait(false);
			return TypedResults.NoContent();
		})
		.WithName("AppendLogs")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Appends entries to one execution's log, up to the execution's entry limit.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/logs/query", static async Task<Results<Ok<IReadOnlyList<WorkflowLogEntry>>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkflowLogQuery query,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (string.IsNullOrWhiteSpace(query.InstanceId) || string.IsNullOrWhiteSpace(query.ExecutionId))
			{
				return TypedResults.Problem("A log read needs an instance id and an execution id.", statusCode: StatusCodes.Status400BadRequest);
			}

			// A store that is itself a proxy says null when the one behind it keeps no logs.
			IReadOnlyList<WorkflowLogEntry>? entries = store is IWorkflowLogStore logs
				? await logs.GetLogsAsync(query with { PageSize = WorkflowEndpoints.ClampPageSize(query.PageSize) }, cancellationToken).ConfigureAwait(false)
				: null;

			return entries is null ? LogFacetUnavailable() : TypedResults.Ok(entries);
		})
		.WithName("GetLogsOnStorePlane")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Reads part of one execution's log, oldest first.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);
	}

	private static void MapApprovalEndpoints(this RouteGroupBuilder group)
	{
		group.MapPost("/store/checkpoint/approvals", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkflowStoreCheckpoint checkpoint,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			// Refused before anything is applied: a store without the facet would apply the rest and drop the approvals.
			if (store is not IWorkflowApprovalStore)
			{
				return ApprovalFacetUnavailable();
			}

			return await ApplyCheckpointAsync(store, checkpoint, cancellationToken).ConfigureAwait(false);
		})
		.WithName("CheckpointWorkflowWithApprovals")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status501NotImplemented, StatusCodes.Status503ServiceUnavailable])
		.WithSummary("Atomically applies everything one dispatched batch changed, the approvals it opens and closes included.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		// 204 rather than 404 for an unknown id, so a client can tell it from a hub or a route that is not there.
		group.MapGet("/store/approvals/{approvalId}", static async Task<Results<Ok<WorkflowApproval>, NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string approvalId,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowApprovalStore approvals)
			{
				return ApprovalFacetUnavailable();
			}

			WorkflowApproval? approval = await approvals.GetApprovalAsync(approvalId, cancellationToken).ConfigureAwait(false);
			return approval is null ? TypedResults.NoContent() : TypedResults.Ok(approval);
		})
		.WithName("GetApprovalOnStorePlane")
		.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
		.WithSummary("Reads one approval.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/approvals/query", static async Task<Results<Ok<WorkflowApprovalQueryResult>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkflowApprovalQuery query,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowApprovalStore approvals)
			{
				return ApprovalFacetUnavailable();
			}

			try
			{
				WorkflowApprovalQueryResult result = await approvals
					.QueryApprovalsAsync(query with { PageSize = WorkflowEndpoints.ClampPageSize(query.PageSize) }, cancellationToken)
					.ConfigureAwait(false);
				return TypedResults.Ok(result);
			}
			catch (WorkflowStoreException exception) when (exception is not TransientWorkflowStoreException)
			{
				// Such as a continuation token the store did not issue: the request's fault, not the server's.
				return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
			}
		})
		.WithName("QueryApprovalsOnStorePlane")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Queries approvals, oldest request first.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/approvals/resolve", static async Task<Results<Ok<ResolveApprovalResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			ResolveApprovalRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowApprovalStore approvals)
			{
				return ApprovalFacetUnavailable();
			}

			// A null that "required" lets through, or a number that names no decision, is the caller's mistake too.
			if (string.IsNullOrWhiteSpace(request.ApprovalId) || request.Message is null
				|| request.Result is null || !Enum.IsDefined(request.Result.Decision))
			{
				return TypedResults.Problem("An approval id, a decision and the message that carries it are required.", statusCode: StatusCodes.Status400BadRequest);
			}

			if (request.Result.Decision == ApprovalDecision.Deny && string.IsNullOrWhiteSpace(request.Result.Reason))
			{
				return TypedResults.Problem("A Deny decision requires a reason.", statusCode: StatusCodes.Status400BadRequest);
			}

			WorkflowStoreApprovalResolution resolution = new()
			{
				ApprovalId = request.ApprovalId,
				Result = new ApprovalResult(request.Result.Decision, request.Result.Reason),
				DecidedBy = request.DecidedBy,
				Message = request.Message,
			};

			// Every outcome is a 200: a 404 here would be read as a hub or a route that is not there.
			WorkflowApprovalResolveResult result = await approvals.ResolveApprovalAsync(resolution, cancellationToken).ConfigureAwait(false);
			return TypedResults.Ok(new ResolveApprovalResponse { Result = result });
		})
		.WithName("ResolveApprovalOnStorePlane")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Records a decision and queues it to the workflow, if the approval still accepts one.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);
	}

	private static void MapApprovalNoticeEndpoints(this RouteGroupBuilder group)
	{
		group.MapPost("/store/approvals/notices/claim", static async Task<Results<Ok<WorkflowApprovalNoticeClaim>, NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			ClaimApprovalNoticeRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowApprovalStore approvals)
			{
				return ApprovalFacetUnavailable();
			}

			WorkflowApprovalNoticeClaim? claim = await approvals.TryClaimApprovalNoticeAsync(ClampReceiveTimeout(request.ReceiveTimeout), cancellationToken).ConfigureAwait(false);
			return claim is null ? TypedResults.NoContent() : TypedResults.Ok(claim);
		})
		.WithName("ClaimApprovalNotice")
		.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
		.WithSummary("Leases the next waiting approval notice, waiting up to the given timeout.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/approvals/notices/acknowledge", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			ApprovalNoticeLockRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowApprovalStore approvals)
			{
				return ApprovalFacetUnavailable();
			}

			try
			{
				await approvals.AcknowledgeApprovalNoticeAsync(request.NoticeId, request.LockToken, cancellationToken).ConfigureAwait(false);
				return TypedResults.NoContent();
			}
			catch (LeaseLostException exception)
			{
				return LeaseLost(exception);
			}
		})
		.WithName("AcknowledgeApprovalNotice")
		.ProducesProblemCodes([StatusCodes.Status409Conflict, StatusCodes.Status501NotImplemented])
		.WithSummary("Removes a delivered approval notice.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/approvals/notices/abandon", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			ApprovalNoticeLockRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowApprovalStore approvals)
			{
				return ApprovalFacetUnavailable();
			}

			await approvals.AbandonApprovalNoticeAsync(request.NoticeId, request.LockToken, ClampRetryDelay(request.RetryDelay ?? TimeSpan.Zero), cancellationToken).ConfigureAwait(false);
			return TypedResults.NoContent();
		})
		.WithName("AbandonApprovalNotice")
		.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
		.WithSummary("Gives up an approval notice that was not delivered, claimable again after RetryDelay.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);
	}

	/// <summary>Applies a checkpoint and translates what the store's contract can throw, for both checkpoint routes.</summary>
	/// <param name="store">The hub's store.</param>
	/// <param name="checkpoint">The checkpoint to apply.</param>
	/// <param name="cancellationToken">A token to observe while applying it.</param>
	/// <returns>A task completing with <c>204</c>, <c>409</c> for a lost lease, <c>503</c> for a store that is unavailable or misconfigured, or <c>400</c> for any other store failure.</returns>
	/// <remarks>
	/// The status carries the kind of failure back to <c>HttpWorkflowStore</c>, which reads a <c>5xx</c> as a transient
	/// failure and a <c>400</c> as a permanent one. The engine does not count a transient failure toward poisoning a
	/// workflow and counts a permanent one. It does not count a store that is unavailable (a database outage) or
	/// misconfigured (a missing permission or table) when it meets one in process, so neither must be answered with a
	/// <c>4xx</c>: the workflow has done nothing wrong, and failing it would not fix the store.
	/// </remarks>
	private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> ApplyCheckpointAsync(IWorkflowStore store, WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken)
	{
		try
		{
			await store.CheckpointWorkflowAsync(checkpoint, cancellationToken).ConfigureAwait(false);
			return TypedResults.NoContent();
		}
		catch (LeaseLostException exception)
		{
			return LeaseLost(exception);
		}
		catch (WorkflowStoreException exception) when (exception is TransientWorkflowStoreException or WorkflowStoreConfigurationException)
		{
			// A store that is unavailable for now (a deadlock, a lost connection, an aborted attempt) or misconfigured (a
			// missing permission or table) is not the workflow's fault, and the engine does not poison a workflow for
			// either when it meets them in process. A 5xx, which HttpWorkflowStore translates to a
			// TransientWorkflowStoreException: the same effect for the engine over HTTP.
			return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
		}
		catch (WorkflowStoreException exception)
		{
			// What is left of IWorkflowStore's contract here beyond a lease conflict and a store that is unavailable or
			// misconfigured: a failure that repeating the call does not change - e.g. a ContinueAsNew checkpoint naming a
			// previous execution that does not exist. A 4xx, not the 5xx an unhandled exception would surface as: the
			// request is what the store refuses, and HttpWorkflowStore translates any 5xx to a transient failure, which
			// the engine does not count toward poisoning the workflow. It translates this status to the base exception
			// type - see its TranslateFailure remarks.
			return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
		}
	}

	private static ProblemHttpResult ApprovalFacetUnavailable()
		=> TypedResults.Problem(
			"The configured store for this task hub does not implement the approval facet.",
			statusCode: StatusCodes.Status501NotImplemented);

	private static ProblemHttpResult LogFacetUnavailable()
		=> TypedResults.Problem(
			"The configured store for this task hub does not implement the log facet.",
			statusCode: StatusCodes.Status501NotImplemented);

	private static ProblemHttpResult StepQueueFacetUnavailable()
		=> TypedResults.Problem(
			"The configured store for this task hub does not implement the step queue facet.",
			statusCode: StatusCodes.Status501NotImplemented);

	private static ProblemHttpResult WorkerRegistryUnavailable()
		=> TypedResults.Problem(
			"The configured store for this task hub does not implement the worker registry facet.",
			statusCode: StatusCodes.Status501NotImplemented);

	private static ProblemHttpResult WorkerIdRefused()
		=> TypedResults.Problem(
			$"A worker id needs from 1 to {WorkflowWorkerRegistryLimits.MAX_WORKER_ID_LENGTH} characters, none of them a control character.",
			statusCode: StatusCodes.Status400BadRequest);

	/// <summary>Reports whether a queued message would answer an approval.</summary>
	/// <param name="message">The message a caller asks to have queued.</param>
	/// <returns><see langword="true"/> if the engine would read it as an approval's result.</returns>
	/// <remarks>
	/// Read with the serializer the engine reads it with, so that no spelling the engine would accept slips past. A
	/// payload that cannot be read is let through: it is opaque to this plane, and the engine can take no decision from
	/// it either.
	/// </remarks>
	private static bool IsApprovalResult(WorkflowOutboundMessage? message)
	{
		try
		{
			return JsonPayloadSerializer.Default.Deserialize(message?.Payload, typeof(WorkflowMessage)) is WorkflowMessage { Event: ApprovalResolvedRecord };
		}
		catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidOperationException or ArgumentException or FormatException)
		{
			return false;
		}
	}

	/// <summary>Checks the target of every message of a batch against <see cref="InstanceIdRule"/>.</summary>
	/// <param name="messages">The batch a caller asks to have queued.</param>
	/// <returns>The <c>400</c> problem naming <c>TargetInstanceId</c> for the first target outside the rule, or <see langword="null"/> when every target follows it.</returns>
	/// <remarks>
	/// The whole batch is checked before anything is queued, so a refused request enqueues nothing. A message to an id
	/// the database would refuse is not stored and could never be delivered, so the plane answers for it as the database would.
	/// </remarks>
	private static ProblemHttpResult? RefuseTargetInstanceIds(IReadOnlyList<WorkflowOutboundMessage> messages)
	{
		foreach (WorkflowOutboundMessage? message in messages)
		{
			if (WorkflowEndpoints.RefuseInstanceId(nameof(WorkflowOutboundMessage.TargetInstanceId), message?.TargetInstanceId) is { } refusal)
			{
				return refusal;
			}
		}

		return null;
	}

	private static ProblemHttpResult ApprovalResultRefused()
		=> TypedResults.Problem(
			"An approval's result cannot be queued directly; decide the approval, which checks that it still accepts one.",
			statusCode: StatusCodes.Status400BadRequest);

	private static ProblemHttpResult LeaseLost(LeaseLostException exception)
		=> TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status409Conflict);

	/// <summary>Bounds a caller-supplied claim wait so it can never hold the connection open indefinitely or overflow provider arithmetic.</summary>
	/// <param name="receiveTimeout">The requested wait.</param>
	/// <returns><paramref name="receiveTimeout"/>, floored at <see cref="TimeSpan.Zero"/> and capped at <see cref="_maxReceiveTimeout"/>.</returns>
	private static TimeSpan ClampReceiveTimeout(TimeSpan receiveTimeout)
		=> receiveTimeout < TimeSpan.Zero ? TimeSpan.Zero : receiveTimeout > _maxReceiveTimeout ? _maxReceiveTimeout : receiveTimeout;

	private static TimeSpan ClampRetryDelay(TimeSpan retryDelay)
		=> retryDelay < TimeSpan.Zero ? TimeSpan.Zero : retryDelay > _maxRetryDelay ? _maxRetryDelay : retryDelay;

	private static IWorkflowStore? ResolveStore(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub);
}
