// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Dashboards.Ui.Server;

/// <summary>Registers the server half of the dashboards.</summary>
public static partial class DashboardsServerHostApplicationBuilderExtensions
{
	/// <summary>Adds the dashboard catalog, acting for the user the server signed in.</summary>
	/// <param name="builder">The host being built.</param>
	/// <param name="configure">Sets the roles that administer dashboards and share them with everyone.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <remarks>
	/// The host registers an <see cref="IDashboardStore"/> and fails to start without one. The owner of a dashboard is the
	/// <c>sub</c> claim with its issuer; a user without that claim has no access.
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	public static IHostApplicationBuilder AddDashboardsServer(this IHostApplicationBuilder builder, Action<DashboardOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.Services.AddHttpContextAccessor();
		builder.Services.AddDashboards(configure);
		builder.Services.TryAddScoped<IDashboardPrincipalProvider, ClaimsDashboardPrincipalProvider>();
		builder.Services.AddDashboardCatalog();
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, DashboardStoreCheck>());

		return builder;
	}
}
