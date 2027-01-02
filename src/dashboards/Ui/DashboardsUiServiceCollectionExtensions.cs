// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Dashboards.Ui.Pages;
using GoldBull.Ui;
using GoldBull.Ui.Components;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Dashboards.Ui;

/// <summary>Registers the dashboard screens.</summary>
public static partial class DashboardsUiServiceCollectionExtensions
{
	private const string ROUTE = "dashboards";

	/// <summary>Adds the dashboard screens as a UI module, with the engine services they use.</summary>
	/// <param name="services">The services of the host.</param>
	/// <returns><paramref name="services"/>.</returns>
	/// <remarks>
	/// The host registers an <see cref="IDashboardCatalog"/> and at least one <see cref="DataSources.IDataSource"/>. The
	/// screens are routed at <c>/dashboards</c>.
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddDashboardsUi(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.AddDashboards();
		services.AddScoped<IUiPermissionProvider, DashboardsPermissionProvider>();

		return services.AddUiModule(new UiModule(DashboardsUiModule.ID, typeof(DashboardList).Assembly)
		{
			RoutePrefixes = [ROUTE],
			NavItems = [new UiNavItem("Dashboards", ROUTE) { Icon = UiIcons.DASHBOARD, Order = 40 }],
			Commands =
			[
				new UiCommand("New dashboard", $"{ROUTE}/new") { Icon = UiIcons.DASHBOARD, RequiredPermissions = [DashboardsUiPermissions.CREATE] },
			],
			StyleSheets = [DashboardsUiModule.STYLE_SHEET],
		});
	}
}
