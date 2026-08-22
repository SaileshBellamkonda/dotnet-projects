// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Approvals.Services;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui.Approvals;

/// <summary>
/// Adds the approval inbox to a Blazor host that shows the workflow screens.
/// </summary>
public static class WorkflowApprovalsUiServiceCollectionExtensions
{
	/// <summary>
	/// Adds the approval inbox module: its pages and navigation entry, its permissions and the client of the approval
	/// routes. Opt-in: without this call a host has no approval page and no link to one.
	/// </summary>
	/// <param name="services">The service collection to add to.</param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// <c>AddWorkflowUi</c> was not called before, or the module was already added.
	/// </exception>
	/// <remarks>
	/// <para>
	/// Call it after <c>AddWorkflowUi</c>, on the server and, when pages run in the browser, in the browser project too.
	/// The inbox calls the same API as the workflow screens, with the same credential, scopes and forwarder, and lives
	/// is routed at <c>&lt;base&gt;/hubs/{hub}/approvals</c> below their base path.
	/// </para>
	/// <para>
	/// The API serves approvals only when it maps them (<c>MapWorkflowApprovalApi</c>) and registers an authorizer that
	/// says which approval groups a user is in. Where it does not, the navigation entry stays hidden and the page says
	/// that the feature is not available.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// builder.Services.AddWorkflowUi(builder.Configuration);
	/// builder.Services.AddWorkflowApprovalsUi();
	/// </code>
	/// </example>
	public static IServiceCollection AddWorkflowApprovalsUi(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		// What AddWorkflowUi registered says where its screens are and how its API is reached.
		UiModule? workflow = Instances<UiModule>(services).FirstOrDefault(static candidate => string.Equals(candidate.Id, WorkflowUiModule.ID, StringComparison.Ordinal));
		WorkflowUiUrls? urls = Instances<WorkflowUiUrls>(services).FirstOrDefault();
		UiDownstreamApi? api = Instances<UiDownstreamApi>(services).FirstOrDefault(static candidate => string.Equals(candidate.Name, WorkflowUiModule.API_NAME, StringComparison.Ordinal));

		if (workflow is null || urls is null || api is null)
		{
			throw new InvalidOperationException($"Call AddWorkflowUi before {nameof(AddWorkflowApprovalsUi)}.");
		}

		services.AddUiModule(CreateModule(urls));
		services.AddScoped<IUiPermissionProvider, ApprovalPermissionProvider>();
		services.AddScoped<IUiNavLinkResolver>(static provider => new WorkflowNavLinkResolver(
			WorkflowApprovalsUiModule.ID,
			provider.GetRequiredService<WorkflowUiUrls>(),
			provider.GetRequiredService<WorkflowHubSelection>(),
			provider.GetRequiredService<NavigationManager>()));
		services.AddUiApiClient<IWorkflowApprovalApiClient>(api, static (client, _) => WorkflowApiClientFactory.CreateApprovals(client));

		return services;
	}

	private static IEnumerable<T> Instances<T>(IServiceCollection services)
		=> services.Where(static descriptor => !descriptor.IsKeyedService).Select(static descriptor => descriptor.ImplementationInstance).OfType<T>();

	// The inbox is routed below the base of the workflow screens, which the registration of those screens fixed.
	private static UiModule CreateModule(WorkflowUiUrls urls) => new(WorkflowApprovalsUiModule.ID, UiRouteAssemblies.Build("GoldBull.Workflow.Ui.Approvals.Routes", ApprovalPageRoutes.For(urls.BasePath)))
	{
		RoutePrefixes = urls.BasePath.Length == 0 ? [] : [urls.BasePath],
		NavGroups = [new UiNavGroup(WorkflowUiModule.NAV_GROUP_ID, "Workflow")],
		NavItems =
		[
			// Without a default hub (the options check stops such a host at start) the entry leads to the workflow screens.
			new UiNavItem("Approvals", urls.DefaultTaskHub.Length == 0 ? urls.Dashboard : urls.ForHub(urls.DefaultTaskHub).Approvals())
			{
				Icon = UiIcons.APPROVALS,
				GroupId = WorkflowUiModule.NAV_GROUP_ID,
				Order = 30,
				RequiredPermission = WorkflowApprovalsUiPermissions.INBOX,
			},
		],
	};
}
