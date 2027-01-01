// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Dashboards.Ui.Pages;

namespace GoldBull.Dashboards.Ui.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ShareDialogTests : EditTestContext
{
	[Fact]
	[Trait("Case", "TC-SHARE-001")]
	public async Task Dialog_ShouldListEveryLiteralValueOfTheDefinition()
	{
		DashboardWidget widget = Fixtures.Widget("t", DashboardWidgetKinds.Table, "list") with
		{
			Data = new DashboardWidgetData
			{
				Source = "demo",
				Dataset = "list",
				Scope = "hub-payments",
				Filters = [new DashboardFilter { Field = "name", Operator = "equals", Values = ["order-7"] }, new DashboardFilter { Field = "tag", Operator = "in", Values = ["vip", "eu"] }],
			},
		};
		await OpenDialogAsync(widget);

		string warning = Overlays.Find("[data-testid=dash-share-values]").TextContent;

		foreach (string value in new[] { "hub-payments", "order-7", "vip", "eu" })
		{
			Assert.Contains(value, warning, StringComparison.Ordinal);
		}
	}

	[Theory]
	[Trait("Case", "TC-SHARE-002")]
	[InlineData(true, 1)]
	[InlineData(false, 0)]
	public async Task Everyone_ShouldBeOfferedOnlyToWhoMay(bool may, int offered)
	{
		Catalog.CanShareWithEveryone = may;

		await OpenDialogAsync();

		Assert.Equal(offered, Overlays.FindAll("[data-testid=dash-share-everyone]").Count);
	}

	[Fact]
	[Trait("Case", "TC-SHARE-002")]
	public async Task ExistingEveryoneShare_ShouldBeKeptOrRemovedWithoutTheRole()
	{
		Catalog.Shares.Add(new DashboardShare(DashboardPrincipalKind.Everyone, null, DashboardPermission.View));
		await OpenDialogAsync();

		await ClickAsync(Overlays, "dash-share-remove-0");
		await ClickAsync(Overlays, "dash-share-save");

		Assert.Empty(Assert.Single(Catalog.SavedShares));
	}

	[Fact]
	[Trait("Case", "TC-SHARE-003")]
	public async Task Roles_ShouldBeSavedAsShown()
	{
		await OpenDialogAsync();

		await ChangeAsync(Overlays, "dash-share-role", "operators");
		await ChangeAsync(Overlays, "dash-share-permission", "Edit");
		await ClickAsync(Overlays, "dash-share-add");
		await ClickAsync(Overlays, "dash-share-save");

		Assert.Equal([new DashboardShare(DashboardPrincipalKind.Role, "operators", DashboardPermission.Edit)], Assert.Single(Catalog.SavedShares));
	}

	[Theory]
	[Trait("Case", "TC-SHARE-004")]
	[InlineData(DashboardPermission.Edit, 1)]
	[InlineData(DashboardPermission.View, 0)]
	public void View_ShouldOfferSharingToTheOwnerOnly(DashboardPermission permission, int offered)
	{
		Catalog.Permission = permission;

		IRenderedComponent<DashboardView> cut = Open();

		cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll($"[data-testid=dash-favourite-{FakeDashboardCatalog.Id}]")));
		Assert.Equal(offered, cut.FindAll($"[data-testid=dash-share-{FakeDashboardCatalog.Id}]").Count);
	}

	private async Task OpenDialogAsync(params DashboardWidget[] widgets)
	{
		_ = Overlays;
		IRenderedComponent<DashboardView> cut = Open(widgets);
		cut.WaitForElement($"[data-testid=dash-share-{FakeDashboardCatalog.Id}]");
		_ = ClickAsync(cut, $"dash-share-{FakeDashboardCatalog.Id}");
		await Task.Yield();
		Overlays.WaitForElement("[data-testid=dash-share-save]");
	}
}
