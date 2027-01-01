// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Dashboards.PostgreSQL.Internal;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Dashboards.PostgreSQL;

/// <summary>Registers the PostgreSQL dashboard store.</summary>
public static partial class DashboardPostgreSqlServiceCollectionExtensions
{
	/// <summary>Keeps dashboards in PostgreSQL, in place of any other <see cref="IDashboardStore"/>.</summary>
	/// <param name="services">The services to add to.</param>
	/// <param name="configureOptions">Sets the tenant and how much history is kept.</param>
	/// <param name="npgsqlDataSourceServiceKey">The key of the registered data source, or <see langword="null"/> for the one without a key.</param>
	/// <returns>The same services for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="configureOptions"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the tenant is not 1 to 128 characters or the number of kept revisions not 1 to 1000.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the store was registered before with other settings.</exception>
	/// <remarks>
	/// The database holds the <c>core</c> and <c>dashboards</c> schemas of the scripts in the package. The host does not start when
	/// the database cannot be reached, its dashboards schema is older than the store needs, or another <see cref="IDashboardStore"/>
	/// was registered afterwards.
	/// </remarks>
	public static IServiceCollection AddPostgreSqlDashboardStore(
		this IServiceCollection services,
		Action<PostgreSqlDashboardStoreOptions> configureOptions,
		string? npgsqlDataSourceServiceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configureOptions);

		PostgreSqlDashboardStoreOptions requested = new();
		configureOptions(requested);
		ArgumentException.ThrowIfNullOrWhiteSpace(requested.Tenant, nameof(configureOptions));
		if (requested.Tenant.Length > 128)
		{
			throw new ArgumentException("The tenant is longer than 128 characters.", nameof(configureOptions));
		}

		if (requested.KeptRevisions is < 1 or > 1000)
		{
			throw new ArgumentException("The number of kept revisions is from 1 to 1000.", nameof(configureOptions));
		}

		DashboardStoreRegistration registration = new(
			requested.Tenant, requested.KeptRevisions, string.IsNullOrWhiteSpace(npgsqlDataSourceServiceKey) ? null : npgsqlDataSourceServiceKey);

		ServiceDescriptor? earlier = services.FirstOrDefault(static descriptor => descriptor.ServiceType == typeof(DashboardStoreRegistration));
		if (earlier is null)
		{
			_ = services.AddSingleton(registration);
		}
		else if (!registration.Equals(earlier.ImplementationInstance))
		{
			throw new InvalidOperationException("The PostgreSQL dashboard store is already registered with other settings. A host has one dashboard store.");
		}

		_ = services.RemoveAll<IDashboardStore>();
		_ = services.AddSingleton<IDashboardStore>(static provider =>
		{
			DashboardStoreRegistration settings = provider.GetRequiredService<DashboardStoreRegistration>();
			NpgsqlDataSource dataSource = settings.DataSourceServiceKey is null
				? provider.GetRequiredService<NpgsqlDataSource>()
				: provider.GetRequiredKeyedService<NpgsqlDataSource>(settings.DataSourceServiceKey);

			return new PostgreSqlDashboardStore(dataSource, settings);
		});
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, DashboardStoreStartCheck>());
		return services;
	}
}
