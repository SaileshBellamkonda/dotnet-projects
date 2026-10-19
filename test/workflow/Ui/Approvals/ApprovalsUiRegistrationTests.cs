// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.Workflow.Ui.Approvals;

/// <summary>
/// Covers what <see cref="WorkflowApprovalsUiServiceCollectionExtensions.AddWorkflowApprovalsUi"/> adds, and that a
/// host which does not call it has neither an approval route nor a link to one.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApprovalsUiRegistrationTests
{
	[Fact]
	public void WithoutTheInbox_AHostHasNoApprovalRouteOrNavigationEntry()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(ApprovalsUiTestContext.Configuration());
		using ServiceProvider provider = services.BuildServiceProvider();
		UiModule[] modules = [.. provider.GetServices<UiModule>()];

		Assert.DoesNotContain(Routes(modules), route => route.Contains("approvals", StringComparison.OrdinalIgnoreCase));
		Assert.DoesNotContain(
			modules.SelectMany(module => module.NavItems),
			item => item.Href.Contains("approvals", StringComparison.OrdinalIgnoreCase));
	}

	[Fact]
	public void WithTheInbox_AHostHasBoth()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(ApprovalsUiTestContext.Configuration());
		services.AddWorkflowApprovalsUi();
		using ServiceProvider provider = services.BuildServiceProvider();
		UiModule[] modules = [.. provider.GetServices<UiModule>()];

		Assert.Contains("/workflow/hubs/{Hub}/approvals", Routes(modules));
		Assert.Contains("/workflow/hubs/{Hub}/approvals/{ApprovalId}", Routes(modules));
		Assert.DoesNotContain("/workflow/approvals", Routes(modules));

		UiModule module = modules.Single(candidate => candidate.Id == WorkflowApprovalsUiModule.ID);
		UiNavItem item = Assert.Single(module.NavItems);
		Assert.Equal("workflow/hubs/default/approvals", item.Href);
		Assert.Equal(WorkflowUiModule.NAV_GROUP_ID, item.GroupId);
		Assert.Equal(WorkflowApprovalsUiPermissions.INBOX, item.RequiredPermission);

		// The inbox calls the API the workflow screens call, under the one name a forwarder knows.
		Assert.Single(provider.GetServices<UiDownstreamApi>());
	}

	[Fact]
	public void TheInbox_SharesTheRequestTimeoutOfTheWorkflowScreens_WithoutASecondHandler()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(ApprovalsUiTestContext.Configuration());
		services.AddWorkflowApprovalsUi();
		using ServiceProvider provider = services.BuildServiceProvider();

		List<WorkflowApiTimeoutHandler> handlers = [];
		HttpMessageHandler? handler = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(WorkflowUiModule.API_NAME);

		while (handler is DelegatingHandler delegating)
		{
			if (delegating is WorkflowApiTimeoutHandler timeout)
			{
				handlers.Add(timeout);
			}

			handler = delegating.InnerHandler;
		}

		// The one named client serves the screens and the inbox, so one handler limits the calls of both.
		Assert.Single(handlers);
	}

	[Fact]
	public void TheInbox_HasItsOwnResolverOfNavigationLinks_BesideThatOfTheWorkflowScreens()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(ApprovalsUiTestContext.Configuration());
		services.AddWorkflowApprovalsUi();
		services.AddScoped<NavigationManager>(static _ => new TestNavigation());
		using ServiceProvider provider = services.BuildServiceProvider();
		using IServiceScope scope = provider.CreateScope();

		IUiNavLinkResolver[] resolvers = [.. scope.ServiceProvider.GetServices<IUiNavLinkResolver>()];

		Assert.Equal([WorkflowUiModule.ID, WorkflowApprovalsUiModule.ID], resolvers.Select(static resolver => resolver.ModuleId).Order(StringComparer.Ordinal));

		// The entry of the inbox leads to the default hub, and the resolver turns it to the hub of the page.
		IUiNavLinkResolver inbox = resolvers.Single(static resolver => resolver.ModuleId == WorkflowApprovalsUiModule.ID);
		scope.ServiceProvider.GetRequiredService<NavigationManager>().NavigateTo("workflow/hubs/h2/instances");
		Assert.Equal("workflow/hubs/h2/approvals", inbox.Resolve("workflow/hubs/default/approvals"));
	}

	private sealed class TestNavigation : NavigationManager
	{
		public TestNavigation() => Initialize("http://localhost/", "http://localhost/");

		protected override void NavigateToCore(string uri, NavigationOptions options) => Uri = ToAbsoluteUri(uri).AbsoluteUri;
	}

	[Fact]
	public void TheNavigation_FollowsTheBasePathOfTheWorkflowScreens()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(ApprovalsUiTestContext.Configuration(), options => options.BasePath = "ops/wf");
		services.AddWorkflowApprovalsUi();
		using ServiceProvider provider = services.BuildServiceProvider();

		UiModule module = provider.GetServices<UiModule>().Single(candidate => candidate.Id == WorkflowApprovalsUiModule.ID);

		Assert.Equal("ops/wf/hubs/default/approvals", Assert.Single(module.NavItems).Href);
		Assert.Equal("ops/wf/hubs/default/approvals/a%201", provider.GetRequiredService<WorkflowUiUrls>().ForHub("default").Approval("a 1"));
	}

	[Theory]
	[InlineData("ops/wf", "/ops/wf", "ops/wf/hubs/default/approvals")]
	[InlineData("", "", "hubs/default/approvals")]
	public void TheRoutes_FollowTheBasePathOfTheWorkflowScreens_BelowTheHub(string basePath, string prefix, string href)
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(ApprovalsUiTestContext.Configuration(), options => options.BasePath = basePath);
		services.AddWorkflowApprovalsUi();
		using ServiceProvider provider = services.BuildServiceProvider();

		UiModule module = provider.GetServices<UiModule>().Single(candidate => candidate.Id == WorkflowApprovalsUiModule.ID);

		Assert.Equal(
			[$"{prefix}/hubs/{{Hub}}/approvals", $"{prefix}/hubs/{{Hub}}/approvals/{{ApprovalId}}"],
			Routes([module]).Order(StringComparer.Ordinal));
		Assert.Equal(href, Assert.Single(module.NavItems).Href);
	}

	[Fact]
	public void TheAddressesOfTheInbox_EscapeTheHubAndTheApprovalAsOneSegmentEach()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(ApprovalsUiTestContext.Configuration());
		services.AddWorkflowApprovalsUi();
		using ServiceProvider provider = services.BuildServiceProvider();

		WorkflowHubUrls hub = provider.GetRequiredService<WorkflowUiUrls>().ForHub("my hub#1");

		Assert.Equal("workflow/hubs/my%20hub%231/approvals", hub.Approvals());
		Assert.Equal("workflow/hubs/my%20hub%231/approvals/a%2Fb", hub.Approval("a/b"));
	}

	[Fact]
	public void ByDefault_TheInboxIsAtTheApplicationBase()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(ApprovalsUiTestContext.Configuration(), options => options.BasePath = new WorkflowUiOptions().BasePath);
		services.AddWorkflowApprovalsUi();
		using ServiceProvider provider = services.BuildServiceProvider();

		UiModule module = provider.GetServices<UiModule>().Single(candidate => candidate.Id == WorkflowApprovalsUiModule.ID);

		Assert.Empty(module.RoutePrefixes);
		Assert.Equal(["/hubs/{Hub}/approvals", "/hubs/{Hub}/approvals/{ApprovalId}"], Routes([module]).Order(StringComparer.Ordinal));
		Assert.Equal("hubs/default/approvals", Assert.Single(module.NavItems).Href);
	}

	[Fact]
	public void WithoutADefaultHub_TheNavigationEntryLeadsToTheEntryAddressOfTheWorkflowScreens()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(ApprovalsUiTestContext.Configuration(), options => options.DefaultTaskHub = string.Empty);
		services.AddWorkflowApprovalsUi();
		using ServiceProvider provider = services.BuildServiceProvider();

		UiModule module = provider.GetServices<UiModule>().Single(candidate => candidate.Id == WorkflowApprovalsUiModule.ID);

		Assert.Equal("workflow", Assert.Single(module.NavItems).Href);
	}

	[Fact]
	public void TheInbox_TakesTheUrlsOfTheWorkflowRegistration_NotAnotherOne()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(ApprovalsUiTestContext.Configuration(), options => options.BasePath = "ops/wf");
		services.AddWorkflowApprovalsUi();
		using ServiceProvider provider = services.BuildServiceProvider();

		WorkflowUiUrls urls = provider.GetRequiredService<WorkflowUiUrls>();

		Assert.Equal("ops/wf", urls.BasePath);
		Assert.Equal("default", urls.DefaultTaskHub);
		Assert.Same(urls, provider.GetRequiredService<WorkflowUiUrls>());
	}

	[Fact]
	public void BeforeTheWorkflowScreens_TheInboxIsRefused()
	{
		ServiceCollection services = new();

		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => services.AddWorkflowApprovalsUi());

		Assert.Contains("AddWorkflowUi", error.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void AddedTwice_TheInboxIsRefused()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(ApprovalsUiTestContext.Configuration());
		services.AddWorkflowApprovalsUi();

		Assert.Throws<InvalidOperationException>(() => services.AddWorkflowApprovalsUi());
	}

	[Theory]
	[InlineData(true, true, true)]
	[InlineData(false, true, false)]
	[InlineData(true, false, false)]
	public async Task TheNavigationEntry_NeedsTheFeatureAndThePermissionToRead(bool offered, bool allowed, bool granted)
	{
		FakeWorkflowPermissions workflow = new();
		if (!offered)
		{
			workflow.Granted.Remove(WorkflowApiFeatureNames.APPROVALS);
		}

		if (!allowed)
		{
			workflow.Granted.Remove(WorkflowApiPolicyNames.APPROVALS_READ);
		}

		using ServiceProvider provider = ProviderWith(workflow);
		using IServiceScope scope = provider.CreateScope();
		IUiPermissionProvider inbox = scope.ServiceProvider.GetServices<IUiPermissionProvider>()
			.Single(candidate => candidate.ModuleId == WorkflowApprovalsUiModule.ID);

		Assert.Equal(granted, await inbox.IsGrantedAsync(WorkflowApprovalsUiPermissions.INBOX, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	// The workflow module's provider drops its answers when the user or the hub changes, which the inbox has to hear.
	[Fact]
	public void AChangeOfTheWorkflowPermissions_IsAChangeOfTheInboxPermissions()
	{
		FakeWorkflowPermissions workflow = new();
		using ServiceProvider provider = ProviderWith(workflow);
		using IServiceScope scope = provider.CreateScope();
		IUiPermissionProvider inbox = scope.ServiceProvider.GetServices<IUiPermissionProvider>()
			.Single(candidate => candidate.ModuleId == WorkflowApprovalsUiModule.ID);
		int changes = 0;
		void Count(object? sender, EventArgs e) => changes++;

		inbox.Changed += Count;
		workflow.NotifyChanged();
		inbox.Changed -= Count;
		workflow.NotifyChanged();

		Assert.Equal(1, changes);
	}

	private static ServiceProvider ProviderWith(FakeWorkflowPermissions workflow)
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(ApprovalsUiTestContext.Configuration());
		services.RemoveAll<IUiPermissionProvider>();
		services.AddScoped<IUiPermissionProvider>(_ => workflow);
		services.AddWorkflowApprovalsUi();

		return services.BuildServiceProvider();
	}

	private static IEnumerable<string> Routes(IEnumerable<UiModule> modules)
		=> modules
			.Select(module => module.Assembly)
			.Distinct()
			.SelectMany(assembly => assembly.GetExportedTypes())
			.SelectMany(type => type.GetCustomAttributes<RouteAttribute>())
			.Select(route => route.Template);
}
