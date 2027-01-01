// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Pages;

namespace GoldBull.Workflow.Ui.Services;

/// <summary>Lists the routes of the workflow pages for a base path.</summary>
/// <remarks>
/// <para>
/// The pages carry no <c>@page</c> directive: <see cref="UiRouteAssemblies"/> builds the routable classes from this list
/// when the module is registered, so the addresses follow <see cref="WorkflowUiUrls.BasePath"/>.
/// </para>
/// </remarks>
internal static class WorkflowPageRoutes
{
	/// <summary>Gets the pages and the templates each answers below a base path.</summary>
	/// <param name="basePath">The path the screens are mounted at; slashes around it are ignored, and an empty value is the application base.</param>
	/// <returns>One entry per page, with templates that start with <c>/</c>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="basePath"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<UiPageRoute> For(string basePath)
	{
		ArgumentNullException.ThrowIfNull(basePath);

		string root = basePath.Trim('/');

		List<UiPageRoute> routes = [];

		// The entry: the base and the list of hubs lead to one hub. At the application base `/` belongs to the shell, so only
		// the list of hubs is the entry there.
		routes.Add(new UiPageRoute(typeof(WorkflowEntryPage), root.Length == 0 ? ["/hubs"] : [$"/{root}", $"/{root}/hubs"]));
		Add<WorkflowDashboardPage>(root, "hubs/{Hub}");
		Add<WorkflowListPage>(root, "hubs/{Hub}/instances");
		Add<WorkflowDetailPage>(root, "hubs/{Hub}/instances/{*InstanceId}");
		Add<StartWorkflowPage>(root, "hubs/{Hub}/start");
		Add<RunsGridPage>(root, "hubs/{Hub}/runs");
		Add<EntityListPage>(root, "hubs/{Hub}/entities");
		Add<EntityCleanupPage>(root, "hubs/{Hub}/entities/cleanup");
		Add<EntityDetailPage>(root, "hubs/{Hub}/entities/{EntityName}/{*EntityKey}");
		Add<ScheduleListPage>(root, "hubs/{Hub}/schedules");
		Add<ScheduleDetailPage>(root, "hubs/{Hub}/schedules/{*ScheduleId}");
		Add<ConnectorListPage>(root, "hubs/{Hub}/connectors");
		Add<ConnectorPublishPage>(root, "hubs/{Hub}/connectors/publish");
		Add<ConnectorImportPage>(root, "hubs/{Hub}/connectors/import");
		Add<ConnectorVersionPage>(root, "hubs/{Hub}/connectors/{Name}/versions/{Version:int}");
		Add<WorkerListPage>(root, "hubs/{Hub}/workers");
		Add<LimitsPage>(root, "hubs/{Hub}/limits");
		Add<AdminHubsPage>(root, "admin/hubs");
		Add<AdminKeysPage>(root, "admin/keys");
		Add<AdminMaintenancePage>(root, "admin/maintenance");

		return routes;

		void Add<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TPage>(string baseSegment, string tail)
			where TPage : class
		{
			routes.Add(new UiPageRoute(typeof(TPage), "/" + string.Join('/', new[] { baseSegment, tail }.Where(static segment => segment.Length > 0))));
		}
	}
}
