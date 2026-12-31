// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Dashboards.Ui.Pages;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Dashboards.Ui.Tests;

/// <summary>Shared bUnit setup: a signed-in user, the screens as a host registers them, and fakes behind them.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Base class for public xUnit test classes; must be public so they can derive from it.")]
public abstract class DashboardsUiTestContext : BunitContext
{
	/// <summary>Registers the services every derived test class needs.</summary>
	protected DashboardsUiTestContext()
	{
		Services.AddLumeo();
		JSInterop.Mode = JSRuntimeMode.Loose;
		AddAuthorization().SetAuthorized("viewer");
		Services.AddSingleton<TimeProvider>(Clock);
		Services.AddSingleton<IDashboardCatalog>(Catalog);
		Services.AddSingleton<IDataSource>(Source);
		Services.AddDashboardsUi();
	}

	private protected ManualTimeProvider Clock { get; } = new();

	private protected FakeDashboardCatalog Catalog { get; } = new();

	private protected FakeDataSource Source { get; } = new();

	/// <summary>Opens the view of a dashboard with these widgets.</summary>
	private protected IRenderedComponent<DashboardView> Open(params DashboardWidget[] widgets)
	{
		Catalog.Definition = Catalog.Definition with { Widgets = widgets };

		return Render<DashboardView>(parameters => parameters.Add(view => view.Id, FakeDashboardCatalog.Id));
	}
}
