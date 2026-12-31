// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Dashboards.Ui.Pages;
using GoldBull.Ui;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Dashboards.Ui.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DashboardCommandTests : EditTestContext
{
	private static readonly Guid _own = Guid.Parse("22222222-2222-2222-2222-222222222222");
	private static readonly Guid _shared = Guid.Parse("33333333-3333-3333-3333-333333333333");

	[Fact]
	[Trait("Case", "TC-EDIT-013")]
	public void List_ShouldOfferWhatTheUserMayDo()
	{
		IRenderedComponent<DashboardList> cut = List();

		Assert.Equal("dashboards/new", cut.Find("[data-testid=dash-new]").GetAttribute("href"));
		Assert.NotEmpty(cut.FindAll($"[data-testid=dash-edit-{_own}]"));
		Assert.NotEmpty(cut.FindAll($"[data-testid=dash-delete-{_own}]"));
		Assert.Empty(cut.FindAll($"[data-testid=dash-edit-{_shared}]"));
		Assert.Empty(cut.FindAll($"[data-testid=dash-delete-{_shared}]"));
		Assert.NotEmpty(cut.FindAll($"[data-testid=dash-copy-{_shared}]"));
	}

	[Fact]
	[Trait("Case", "TC-VIEW-019")]
	public async Task Commands_ShouldBeNamedWithWhatTheyShow()
	{
		IRenderedComponent<DashboardList> cut = List();
		AssertNamed();

		await ClickAsync(cut, $"dash-favourite-{_shared}");

		cut.WaitForAssertion(() => Assert.Equal("Remove favourite", cut.Find($"[data-testid=dash-favourite-{_shared}]").TextContent));
		AssertNamed();

		void AssertNamed() => Assert.All(cut.FindAll(".dash-commands .dash-command"), static command
			=> Assert.Contains(command.TextContent.Trim(), command.GetAttribute("aria-label"), StringComparison.OrdinalIgnoreCase));
	}

	[Fact]
	[Trait("Case", "TC-EDIT-013")]
	public async Task Favourite_ShouldBeStored()
	{
		IRenderedComponent<DashboardList> cut = List();

		await ClickAsync(cut, $"dash-favourite-{_shared}");

		(Guid id, DashboardPreference preference) = Assert.Single(Catalog.Preferences);
		Assert.Equal((_shared, true), (id, preference.IsFavorite));
	}

	[Fact]
	[Trait("Case", "TC-EDIT-013")]
	public async Task Copy_ShouldCopyAndOpenTheCopy()
	{
		IRenderedComponent<DashboardList> cut = List();

		await ClickAsync(cut, $"dash-copy-{_shared}");

		Assert.Equal((_shared, "Theirs (copy)"), Assert.Single(Catalog.Copied));
		Assert.EndsWith($"dashboards/{FakeDashboardCatalog.Id}", Navigation.Uri, StringComparison.Ordinal);
	}

	[Theory]
	[Trait("Case", "TC-EDIT-013")]
	[InlineData("confirm-cancel", 0)]
	[InlineData("confirm-ok", 1)]
	public async Task Delete_ShouldAskFirst(string answer, int deleted)
	{
		IRenderedComponent<DashboardList> cut = List();

		Task deleting = ClickAsync(cut, $"dash-delete-{_own}");
		Answer(answer);
		await deleting.ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Equal(deleted, Catalog.Deleted.Count));
	}

	[Fact]
	[Trait("Case", "TC-EDIT-013")]
	public void View_ShouldOfferEditAndCopy()
	{
		IRenderedComponent<DashboardView> cut = Open();

		cut.WaitForAssertion(() => Assert.Equal($"dashboards/{FakeDashboardCatalog.Id}/edit", cut.Find($"[data-testid=dash-edit-{FakeDashboardCatalog.Id}]").GetAttribute("href")));
		Assert.NotEmpty(cut.FindAll($"[data-testid=dash-copy-{FakeDashboardCatalog.Id}]"));
	}

	[Fact]
	[Trait("Case", "TC-EDIT-014")]
	public async Task RefusedCreate_ShouldHideWhatCreates()
	{
		Services.AddSingleton<IDashboardPrincipalProvider, FixedPrincipal>();
		Services.AddSingleton<IDashboardAuthorizer, NoCreate>();
		Source.Templates.Add(new DataTemplate("overview", "Overview", """{"schemaVersion":1,"title":"From template","widgets":[]}"""));

		IRenderedComponent<DashboardList> cut = List();

		Assert.Empty(cut.FindAll("[data-testid=dash-new]"));
		Assert.Empty(cut.FindAll($"[data-testid=dash-copy-{_shared}]"));
		Assert.Empty(cut.FindAll("[data-testid=dash-list-templates]"));
		IUiPermissionProvider provider = Services.GetServices<IUiPermissionProvider>().Single(static candidate => candidate.ModuleId == DashboardsUiModule.ID);
		Assert.False(await provider.IsGrantedAsync(DashboardsUiPermissions.CREATE, Xunit.TestContext.Current.CancellationToken));
	}

	[Fact]
	[Trait("Case", "TC-EDIT-014")]
	public void Module_ShouldOfferTheNewDashboardCommandOnlyWithThePermission()
	{
		UiModule module = Services.GetServices<UiModule>().Single();

		UiCommand command = Assert.Single(module.Commands);
		Assert.Equal(("New dashboard", "dashboards/new"), (command.Title, command.Href));
		Assert.Equal([DashboardsUiPermissions.CREATE], command.RequiredPermissions);
	}

	private IRenderedComponent<DashboardList> List()
	{
		_ = Overlays;
		Catalog.Summaries.Add(Fixtures.Summary(_own, "Ours"));
		Catalog.Summaries.Add(Fixtures.Summary(_shared, "Theirs", isOwner: false));
		IRenderedComponent<DashboardList> cut = Render<DashboardList>();
		cut.WaitForElement("[data-testid=dash-list-mine]");

		return cut;
	}

	[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1812", Justification = "Created by the service provider.")]
	private sealed class FixedPrincipal : IDashboardPrincipalProvider
	{
		public ValueTask<DashboardPrincipal?> GetPrincipalAsync(CancellationToken cancellationToken = default)
			=> new(new DashboardPrincipal("viewer", "test", [], false));
	}

	[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1812", Justification = "Created by the service provider.")]
	private sealed class NoCreate : IDashboardAuthorizer
	{
		public ValueTask<bool> IsAllowedAsync(DashboardPrincipal principal, DashboardAction action, DashboardAccess? access, CancellationToken cancellationToken = default)
			=> new(action != DashboardAction.Create);
	}
}
