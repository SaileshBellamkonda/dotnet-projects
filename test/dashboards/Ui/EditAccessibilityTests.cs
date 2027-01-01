// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Dashboards.Ui.Components;
using GoldBull.Dashboards.Ui.Pages;

using Microsoft.AspNetCore.Components;

namespace GoldBull.Dashboards.Ui.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EditAccessibilityTests : EditTestContext
{
	[Fact]
	[Trait("Case", "TC-EDIT-008")]
	public async Task Move_ShouldAnnounceThePositionAndKeepFocusOnTheWidget()
	{
		IRenderedComponent<DashboardEdit> cut = Edit(Fixtures.Widget("a", DashboardWidgetKinds.Table), Fixtures.Widget("b", DashboardWidgetKinds.Table), Fixtures.Widget("c", DashboardWidgetKinds.Table));

		await ClickAsync(cut, "later-a");

		AngleSharp.Dom.IElement region = cut.Find("[aria-live=polite]");
		Assert.Equal("Moved Title a to position 2 of 3.", region.TextContent.Trim());
		cut.WaitForAssertion(() => JSInterop.VerifyFocusAsyncInvoke());
		AssertFocused(cut, "later");
	}

	[Fact]
	[Trait("Case", "TC-EDIT-008")]
	public async Task MoveToTheEnd_ShouldPutFocusOnTheButtonThatStillWorks()
	{
		IRenderedComponent<DashboardEdit> cut = Edit(Fixtures.Widget("a", DashboardWidgetKinds.Table), Fixtures.Widget("b", DashboardWidgetKinds.Table));

		await ClickAsync(cut, "later-a");

		cut.WaitForAssertion(() => JSInterop.VerifyFocusAsyncInvoke());
		AssertFocused(cut, "earlier");
	}

	// The focus call carries the reference of an element; this finds the button of widget "a" that holds it.
	private void AssertFocused(IRenderedComponent<DashboardEdit> cut, string action)
	{
		ElementReference focused = (ElementReference)JSInterop.VerifyFocusAsyncInvoke().Arguments[0]!;
		WidgetActions actions = cut.FindComponents<WidgetActions>().Single(static component => component.Instance.Widget.Id == "a").Instance;
		Assert.Equal(actions.Buttons[action].Id, focused.Id);
	}

	[Fact]
	[Trait("Case", "TC-EDIT-008")]
	public void Actions_ShouldBeNamedForTheirWidgetAndNeedNoDragging()
	{
		IRenderedComponent<DashboardEdit> cut = Edit(Fixtures.Widget("a", DashboardWidgetKinds.Table));

		Assert.Equal("Move Title a later", cut.Find("[data-testid=later-a]").GetAttribute("aria-label"));
		Assert.Empty(cut.FindAll("[draggable=true]"));
	}
}
