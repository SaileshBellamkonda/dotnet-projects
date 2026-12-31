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
/// <see cref="Store.WorkflowLogEntry"/>, <see cref="Store.WorkflowWorkerRegistration"/>, <see cref="Store.WorkflowWorkerInfo"/>,
/// <see cref="Store.WorkflowConnectorVersion"/> —
/// following the same precedent <see cref="WorkflowEndpoints"/> already set for <see cref="Store.WorkflowPurgeFilter"/>
/// and the entity-cleanup requests: this is a faithful proxy to the storage SPI, not a human-facing shape, so there
/// is nothing a hand-mirrored DTO would add. Only the loose scalar parameters a few SPI members take (an
/// instance/message id plus a lock token, a claim kind plus a timeout) get a small named request type, defined in
/// <see cref="Contracts.ClaimWorkflowRequest"/> and its siblings. A decision on an approval is the exception that has a
/// body of its own on the same wire shape, <see cref="Contracts.ResolveApprovalRequest"/>.
/// </para>
/// <para>
/// <strong>An approval's result is queued by resolving the approval, never directly.</strong>
/// <c>/store/send-messages</c>, its <c>rerun</c> and <c>limits</c> twins and <c>/store/complete-step</c> answer <c>400</c> to a message that carries one, which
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
/// <strong>Connectors are only read here.</strong> The routes under <c>/store/connectors</c> answer <c>501</c> when the hub's
/// store does not implement <see cref="Store.IWorkflowConnectorStore"/> or says it cannot serve them. No route of this plane
/// publishes a connector or changes its status, so a worker's key cannot.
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
/// <para>
/// <strong>Step limits have routes of their own</strong>, <c>/store/checkpoint/limits</c> and
/// <c>/store/send-messages/limits</c>: a server that predates them answers <c>404</c> instead of queuing a step unlimited.
/// Both answer <c>501</c> when the hub's store's <see cref="Store.IWorkflowMessageTransport.SupportsStepLimits"/> is
/// <see langword="false"/>. Nothing admits a waiting step on behalf of a remote worker, so the host does it itself, see
/// <see cref="WorkflowApiServiceCollectionExtensions.AddWorkflowApi"/>.
/// </para>
/// </remarks>
internal static partial class WorkflowStoreEndpoints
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
		group.MapLimitCommitEndpoints();
		group.MapStateEndpoints();
		group.MapLogEndpoints();
		group.MapApprovalEndpoints();
		group.MapApprovalNoticeEndpoints();
		group.MapWorkerEndpoints();
		group.MapConnectorEndpoints();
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
