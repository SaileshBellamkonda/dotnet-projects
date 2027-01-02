// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Http;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.Dashboards.Ui;

/// <summary>Registers the dashboard catalog of a browser.</summary>
public static partial class DashboardsBrowserCatalogServiceCollectionExtensions
{
	private const string CLIENT_NAME = "GoldBull.Dashboards";

	/// <summary>Adds the catalog that calls the dashboard endpoints of the application's own host.</summary>
	/// <param name="services">The services of the browser application.</param>
	/// <returns><paramref name="services"/>.</returns>
	/// <remarks>Call it beside <c>AddDashboardsUi</c> in a WebAssembly project; its host maps the endpoints.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddDashboardsBrowserCatalog(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.AddHttpClient(CLIENT_NAME).UseCredentialSafeLogging();
		services.TryAddScoped<IDashboardCatalog>(static provider =>
		{
			HttpClient client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(CLIENT_NAME);
			client.BaseAddress = new Uri(provider.GetRequiredService<NavigationManager>().BaseUri);

			return new HttpDashboardCatalog(client);
		});

		return services;
	}
}
