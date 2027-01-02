// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Security;

/// <summary>
/// The named authorization policies this API defines — one per operation.
/// </summary>
/// <remarks>
/// <strong>Fine-grained per operation, not a coarse role model.</strong> The cost is that the policy set and the
/// route surface are kept aligned by hand, and a new endpoint that forgets its policy ships unprotected with
/// nothing to say so. <c>EndpointPolicyCoverageTests</c> closes that by enumerating the mapped endpoints and
/// asserting each carries one, so the alignment is checked rather than remembered.
/// <para>
/// Each policy requires a scope claim of the same name. Scope claim spelling is standard OIDC (<c>scope</c>, or
/// <c>scp</c> as some issuers emit it), not provider-specific — see
/// <see cref="Configuration.WorkflowApiAuthenticationOptions"/>.
/// </para>
/// </remarks>
internal static class WorkflowApiPolicies
{
	/// <summary>Reads the API's own discovery document.</summary>
	public const string DISCOVERY_READ = "workflow.discovery.read";

	/// <summary>Lists the task hubs this deployment serves.</summary>
	/// <remarks>
	/// The one policy for a route that names no task hub, so it carries no <see cref="HubRequirement"/>: that would refuse
	/// every hub-restricted caller. The handler filters the list by the caller's hub claim instead. Pinned to JWT bearer
	/// authentication only, because an API key is restricted to hubs by configuration the filter does not see.
	/// </remarks>
	public const string HUBS_LIST = "workflow.hubs.list";

	/// <summary>Lists and searches workflow instances.</summary>
	public const string WORKFLOWS_LIST = "workflow.workflows.list";

	/// <summary>Reads a single workflow instance, its executions, its history, or what it is waiting for.</summary>
	public const string WORKFLOWS_READ = "workflow.workflows.read";

	/// <summary>Creates a workflow instance.</summary>
	public const string WORKFLOWS_CREATE = "workflow.workflows.create";

	/// <summary>Terminates, suspends, resumes, rewinds, or runs again from a task a workflow instance.</summary>
	public const string WORKFLOWS_CONTROL = "workflow.workflows.control";

	/// <summary>Raises an external event against a workflow instance.</summary>
	public const string WORKFLOWS_RAISE_EVENT = "workflow.workflows.raiseEvent";

	/// <summary>Purges one workflow instance, or many by filter.</summary>
	public const string WORKFLOWS_PURGE = "workflow.workflows.purge";

	/// <summary>Reads what an execution's workflow and steps logged.</summary>
	/// <remarks>Separate from <see cref="WORKFLOWS_READ"/>, which does not include it: a log holds whatever the code wrote.</remarks>
	public const string LOGS_READ = "workflow.logs.read";

	/// <summary>Lists, searches, and reads durable entities.</summary>
	public const string ENTITIES_READ = "workflow.entities.read";

	/// <summary>Deletes entities, and runs entity storage cleanup.</summary>
	public const string ENTITIES_CLEAN = "workflow.entities.clean";

	/// <summary>Force-releases a stuck durable-entity critical-section lock.</summary>
	public const string ENTITIES_CONTROL = "workflow.entities.control";

	/// <summary>Signals a durable entity, which creates it if it does not exist.</summary>
	/// <remarks>Separate from <see cref="ENTITIES_CONTROL"/>: invoking an operation is not the same trust as breaking a lock.</remarks>
	public const string ENTITIES_SIGNAL = "workflow.entities.signal";

	/// <summary>Lists the workers serving a task hub.</summary>
	/// <remarks>A scope of its own: worker ids usually name hosts, which a reader of workflows has no need of.</remarks>
	public const string WORKERS_READ = "workflow.workers.read";

	/// <summary>Lists and reads the approvals of the caller's approval groups.</summary>
	/// <remarks>The policy opens the route; <see cref="IWorkflowApprovalAuthorizer"/> decides which approvals it shows.</remarks>
	public const string APPROVALS_READ = "workflow.approvals.read";

	/// <summary>Approves or denies an approval of one of the caller's approval groups.</summary>
	/// <remarks>
	/// A signed-in user only: pinned to JWT bearer authentication, and <see cref="ApprovalDeciderRequirement"/> refuses an
	/// application's own token.
	/// </remarks>
	public const string APPROVALS_DECIDE = "workflow.approvals.decide";

	/// <summary>Lists, reads and previews schedules.</summary>
	public const string SCHEDULES_READ = "workflow.schedules.read";

	/// <summary>Creates, changes, deletes, pauses, resumes and runs schedules.</summary>
	public const string SCHEDULES_MANAGE = "workflow.schedules.manage";

	/// <summary>Reads the limits, the fairness settings and their usage.</summary>
	/// <remarks>The data covers the whole hub and names tenants, so a caller restricted to some workflow names is refused.</remarks>
	public const string LIMITS_READ = "workflow.limits.read";

	/// <summary>Sets and deletes limits, fairness settings and fairness keys.</summary>
	/// <remarks>As <see cref="LIMITS_READ"/>, refused to a caller restricted to some workflow names.</remarks>
	public const string LIMITS_MANAGE = "workflow.limits.manage";

	/// <summary>List and view the connectors published to the hub.</summary>
	public const string CONNECTORS_READ = "workflow.connectors.read";

	/// <summary>
	/// Validate, import, publish, retire, block and test connectors. A published connector runs with the credentials of the
	/// connections that grant its steps, so this is as much trust as deploying code to a worker. A test run also needs
	/// <see cref="WORKFLOWS_CREATE"/>.
	/// </summary>
	public const string CONNECTORS_PUBLISH = "workflow.connectors.publish";

	/// <summary>
	/// Claims, leases, checkpoints, and reads state on the store plane — the complete engine-facing
	/// <c>IWorkflowStore</c> surface, a worker's credential rather than a caller's.
	/// </summary>
	/// <remarks>
	/// Deliberately one coarse policy rather than one per store operation: a worker's credential is a single
	/// trust level ("can act as this hub's store"), unlike a human or service caller's varying read/control/purge
	/// scopes above. Pinned to API-key authentication only — see <c>WorkflowApiSecurityExtensions.AddPolicies</c> —
	/// so a JWT bearer caller can never satisfy this policy regardless of the scopes its token carries. See
	/// <c>WorkflowStoreEndpoints</c>.
	/// </remarks>
	public const string STORE = "workflow.store";

	/// <summary>Creates or deletes a task hub's backing resources, and issues, revokes, and lists API keys.</summary>
	/// <remarks>
	/// A separate policy from <see cref="STORE"/>, deliberately: the store plane is a worker's ordinary runtime
	/// credential, while this one authorizes provisioning, permanent destruction of an entire hub's data via
	/// delete, and minting the very API keys the store plane trusts. Conflating the two would let every worker
	/// process double as a hub-destroying admin. Pinned to JWT bearer authentication only — see
	/// <c>WorkflowApiSecurityExtensions.AddPolicies</c> — so an API key, including one this plane just issued, can
	/// never satisfy this policy regardless of the scopes it carries; without that pin, key issuance would be a
	/// key-mints-more-keys escalation path back into itself. See <c>WorkflowAdminEndpoints</c>.
	/// </remarks>
	public const string ADMIN = "workflow.admin";

	/// <summary>Every policy this API defines, in declaration order.</summary>
	/// <remarks>
	/// Enumerated rather than reflected so the registration loop and the coverage test read the same list, and a
	/// constant added above without being registered below is a compile-time addition to both at once.
	/// </remarks>
	public static IReadOnlyList<string> All { get; } =
	[
		DISCOVERY_READ,
		HUBS_LIST,
		WORKFLOWS_LIST,
		WORKFLOWS_READ,
		WORKFLOWS_CREATE,
		WORKFLOWS_CONTROL,
		WORKFLOWS_RAISE_EVENT,
		WORKFLOWS_PURGE,
		LOGS_READ,
		ENTITIES_READ,
		ENTITIES_CLEAN,
		ENTITIES_CONTROL,
		ENTITIES_SIGNAL,
		WORKERS_READ,
		APPROVALS_READ,
		APPROVALS_DECIDE,
		SCHEDULES_READ,
		SCHEDULES_MANAGE,
		LIMITS_READ,
		LIMITS_MANAGE,
		CONNECTORS_READ,
		CONNECTORS_PUBLISH,
		STORE,
		ADMIN,
	];
}
