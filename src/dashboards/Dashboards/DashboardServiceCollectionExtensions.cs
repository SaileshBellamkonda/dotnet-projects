// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.Dashboards;

/// <summary>Registers the dashboard engine.</summary>
public static partial class DashboardServiceCollectionExtensions
{
	/// <summary>Adds what both a server and a browser need: options, validation, upgrades, the default sharing rules, the planner and the cache of each viewer.</summary>
	/// <param name="services">The services of the host.</param>
	/// <param name="configure">Changes the options, or <see langword="null"/>.</param>
	/// <returns>The services, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>A registration the host made earlier, such as its own <see cref="IDashboardAuthorizer"/> or <see cref="TimeProvider"/>, is kept.</remarks>
	public static IServiceCollection AddDashboards(this IServiceCollection services, Action<DashboardOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		DashboardOptions options = services.LastOrDefault(static service => service.ServiceType == typeof(DashboardOptions))?.ImplementationInstance as DashboardOptions ?? new();
		configure?.Invoke(options);
		services.TryAddSingleton(options);
		services.TryAddSingleton(TimeProvider.System);
		services.TryAddSingleton<DefinitionValidator>();
		services.TryAddSingleton(static _ => new DefinitionUpgrader());
		services.TryAddSingleton<QueryPlanner>();
		services.TryAddSingleton<IDashboardAuthorizer, DefaultDashboardAuthorizer>();
		services.TryAddScoped<ViewerResultCache>();

		return services;
	}

	/// <summary>Adds the catalog over a store. The host registers <see cref="IDashboardStore"/> and <see cref="IDashboardPrincipalProvider"/>.</summary>
	/// <param name="services">The services of the host.</param>
	/// <returns>The services, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddDashboardCatalog(this IServiceCollection services)
	{
		services.AddDashboards();
		services.TryAddScoped<IDashboardCatalog, DashboardCatalog>();

		return services;
	}
}
