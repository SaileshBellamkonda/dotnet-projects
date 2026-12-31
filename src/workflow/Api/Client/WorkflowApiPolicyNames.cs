// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>The policy names <see cref="EntrypointResponse.Authorized"/> reports.</summary>
/// <remarks>
/// Mirrors the API's own <c>WorkflowApiPolicies</c>, which is internal to the server project: one named policy
/// per operation, fine-grained rather than a coarse role model.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
	Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields; only enforced by CA1707 now that the type is public to cross the library/host boundary.")]
public static class WorkflowApiPolicyNames
{
	/// <summary>Reads the API's own discovery document.</summary>
	public const string DISCOVERY_READ = "workflow.discovery.read";

	/// <summary>Lists the task hubs the deployment serves. A bearer token only, never an API key.</summary>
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

	/// <summary>Reads what an execution's workflow and steps logged. <see cref="WORKFLOWS_READ"/> does not include it.</summary>
	public const string LOGS_READ = "workflow.logs.read";

	/// <summary>Lists, searches, and reads durable entities.</summary>
	public const string ENTITIES_READ = "workflow.entities.read";

	/// <summary>Deletes entities, and runs entity storage cleanup.</summary>
	public const string ENTITIES_CLEAN = "workflow.entities.clean";

	/// <summary>Force-releases a stuck durable-entity critical-section lock.</summary>
	public const string ENTITIES_CONTROL = "workflow.entities.control";

	/// <summary>Signals a durable entity, which creates it if it does not exist.</summary>
	public const string ENTITIES_SIGNAL = "workflow.entities.signal";

	/// <summary>Lists the workers serving a task hub.</summary>
	public const string WORKERS_READ = "workflow.workers.read";

	/// <summary>Lists and reads the approvals of the caller's approval groups.</summary>
	public const string APPROVALS_READ = "workflow.approvals.read";

	/// <summary>Approves or denies an approval of one of the caller's approval groups. A signed-in user only.</summary>
	public const string APPROVALS_DECIDE = "workflow.approvals.decide";

	/// <summary>Lists, reads and previews schedules.</summary>
	public const string SCHEDULES_READ = "workflow.schedules.read";

	/// <summary>Creates, changes, deletes, pauses, resumes and runs schedules.</summary>
	public const string SCHEDULES_MANAGE = "workflow.schedules.manage";

	/// <summary>Reads the limits, the fairness settings and their usage.</summary>
	public const string LIMITS_READ = "workflow.limits.read";

	/// <summary>Sets and deletes limits, fairness settings and fairness keys.</summary>
	public const string LIMITS_MANAGE = "workflow.limits.manage";

	/// <summary>List and view the connectors published to the hub.</summary>
	public const string CONNECTORS_READ = "workflow.connectors.read";

	/// <summary>
	/// Validate, import, publish, retire, block and test connectors. A published connector runs with the credentials of the
	/// connections that grant its steps, so this is as much trust as deploying code to a worker. A test run also needs
	/// <see cref="WORKFLOWS_CREATE"/>.
	/// </summary>
	public const string CONNECTORS_PUBLISH = "workflow.connectors.publish";

	/// <summary>Claims, leases, checkpoints, and reads state on the store plane, a worker's credential, not a caller's.</summary>
	public const string STORE = "workflow.store";

	/// <summary>Creates or deletes a task hub's backing resources.</summary>
	public const string ADMIN = "workflow.admin";

	/// <summary>Gets every policy name this API defines, in declaration order.</summary>
	/// <remarks>Mirrors the API's own <c>WorkflowApiPolicies.All</c>; kept in sync by <c>PolicyNames_MatchThePublishedPolicySet</c>.</remarks>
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
