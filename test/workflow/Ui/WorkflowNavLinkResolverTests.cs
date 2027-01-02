// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers how the entries of the menu and the palette follow the hub of the page: which addresses are rewritten, from which
/// hub, and what the resolver leaves alone.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowNavLinkResolverTests : WorkflowUiTestContext
{
	private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

	private WorkflowHubSelection Hubs => Services.GetRequiredService<WorkflowHubSelection>();

	[Theory]
	[InlineData("workflow", "workflow/hubs/default", "workflow/hubs/h2")]
	[InlineData("workflow", "workflow/hubs/default/instances", "workflow/hubs/h2/instances")]
	[InlineData("workflow", "workflow/hubs/default/instances?status=Running", "workflow/hubs/h2/instances?status=Running")]
	[InlineData("workflow", "workflow/hubs/default/entities/cleanup", "workflow/hubs/h2/entities/cleanup")]
	[InlineData("workflow", "workflow/hubs/default/approvals", "workflow/hubs/h2/approvals")]
	[InlineData("", "hubs/default", "hubs/h2")]
	[InlineData("", "hubs/default/start", "hubs/h2/start")]
	[InlineData("ops/wf", "ops/wf/hubs/default/runs", "ops/wf/hubs/h2/runs")]
	public void AnAddressOfTheDefaultHub_IsRewrittenToTheHubOfThePage(string basePath, string href, string expected)
	{
		ArgumentNullException.ThrowIfNull(basePath);
		using WorkflowNavLinkResolver resolver = Resolver(basePath);
		Navigation.NavigateTo(Join(basePath, "hubs/h2/instances/i-1?x=1"));

		Assert.Equal(expected, resolver.Resolve(href));
	}

	[Fact]
	public void AHubThatNeedsEscaping_IsEscapedAsOneSegment()
	{
		using WorkflowNavLinkResolver resolver = Resolver("workflow");
		Navigation.NavigateTo("workflow/hubs/my%20hub%231/runs");

		Assert.Equal("workflow/hubs/my%20hub%231/instances", resolver.Resolve("workflow/hubs/default/instances"));
	}

	[Theory]
	[InlineData("workflow/admin/hubs")]
	[InlineData("workflow/admin/keys")]
	[InlineData("workflow/admin/maintenance")]
	[InlineData("workflow")]
	[InlineData("workflow/hubs/defaults")]
	[InlineData("workflow/hubs/other/instances")]
	[InlineData("elsewhere/hubs/default")]
	[InlineData("")]
	public void AnyOtherAddress_PassesThrough(string href)
	{
		using WorkflowNavLinkResolver resolver = Resolver("workflow");
		Navigation.NavigateTo("workflow/hubs/h2");

		Assert.Equal(href, resolver.Resolve(href));
	}

	[Fact]
	public void OnAPageWithoutAHub_TheSelectedHubIsTheOne()
	{
		using WorkflowNavLinkResolver resolver = Resolver("workflow");
		Navigation.NavigateTo("workflow/admin/keys");
		Assert.Equal("workflow/hubs/default/runs", resolver.Resolve("workflow/hubs/default/runs"));

		Hubs.Select("h3");

		Assert.Equal("workflow/hubs/h3/runs", resolver.Resolve("workflow/hubs/default/runs"));
	}

	[Fact]
	public void TheAddressOfThePage_WinsOverTheSelection_BeforeAnySelectionEvent()
	{
		using WorkflowNavLinkResolver resolver = Resolver("workflow");
		Hubs.Select("h3");
		Navigation.NavigateTo("workflow/hubs/h2/instances");

		Assert.Equal("workflow/hubs/h2/runs", resolver.Resolve("workflow/hubs/default/runs"));
	}

	[Fact]
	public void AnAddressHubTheUserMayNotUse_IsNotFollowed_TheSelectedHubIs()
	{
		using WorkflowNavLinkResolver resolver = Resolver("workflow");
		Hubs.Select("h3");
		Navigation.NavigateTo("workflow/hubs/secret/instances");
		Assert.Equal("workflow/hubs/secret/runs", resolver.Resolve("workflow/hubs/default/runs"));
		int raised = 0;
		resolver.Changed += (_, _) => raised++;

		Hubs.MarkRefused("secret");

		Assert.Equal(1, raised);
		Assert.Equal("workflow/hubs/h3/runs", resolver.Resolve("workflow/hubs/default/runs"));
		// Only that hub is refused: the address of another hub is still the page's.
		Navigation.NavigateTo("workflow/hubs/h2/instances");
		Assert.Equal("workflow/hubs/h2/runs", resolver.Resolve("workflow/hubs/default/runs"));
	}

	[Fact]
	public void AHubThatIsSelectedAgain_IsNoLongerRefused()
	{
		using WorkflowNavLinkResolver resolver = Resolver("workflow");
		Hubs.MarkRefused("secret");
		Navigation.NavigateTo("workflow/hubs/secret");

		Hubs.Select("secret");

		Assert.Equal("workflow/hubs/secret/runs", resolver.Resolve("workflow/hubs/default/runs"));
	}

	[Fact]
	public void WithoutADefaultHub_NothingIsRewritten()
	{
		WorkflowUiUrls urls = new("workflow");
		using WorkflowNavLinkResolver resolver = new(WorkflowUiModule.ID, urls, Hubs, Navigation);
		Navigation.NavigateTo("workflow/hubs/h2/instances");

		Assert.Equal("workflow", resolver.Resolve("workflow"));
		Assert.Equal("workflow/hubs/default/runs", resolver.Resolve("workflow/hubs/default/runs"));
	}

	[Fact]
	public void EveryEntryAndCommandOfTheModules_HoldsTheHubOfThePage_ExceptTheAdministration()
	{
		ServiceCollection services = new();
		services.AddWorkflowUi(Configuration());
		using ServiceProvider provider = services.BuildServiceProvider();
		using WorkflowNavLinkResolver resolver = Resolver("workflow");
		Navigation.NavigateTo("workflow/hubs/h2/instances");
		UiModule module = provider.GetServices<UiModule>().Single(static candidate => candidate.Id == WorkflowUiModule.ID);

		string[] hrefs = [.. module.NavItems.Select(static item => item.Href), .. module.Commands.Select(static command => command.Href)];
		string[] resolved = [.. hrefs.Select(resolver.Resolve)];

		Assert.All(resolved.Where(static href => !href.Contains("/admin/", StringComparison.Ordinal)), static href => Assert.StartsWith("workflow/hubs/h2", href, StringComparison.Ordinal));
		Assert.Equal(["workflow/admin/hubs", "workflow/admin/keys", "workflow/admin/maintenance"], resolved.Where(static href => href.Contains("/admin/", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
		Assert.Contains("workflow/hubs/h2/limits", resolved);
		Assert.Equal(12, resolved.Count(static href => href.StartsWith("workflow/hubs/h2", StringComparison.Ordinal)));
	}

	[Fact]
	public void ASelection_RaisesChanged_AndADisposedResolverNoLonger()
	{
		using WorkflowNavLinkResolver resolver = Resolver("workflow");
		int raised = 0;
		resolver.Changed += (_, _) => raised++;

		Hubs.Select("h2");
		Assert.Equal(1, raised);

		resolver.Dispose();
		Hubs.Select("h3");
		Assert.Equal(1, raised);
	}

	[Fact]
	public void TheResolver_NamesTheModuleItWasGiven()
	{
		using WorkflowNavLinkResolver own = Resolver("workflow");
		Assert.Equal(WorkflowUiModule.ID, own.ModuleId);
		using WorkflowNavLinkResolver other = new("other", new WorkflowUiUrls("workflow", "default"), Hubs, Navigation);
		Assert.Equal("other", other.ModuleId);
	}

	private WorkflowNavLinkResolver Resolver(string basePath)
		=> new(WorkflowUiModule.ID, new WorkflowUiUrls(basePath, "default"), Hubs, Navigation);

	private static string Join(string basePath, string tail) => basePath.Length == 0 ? tail : $"{basePath}/{tail}";
}
