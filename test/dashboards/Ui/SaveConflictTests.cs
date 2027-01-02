// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Dashboards.Ui.Pages;

namespace GoldBull.Dashboards.Ui.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SaveConflictTests : EditTestContext
{
	[Fact]
	[Trait("Case", "TC-EDIT-010")]
	public async Task Conflict_ShouldOfferACopyAndOverwriteNothing()
	{
		Catalog.SaveStatus = DashboardStatus.Conflict;
		IRenderedComponent<DashboardEdit> cut = await ChangedAsync();

		await ClickAsync(cut, "dash-save");
		Assert.Contains("Someone else saved", cut.Markup, StringComparison.Ordinal);
		await ClickAsync(cut, "dash-save-copy");

		Assert.Single(Catalog.Updated);
		Assert.Equal("Changed (copy)", Assert.Single(Catalog.Created).Title);
		Assert.EndsWith($"dashboards/{FakeDashboardCatalog.Id}", Navigation.Uri, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-EDIT-010")]
	public async Task Conflict_ShouldOfferToReloadTheStoredDashboard()
	{
		Catalog.SaveStatus = DashboardStatus.Conflict;
		IRenderedComponent<DashboardEdit> cut = await ChangedAsync();
		await ClickAsync(cut, "dash-save");

		await ClickAsync(cut, "dash-reload");

		cut.WaitForAssertion(() => Assert.Equal("Operations", cut.Find("[data-testid=dash-title]").GetAttribute("value")));
		Assert.Empty(Catalog.Created);
	}

	[Fact]
	[Trait("Case", "TC-EDIT-011")]
	public async Task RefusedSave_ShouldListTheReasonsAndKeepTheDraft()
	{
		Catalog.SaveStatus = DashboardStatus.Invalid;
		Catalog.SaveErrors = ["A dataset is not available."];
		IRenderedComponent<DashboardEdit> cut = await ChangedAsync();

		await ClickAsync(cut, "dash-save");

		Assert.Contains("A dataset is not available.", cut.Find("[data-testid=dash-problems]").TextContent, StringComparison.Ordinal);
		Assert.Equal("Changed", cut.Find("[data-testid=dash-title]").GetAttribute("value"));
	}

	[Theory]
	[Trait("Case", "TC-EDIT-009")]
	[InlineData("confirm-cancel", "/edit")]
	[InlineData("confirm-ok", "/dashboards")]
	public async Task Leaving_ShouldAskWhenThereAreChanges(string answer, string ending)
	{
		IRenderedComponent<DashboardEdit> cut = await ChangedAsync();

		TaskCompletionSource moved = new(TaskCreationOptions.RunContinuationsAsynchronously);
		await cut.InvokeAsync(() => Navigation.NavigateTo("dashboards"));
		Navigation.LocationChanged += (_, _) => moved.TrySetResult();
		Answer(answer);

		// The address changes after the dialog closes and nothing renders then, so a render wait can miss it.
		if (answer == "confirm-ok")
		{
			await moved.Task.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		}

		Assert.EndsWith(ending, Navigation.Uri, StringComparison.Ordinal);
		Assert.Empty(Catalog.Updated);
	}

	private async Task<IRenderedComponent<DashboardEdit>> ChangedAsync()
	{
		IRenderedComponent<DashboardEdit> cut = Edit();
		await ChangeAsync(cut, "dash-title", "Changed").ConfigureAwait(true);

		return cut;
	}
}
