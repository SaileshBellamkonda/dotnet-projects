// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui;

/// <summary>
/// The permissions of the workflow module, answered for the selected task hub from the API's discovery document.
/// </summary>
/// <remarks>
/// <para>
/// Every policy name of <see cref="WorkflowApiPolicyNames"/> is a permission the user holds when the API says the user
/// satisfies it, and every feature name of <see cref="WorkflowApiFeatureNames"/> one that holds when the deployment
/// offers the feature. The names below combine both: a screen is shown only to a user who may use it, on a deployment
/// that serves it.
/// </para>
/// <para>
/// Ask through the <see cref="IUiPermissionProvider"/> whose <see cref="IUiPermissionProvider.ModuleId"/> is
/// <see cref="WorkflowUiModule.ID"/>. Nothing here protects data: the API checks every call itself.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class WorkflowUiPermissions
{
	/// <summary>Listing instances, and the dashboard that counts them: the list policy, on a deployment whose store can query them.</summary>
	public const string INSTANCES = "ui.instances";

	/// <summary>Listing entities: the entity read policy, on a deployment whose store can query them.</summary>
	public const string ENTITIES = "ui.entities";

	/// <summary>The grid of recent runs: the list and read policies, on a deployment whose store can list runs.</summary>
	public const string RUNS = "ui.runs";

	/// <summary>The schedule screens and listing schedules: the schedule read policy, on a hub whose store keeps schedules.</summary>
	public const string SCHEDULES = "ui.schedules";

	/// <summary>The limit screens: the limit read policy, on a hub that serves the limit routes and whose store enforces limits.</summary>
	public const string LIMITS = "ui.limits";

	/// <summary>The connector screens: the connector read policy, on a hub that serves the connector routes and keeps connectors.</summary>
	public const string CONNECTORS = "ui.connectors";

	/// <summary>Listing workers: the worker read policy, on a deployment whose store keeps a worker registry.</summary>
	public const string WORKERS = "ui.workers";

	/// <summary>Initializing and deleting task hubs: the admin policy, on a deployment that maps its admin routes.</summary>
	public const string ADMIN_HUBS = "ui.admin.hubs";

	/// <summary>Administering API keys: <see cref="ADMIN_HUBS"/>, on a deployment with a dynamic API-key store.</summary>
	public const string ADMIN_KEYS = "ui.admin.keys";

	/// <summary>Running store maintenance: <see cref="ADMIN_HUBS"/>, on a hub whose store has maintenance.</summary>
	public const string ADMIN_MAINTENANCE = "ui.admin.maintenance";

	/// <summary>The selected task hub answered its discovery document: the hub is there for the user. Held for every hub that answers, for the navigation to ask about; not a policy.</summary>
	internal const string HUB = "ui.hub";

	/// <summary>The selected task hub refused the user or does not exist: the one name such a hub holds, instead of an error.</summary>
	internal const string HUB_REFUSED = "ui.hub.refused";

	/// <summary>Reads every permission that a discovery document grants.</summary>
	/// <param name="entrypoint">The discovery document.</param>
	/// <returns>The names of the permissions.</returns>
	internal static HashSet<string> From(EntrypointResponse entrypoint)
	{
		HashSet<string> granted = new(StringComparer.Ordinal);
		granted.UnionWith(entrypoint.Authorized.Where(static entry => entry.Value).Select(static entry => entry.Key));
		granted.UnionWith(entrypoint.Features.Where(static entry => entry.Value).Select(static entry => entry.Key));
		granted.Add(HUB);

		if (granted.Contains(WorkflowApiPolicyNames.WORKFLOWS_LIST) && granted.Contains(WorkflowApiFeatureNames.WORKFLOW_QUERY))
		{
			granted.Add(INSTANCES);
		}

		if (granted.Contains(WorkflowApiPolicyNames.WORKFLOWS_LIST)
			&& granted.Contains(WorkflowApiPolicyNames.WORKFLOWS_READ)
			&& granted.Contains(WorkflowApiFeatureNames.WORKFLOW_RUNS))
		{
			granted.Add(RUNS);
		}

		if (granted.Contains(WorkflowApiPolicyNames.ENTITIES_READ) && granted.Contains(WorkflowApiFeatureNames.ENTITY_QUERY))
		{
			granted.Add(ENTITIES);
		}

		if (granted.Contains(WorkflowApiPolicyNames.SCHEDULES_READ) && granted.Contains(WorkflowApiFeatureNames.SCHEDULES))
		{
			granted.Add(SCHEDULES);
		}

		if (granted.Contains(WorkflowApiPolicyNames.LIMITS_READ) && granted.Contains(WorkflowApiFeatureNames.LIMITS))
		{
			granted.Add(LIMITS);
		}

		if (granted.Contains(WorkflowApiPolicyNames.CONNECTORS_READ) && granted.Contains(WorkflowApiFeatureNames.CONNECTORS))
		{
			granted.Add(CONNECTORS);
		}

		if (granted.Contains(WorkflowApiPolicyNames.WORKERS_READ) && granted.Contains(WorkflowApiFeatureNames.WORKER_LIST))
		{
			granted.Add(WORKERS);
		}

		if (granted.Contains(WorkflowApiPolicyNames.ADMIN) && granted.Contains(WorkflowApiFeatureNames.ADMIN))
		{
			granted.Add(ADMIN_HUBS);

			if (granted.Contains(WorkflowApiFeatureNames.ADMIN_API_KEYS))
			{
				granted.Add(ADMIN_KEYS);
			}

			if (granted.Contains(WorkflowApiFeatureNames.ADMIN_MAINTENANCE))
			{
				granted.Add(ADMIN_MAINTENANCE);
			}
		}

		return granted;
	}
}
