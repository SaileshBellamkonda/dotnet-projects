// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Dashboards.Ui.Pages;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Dashboards.Ui.Tests;

/// <summary>The edit page as a host shows it: with the provider in which the confirmations open.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Base class for public xUnit test classes; must be public so they can derive from it.")]
public abstract class EditTestContext : DashboardsUiTestContext
{
	private IRenderedComponent<OverlayProvider>? _overlays;

	private protected IRenderedComponent<OverlayProvider> Overlays => _overlays ??= Render<OverlayProvider>();

	private protected NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

	private protected IRenderedComponent<DashboardEdit> Edit(params DashboardWidget[] widgets)
	{
		_ = Overlays;
		Catalog.Definition = Catalog.Definition with { Widgets = widgets };
		Navigation.NavigateTo($"dashboards/{FakeDashboardCatalog.Id}/edit");
		IRenderedComponent<DashboardEdit> cut = Render<DashboardEdit>(parameters => parameters.Add(page => page.Id, FakeDashboardCatalog.Id));
		cut.WaitForElement("[data-testid=dash-add-widget]");

		return cut;
	}

	private protected static Task ClickAsync<TComponent>(IRenderedComponent<TComponent> cut, string testId)
		where TComponent : Microsoft.AspNetCore.Components.IComponent
		=> cut.Find($"[data-testid={testId}]").ClickAsync(new MouseEventArgs());

	private protected static Task ChangeAsync<TComponent>(IRenderedComponent<TComponent> cut, string testId, object value)
		where TComponent : Microsoft.AspNetCore.Components.IComponent
		=> cut.Find($"[data-testid={testId}]").ChangeAsync(new ChangeEventArgs { Value = value });

	private protected static string[] Titles<TComponent>(IRenderedComponent<TComponent> cut)
		where TComponent : Microsoft.AspNetCore.Components.IComponent
		=> [.. cut.FindAll(".dash-cell h2").Select(static heading => heading.TextContent.Trim())];

	private protected void Answer(string testId)
	{
		Overlays.WaitForElement($"[data-testid={testId}]").Click();
	}
}
