// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>The feature names <see cref="EntrypointResponse.Features"/> reports.</summary>
/// <remarks>
/// Mirrors the API's own <c>WorkflowApiFeatures</c>, which is internal to the server project; see
/// <see cref="EntrypointResponse"/>'s remarks for why the client keeps its own copy rather than sharing the type.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
	Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields; only enforced by CA1707 now that the type is public to cross the library/host boundary.")]
public static class WorkflowApiFeatureNames
{
	/// <summary>Querying and reading workflow instances.</summary>
	public const string WORKFLOW_QUERY = "workflow.query";

	/// <summary>Purging workflow instances.</summary>
	public const string WORKFLOW_PURGE = "workflow.purge";

	/// <summary>Reading durable entities.</summary>
	public const string ENTITY_QUERY = "entity.query";

	/// <summary>Suspending and resuming workflow instances.</summary>
	public const string WORKFLOW_SUSPEND_RESUME = "workflow.suspendResume";

	/// <summary>Counting the workflows created and completed in each interval of a time range.</summary>
	public const string WORKFLOW_TREND = "workflow.trend";

	/// <summary>Listing the recent runs of one workflow with where their steps stand.</summary>
	public const string WORKFLOW_RUNS = "workflow.runs";

	/// <summary>Listing the child workflows of an execution.</summary>
	public const string WORKFLOW_CHILDREN = "workflow.children";

	/// <summary>Totalling the durable entities a list request matches.</summary>
	public const string ENTITY_COUNT = "entity.count";

	/// <summary>
	/// Cleaning up only the entities a request names, which it requires. A server without it ignores
	/// <see cref="EntityCleanupApplyRequest.InstanceIds"/> and deletes every entity that qualifies, so a request is sent
	/// only to a server that reports this feature.
	/// </summary>
	public const string ENTITY_CLEANUP_BY_ID = "entity.cleanupByIds";

	/// <summary>
	/// Creating hidden instances and asking reads to include them. A server without it ignores <c>includeHidden</c> and
	/// <see cref="StartWorkflowRequest.IsHidden"/>, so a client offers either only where the entrypoint reports this
	/// feature.
	/// </summary>
	public const string WORKFLOW_HIDDEN = "workflow.hidden";

	/// <summary>A caller may choose the fairness key of what it starts.</summary>
	public const string WORKFLOW_FAIRNESS_KEY = "workflow.fairnessKey";

	/// <summary>Reading history a page at a time, as a summary, and one event at a time.</summary>
	public const string WORKFLOW_HISTORY_SUMMARY = "workflow.historySummary";

	/// <summary>Reading what an instance is waiting for.</summary>
	public const string WORKFLOW_PENDING = "workflow.pending";

	/// <summary>Reading what an execution's workflow and steps logged: the hub's store keeps logs.</summary>
	public const string WORKFLOW_LOGS = "workflow.logs";

	/// <summary>Telling queued steps from running ones: the hub's store can read its step queue.</summary>
	public const string WORKFLOW_STEP_STATES = "workflow.stepStates";

	/// <summary>Listing the task hubs the deployment serves.</summary>
	public const string HUB_LIST = "hub.list";

	/// <summary>The admin plane is mapped, so hubs can be created and deleted.</summary>
	public const string ADMIN = "admin";

	/// <summary>The admin plane is mapped and a dynamic API-key store is registered, so keys can be created, listed and revoked.</summary>
	public const string ADMIN_API_KEYS = "admin.apiKeys";

	/// <summary>The admin plane is mapped and this hub's store can run maintenance.</summary>
	public const string ADMIN_MAINTENANCE = "admin.maintenance";

	/// <summary>Terminating, suspending and resuming several instances in one request.</summary>
	public const string WORKFLOW_BULK_CONTROL = "workflow.bulkControl";

	/// <summary>Running a finished instance again as a new one.</summary>
	public const string WORKFLOW_RESTART = "workflow.restart";

	/// <summary>Running a finished execution again from one of its tasks: the hub's store can revive a finished instance.</summary>
	public const string WORKFLOW_RERUN = "workflow.rerun";

	/// <summary>Signalling a durable entity.</summary>
	public const string ENTITY_SIGNAL = "entity.signal";

	/// <summary>The approval routes are mapped and this hub's store keeps approvals.</summary>
	public const string APPROVALS = "approvals";

	/// <summary>Listing the workers of the hub: the hub's store keeps a worker registry.</summary>
	public const string WORKER_LIST = "worker.list";

	/// <summary>Listing what the hub's workers can run: the hub's store keeps a worker registry.</summary>
	public const string DEFINITION_LIST = "definition.list";

	/// <summary>
	/// Calling a durable entity and reading its reply: the hub's store keeps a worker registry. A call still answers
	/// <c>501</c> when no healthy worker runs entity calls.
	/// </summary>
	public const string ENTITY_CALL = "entity.call";

	/// <summary>
	/// Following an instance as server-sent events instead of polling: the hub's store implements the change feed. Where it
	/// is missing, or false, read on a timer. A client that reads the stream through a forwarder sends
	/// <c>Accept: text/event-stream</c>, which <see cref="WorkflowApiEventExtensions"/> does.
	/// </summary>
	public const string WORKFLOW_EVENTS = "workflow.events";

	/// <summary>The schedule routes are mapped and the hub's store keeps schedules.</summary>
	public const string SCHEDULES = "workflow.schedules";

	/// <summary>The limit routes are mapped and the hub's store enforces step limits.</summary>
	public const string LIMITS = "workflow.limits";

	/// <summary>The connector routes are mapped and the hub's store keeps connectors.</summary>
	public const string CONNECTORS = "connectors";
}
