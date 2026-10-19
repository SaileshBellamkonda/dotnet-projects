// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui.Approvals;

/// <summary>
/// Covers what the approval pages need: a user who may not read approvals gets the access-denied view and the page asks
/// the API for nothing; a user who may sees the page. The same shape as the tests of the other pages of a hub, which live
/// in the workflow screens' test project and cannot reach these pages.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApprovalPageAccessTests : ApprovalsUiTestContext
{
	// The page and the call it makes at once when it is shown.
	private static readonly (string Route, string Call)[] _pages =
	[
		("workflow/hubs/default/approvals", "list:default"),
		("workflow/hubs/default/approvals/a-1", "get:default:a-1"),
	];

	/// <summary>Gets one row for each page.</summary>
	public static TheoryData<string, string> EveryPage
	{
		get
		{
			TheoryData<string, string> rows = [];

			foreach ((string route, string call) in _pages)
			{
				rows.Add(route, call);
			}

			return rows;
		}
	}

	[Theory]
	[MemberData(nameof(EveryPage))]
	public void AUserWhoMayNotReadApprovals_GetsAccessDenied_AndThePageAsksForNothing(string route, string call)
	{
		Permissions.Granted.Remove(WorkflowApiPolicyNames.APPROVALS_READ);

		IRenderedComponent<Router> cut = RenderRoute(route);

		Assert.Equal("Access denied", Assert.Single(cut.FindAll("h1")).TextContent.Trim());
		Assert.Contains("You do not have permission to open this page.", cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain(call, ApprovalClient.Calls);
		Assert.Empty(ApprovalClient.Calls);
	}

	[Theory]
	[MemberData(nameof(EveryPage))]
	public void AUserWhoMayReadApprovals_SeesThePage(string route, string call)
	{
		IRenderedComponent<Router> cut = RenderRoute(route);

		cut.WaitForAssertion(() => Assert.Contains(call, ApprovalClient.Calls));
		Assert.DoesNotContain("Access denied", cut.Markup, StringComparison.Ordinal);
	}

	private IRenderedComponent<Router> RenderRoute(string href)
	{
		Services.GetRequiredService<NavigationManager>().NavigateTo(href);
		UiModule[] modules = [.. Services.GetServices<UiModule>()];
		Assembly application = typeof(ApprovalPageAccessTests).Assembly;

		return Render<Router>(parameters => parameters
			.Add(router => router.AppAssembly, application)
			.Add(router => router.AdditionalAssemblies, UiModuleAssemblies.GetAdditional(modules, application))
			.Add(router => router.Found, static routeData => builder =>
			{
				builder.OpenComponent<RouteView>(0);
				builder.AddComponentParameter(1, nameof(RouteView.RouteData), routeData);
				builder.CloseComponent();
			}));
	}
}
