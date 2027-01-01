// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Dashboards.Ui.Pages;

namespace GoldBull.Dashboards.Ui.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DashboardDraftTests : EditTestContext
{
	[Fact]
	[Trait("Case", "TC-EDIT-001")]
	public void Draft_ShouldLeaveTheStoredDefinitionAlone()
	{
		DashboardDefinition stored = Fixtures.Definition(Fixtures.Widget("a", DashboardWidgetKinds.TABLE), Fixtures.Widget("b", DashboardWidgetKinds.TABLE));
		DashboardDraft draft = new(stored, 3);

		draft.Move("b", -1);
		draft.Describe("Changed", "More");

		Assert.True(draft.IsDirty);
		Assert.Equal(["b", "a"], draft.Definition.Widgets.Select(static widget => widget.Id));
		Assert.Equal(["a", "b"], stored.Widgets.Select(static widget => widget.Id));
		Assert.Equal("Operations", stored.Title);
		Assert.Equal(3, draft.Version);
	}

	[Fact]
	[Trait("Case", "TC-EDIT-006")]
	public void Draft_ShouldKeepEveryActionWithinItsLimits()
	{
		DashboardDraft draft = new(Fixtures.Definition(Fixtures.Widget("a", DashboardWidgetKinds.TABLE)), 1);

		Assert.False(draft.Move("a", -1));
		Assert.False(draft.Move("a", 1));
		Assert.False(draft.Resize("a", 1));
		Assert.True(draft.Resize("a", -1));
		Assert.True(draft.ChangeHeight("a", 1));
		Assert.False(draft.ChangeHeight("a", 1));
		string copy = draft.Duplicate("a")!;
		Assert.NotEqual("a", copy);
		Assert.Equal([11, 11], draft.Definition.Widgets.Select(static widget => widget.Width));
		Assert.Equal(["large", "large"], draft.Definition.Widgets.Select(static widget => widget.Height));
		Assert.True(draft.Remove(copy));

		for (int count = 1; count < 24; count++)
		{
			draft.Add(Fixtures.Widget("a", DashboardWidgetKinds.TABLE));
		}

		Assert.Null(draft.Duplicate("a"));
		Assert.Equal(24, draft.Definition.Widgets.Select(static widget => widget.Id).Distinct().Count());
	}

	[Theory]
	[Trait("Case", "TC-EDIT-002")]
	[InlineData(DashboardPermission.View, false)]
	[InlineData(DashboardPermission.Edit, true)]
	public void EditRoute_ShouldOpenTheViewWithoutEditRights(DashboardPermission permission, bool newerFormat)
	{
		Catalog.Permission = permission;
		Catalog.IsReadOnly = newerFormat;
		Navigation.NavigateTo($"dashboards/{FakeDashboardCatalog.Id}/edit");

		IRenderedComponent<DashboardEdit> cut = Render<DashboardEdit>(parameters => parameters.Add(page => page.Id, FakeDashboardCatalog.Id));

		cut.WaitForAssertion(() => Assert.EndsWith($"dashboards/{FakeDashboardCatalog.Id}", Navigation.Uri, StringComparison.Ordinal));
		Assert.Empty(cut.FindAll("[data-testid=dash-save]"));
	}
}
