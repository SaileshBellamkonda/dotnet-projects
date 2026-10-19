// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.Workflow.Ui.Approvals;

/// <summary>
/// Opens the approval pages through the real router, over the assemblies of the registered modules, as a host does.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApprovalRoutingTests : ApprovalsUiTestContext
{
	[Fact]
	public void TheInbox_OpensAtItsAddress()
	{
		IRenderedComponent<Router> cut = RenderRoute("workflow/hubs/default/approvals");

		cut.WaitForAssertion(() => Assert.Contains("list:default", ApprovalClient.Calls));
	}

	[Theory]
	[InlineData("ops/wf", "ops/wf/hubs/default/approvals", "workflow/hubs/default/approvals")]
	[InlineData("", "hubs/default/approvals", "ops/wf/hubs/default/approvals")]
	public void TheInbox_OpensBelowTheBaseSetInCode_AndNotElsewhere(string basePath, string own, string other)
	{
		using BasedContext context = new(basePath);

		IRenderedComponent<Router> routed = RenderRoute(context, own);
		routed.WaitForAssertion(() => Assert.Contains("list:default", context.ApprovalClient.Calls));

		context.ApprovalClient.Calls.Clear();
		IRenderedComponent<Router> elsewhere = RenderRoute(context, other);

		Assert.Contains("Not found", elsewhere.Markup, StringComparison.Ordinal);
		Assert.Empty(context.ApprovalClient.Calls);
	}

	[Fact]
	public void TheInbox_OpensForTheHubOfTheAddress_WhateverItsName()
	{
		IRenderedComponent<Router> cut = RenderRoute("workflow/hubs/my%20hub%231/approvals");

		cut.WaitForAssertion(() => Assert.Contains("list:my hub#1", ApprovalClient.Calls));
	}

	[Fact]
	public void TheLinkToOneApproval_OfAHubThatNeedsEscaping_ReachesItsPageForThatHub()
	{
		string href = Services.GetRequiredService<WorkflowUiUrls>().ForHub("my hub#1").Approval("a/b");

		Assert.Equal("workflow/hubs/my%20hub%231/approvals/a%2Fb", href);

		IRenderedComponent<Router> cut = RenderRoute(href);

		cut.WaitForAssertion(() => Assert.Contains("get:my hub#1:a/b", ApprovalClient.Calls));
	}

	[Theory]
	[InlineData("workflow/approvals")]
	[InlineData("workflow/approvals/a-1")]
	public void TheOldAddresses_AnswerNothing(string address)
	{
		IRenderedComponent<Router> cut = RenderRoute(address);

		Assert.Contains("Not found", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(ApprovalClient.Calls);
	}

	[Fact]
	public void TheLinkToOneApproval_ReachesItsPageWithTheIdWhole()
	{
		string href = Services.GetRequiredService<WorkflowUiUrls>().ForHub("default").Approval("a b#1");

		IRenderedComponent<Router> cut = RenderRoute(href);

		cut.WaitForAssertion(() => Assert.Contains("get:default:a b#1", ApprovalClient.Calls));
	}

	private IRenderedComponent<Router> RenderRoute(string href) => RenderRoute(this, href);

	private static IRenderedComponent<Router> RenderRoute(BunitContext context, string href)
	{
		context.Services.GetRequiredService<NavigationManager>().NavigateTo(href);
		UiModule[] modules = [.. context.Services.GetServices<UiModule>()];
		Assembly application = typeof(ApprovalRoutingTests).Assembly;

		return context.Render<Router>(parameters => parameters
			.Add(router => router.AppAssembly, application)
			.Add(router => router.AdditionalAssemblies, UiModuleAssemblies.GetAdditional(modules, application))
			.Add(router => router.Found, static routeData => builder =>
			{
				builder.OpenComponent<RouteView>(0);
				builder.AddComponentParameter(1, nameof(RouteView.RouteData), routeData);
				builder.CloseComponent();
			}));
	}

	/// <summary>
	/// A host whose workflow module is registered with a base path, the way a host sets it in code. The module reads the base
	/// when it is registered, so each base needs a context of its own.
	/// </summary>
	private sealed class BasedContext : BunitContext
	{
		public BasedContext(string basePath)
		{
			Services.AddLumeo();
			JSInterop.Mode = JSRuntimeMode.Loose;
			AddAuthorization().SetAuthorized("approver");
			Services.AddWorkflowUi(ApprovalsUiTestContext.Configuration(), options => options.BasePath = basePath);
			Services.RemoveAll<IUiPermissionProvider>();
			Services.AddScoped<IUiPermissionProvider>(_ => new FakeWorkflowPermissions());
			Services.AddWorkflowApprovalsUi();
			Services.AddSingleton<IWorkflowApprovalApiClient>(ApprovalClient);
			ApprovalsUiTestContext.AddNoHubList(Services);
		}

		public FakeWorkflowApprovalApiClient ApprovalClient { get; } = new();
	}
}
