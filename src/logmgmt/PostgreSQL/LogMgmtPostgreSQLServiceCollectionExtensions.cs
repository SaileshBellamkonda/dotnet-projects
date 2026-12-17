// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// Provides extension methods for registering LogMgmt PostgreSQL infrastructure services in the dependency injection container.
/// </summary>
/// <remarks>
/// <para>
/// Provides extension methods to register PostgreSQL-based repositories for the log management system.
/// This enables pluggable infrastructure implementation through dependency injection.
/// </para>
/// <para>
/// <b>Registered Services:</b>
/// <list type="bullet">
/// <item><see cref="ILogRepository"/> → <see cref="LogRepository"/></item>
/// </list>
/// </para>
/// <para>
/// All services are registered as singletons for optimal performance and resource management.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddLogManagementPostgreSqlInfrastructure();
/// </code>
/// </example>
/// <seealso cref="IServiceCollection"/>
/// <seealso cref="NpgsqlDataSource"/>
public static class LogMgmtPostgreSQLServiceCollectionExtensions
{
	/// <summary>
	/// Registers LogMgmt PostgreSQL infrastructure services in the dependency injection container.
	/// </summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to add services to.</param>
	/// <param name="serviceKey">
	/// Optional service key for keyed service registration, enabling multiple log repository configurations
	/// in the same application. If <see langword="null"/> or whitespace, the repository is registered as a
	/// standard (non-keyed) singleton.
	/// </param>
	/// <param name="npgsqlDataSourceServiceKey">
	/// Optional service key for resolving a keyed <see cref="NpgsqlDataSource"/> from the DI container.
	/// If <see langword="null"/> or whitespace, the repository is registered to resolve the default
	/// <see cref="NpgsqlDataSource"/> from DI.
	/// </param>
	/// <returns>The <see cref="IServiceCollection"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Registers the following services as singletons:
	/// <list type="bullet">
	/// <item><see cref="ILogRepository"/> implemented by <see cref="LogRepository"/></item>
	/// </list>
	/// </para>
	/// <para>
	/// <b>Service Registration Modes:</b>
	/// <list type="bullet">
	/// <item><b>Non-Keyed (Default):</b> When both <paramref name="serviceKey"/> and <paramref name="npgsqlDataSourceServiceKey"/> are <see langword="null"/> or whitespace,
	/// the repository is registered as a standard singleton resolving the default <see cref="NpgsqlDataSource"/> from DI.</item>
	/// <item><b>Keyed Repository, Keyed DataSource:</b> When both keys are provided, registers <see cref="ILogRepository"/> as a keyed singleton
	/// resolving the specified keyed <see cref="NpgsqlDataSource"/>.</item>
	/// <item><b>Non-Keyed Repository, Keyed DataSource:</b> When only <paramref name="npgsqlDataSourceServiceKey"/> is provided,
	/// registers a standard singleton resolving the keyed <see cref="NpgsqlDataSource"/>.</item>
	/// <item><b>Keyed Repository, Default DataSource:</b> When only <paramref name="serviceKey"/> is provided,
	/// registers a keyed singleton using the default <see cref="NpgsqlDataSource"/>.</item>
	/// </list>
	/// </para>
	/// <para>
	/// <b>Prerequisites:</b>
	/// <list type="bullet">
	/// <item>An <see cref="NpgsqlDataSource"/> must be registered in the DI container (either as default or keyed service).</item>
	/// <item>The data source must be configured with proper connection settings for the LogMgmt database.</item>
	/// </list>
	/// </para>
	/// <para>
	/// <b>Usage:</b> Call this method during application startup after registering <see cref="NpgsqlDataSource"/>.
	/// For keyed scenarios, ensure the data source is registered with the same service key.
	/// </para>
	/// <para>
	/// Also registers a check that runs when the host starts, once per data source: a <c>logging</c> schema older than the log store
	/// needs fails the start with an <see cref="InvalidOperationException"/>. A database that cannot be asked, for example one that
	/// is unreachable or a role without the grant, only logs a warning. A process without a generic host is not checked.
	/// </para>
	/// </remarks>
	/// <example>
	/// <para><b>Non-Keyed Registration:</b></para>
	/// <code>
	/// // Register default NpgsqlDataSource
	/// builder.Services.AddNpgsqlDataSource(connectionString);
	///
	/// // Register log repository
	/// builder.Services.AddLogManagementPostgreSqlInfrastructure();
	/// </code>
	/// <para><b>Keyed Registration (Multi-Tenant):</b></para>
	/// <code>
	/// // Register keyed NpgsqlDataSource
	/// builder.Services.AddNpgsqlDataSource(connectionString, serviceKey: "tenant1");
	///
	/// // Register log repository with keyed data source
	/// builder.Services.AddLogManagementPostgreSqlInfrastructure(npgsqlDataSourceServiceKey: "tenant1");
	/// </code>
	/// </example>
	/// <seealso cref="ILogRepository"/>
	/// <seealso cref="LogRepository"/>
	/// <seealso cref="NpgsqlDataSource"/>
	public static IServiceCollection AddLogManagementPostgreSqlInfrastructure(
		this IServiceCollection services,
		string? serviceKey = null,
		string? npgsqlDataSourceServiceKey = null)
	{
		if (!string.IsNullOrWhiteSpace(serviceKey)
			&& !string.IsNullOrWhiteSpace(npgsqlDataSourceServiceKey))
		{
			services.TryAddKeyedSingleton<ILogRepository>(serviceKey, (sp, _) =>
			{
				NpgsqlDataSource dataSource = sp.GetRequiredKeyedService<NpgsqlDataSource>(npgsqlDataSourceServiceKey);
				ILogger<LogRepository> logger = sp.GetRequiredService<ILogger<LogRepository>>();
				return new LogRepository(dataSource, logger);
			});
		}
		else if (string.IsNullOrWhiteSpace(serviceKey)
			&& !string.IsNullOrWhiteSpace(npgsqlDataSourceServiceKey))
		{
			services.TryAddSingleton<ILogRepository>(sp =>
			{
				NpgsqlDataSource dataSource = sp.GetRequiredKeyedService<NpgsqlDataSource>(npgsqlDataSourceServiceKey);
				ILogger<LogRepository> logger = sp.GetRequiredService<ILogger<LogRepository>>();
				return new LogRepository(dataSource, logger);
			});
		}
		else if (!string.IsNullOrWhiteSpace(serviceKey)
			&& string.IsNullOrWhiteSpace(npgsqlDataSourceServiceKey))
		{
			services.TryAddKeyedSingleton<ILogRepository, LogRepository>(serviceKey);
		}
		else
		{
			services.TryAddSingleton<ILogRepository, LogRepository>();
		}

		SchemaVersionCheck.Register(services, npgsqlDataSourceServiceKey);

		return services;
	}
}
