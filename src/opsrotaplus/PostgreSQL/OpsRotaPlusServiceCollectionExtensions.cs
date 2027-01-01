// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Provides extension methods for <see cref="IServiceCollection"/> to register OpsRotaPlus infrastructure services.
/// </summary>
/// <remarks>
/// Enables registration of PostgreSQL-backed data operations for OpsRotaPlus using keyed data sources. Supports method chaining for fluent configuration.
/// </remarks>
public static class OpsRotaPlusPostgreSQLServiceCollectionExtensions
{
	/// <summary>
	/// Registers infrastructure services required for OpsRotaPlus PostgreSQL data operations.
	/// Enables dependency injection of <see cref="IOpsRotaPlusDataOperations"/>, <see cref="IOpsRotaPlusAlertStore"/>, <see cref="IOpsRotaPlusSlaStore"/>,
	/// <see cref="IOpsRotaPlusAlertIntakeStore"/>, <see cref="IOpsRotaPlusAlertQueries"/>, <see cref="IOpsRotaPlusAcknowledgeTokenStore"/>,
	/// <see cref="IOpsRotaPlusOverrideStore"/> and <see cref="IOpsRotaPlusCalendarFeedStore"/> using a keyed PostgreSQL data source.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to add the services to. Must not be null.</param>
	/// <param name="serviceKey">
	/// Optional service key for keyed service registration. When provided, the contracts named above are registered as keyed
	/// singletons accessible by this key.
	/// </param>
	/// <param name="npgsqlDataSourceServiceKey">
	/// Optional service key for resolving a keyed <see cref="NpgsqlDataSource"/> from the DI container.
	/// If <see langword="null"/> or whitespace, the default <see cref="NpgsqlDataSource"/> is resolved from DI.
	/// A plain data source is enough: it needs no type-mapping opt-in.
	/// </param>
	/// <param name="configure">
	/// Sets the <see cref="OpsRotaPlusPostgreSqlOptions"/> of this registration, or <see langword="null"/> for the defaults. A keyed
	/// registration has options of its own, named by <paramref name="serviceKey"/>.
	/// </param>
	/// <returns>
	/// The <see cref="IServiceCollection"/> for method chaining after registering OpsRotaPlus infrastructure services.
	/// </returns>
	/// <remarks>
	/// This method registers the contracts named above as singletons, resolving dependencies from the DI container using the provided service key.
	/// <para>
	/// The <see cref="NpgsqlDataSource"/> the method resolves can be a plain one: the escalation action, notification type and automation
	/// tool columns are text, read and written as the label strings, and the JSONB columns map to <see cref="JsonNode"/>, which Npgsql
	/// reads and writes without <c>EnableDynamicJson</c>.
	/// </para>
	/// <para>
	/// Also registers a check that runs when the host starts, once per data source: a <c>opsrotaplus</c> schema older than the rota store
	/// needs fails the start with an <see cref="InvalidOperationException"/>. A database that cannot be asked, for example one that
	/// is unreachable or a role without the grant, only logs a warning. A process without a generic host is not checked.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// services.AddOpsRotaPlusPostgreSQL(&quot;OpsRotaPlusDb&quot;);
	/// // IOpsRotaPlusDataOperations will be available for DI using the specified PostgreSQL data source.
	/// </code>
	/// </example>
	/// <seealso cref="IOpsRotaPlusDataOperations"/>
	/// <seealso cref="IServiceCollection"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection">Dependency Injection in .NET</seealso>
	public static IServiceCollection AddOpsRotaPlusPostgreSQL(this IServiceCollection serviceDescriptors,
		string? serviceKey = null,
		string? npgsqlDataSourceServiceKey = null,
		Action<OpsRotaPlusPostgreSqlOptions>? configure = null)
	{
		string optionsName = string.IsNullOrWhiteSpace(serviceKey) ? Options.DefaultName : serviceKey;
		OptionsBuilder<OpsRotaPlusPostgreSqlOptions> options = serviceDescriptors.AddOptions<OpsRotaPlusPostgreSqlOptions>(optionsName)
			.Validate(static value => value.MaxActiveRows >= 1, $"{nameof(OpsRotaPlusPostgreSqlOptions)}.{nameof(OpsRotaPlusPostgreSqlOptions.MaxActiveRows)} must be at least 1.")
			.ValidateOnStart();
		if (configure is not null)
		{
			_ = options.Configure(configure);
		}

		// A null key is the unkeyed registration.
		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string? dataSourceKey = string.IsNullOrWhiteSpace(npgsqlDataSourceServiceKey) ? null : npgsqlDataSourceServiceKey;
		serviceDescriptors.TryAddKeyedSingleton<IOpsRotaPlusDataOperations>(key, (provider, _) => new OpsRotaPlusDataOperations(
			provider.GetRequiredKeyedService<NpgsqlDataSource>(dataSourceKey),
			provider.GetService<ILogger<OpsRotaPlusDataOperations>>(),
			provider.GetRequiredService<IOptionsMonitor<OpsRotaPlusPostgreSqlOptions>>().Get(optionsName)));
		serviceDescriptors.TryAddKeyedSingleton<IOpsRotaPlusAlertStore>(key, (provider, _) => new OpsRotaPlusAlertStore(
			provider.GetRequiredKeyedService<NpgsqlDataSource>(dataSourceKey),
			provider.GetService<ILogger<OpsRotaPlusAlertStore>>()));
		// The intake and query contracts are the same store; a host that replaces one replaces only that one.
		serviceDescriptors.TryAddKeyedSingleton<IOpsRotaPlusAlertIntakeStore>(key, (provider, _) => new OpsRotaPlusAlertStore(
			provider.GetRequiredKeyedService<NpgsqlDataSource>(dataSourceKey),
			provider.GetService<ILogger<OpsRotaPlusAlertStore>>()));
		serviceDescriptors.TryAddKeyedSingleton<IOpsRotaPlusAlertQueries>(key, (provider, _) => new OpsRotaPlusAlertStore(
			provider.GetRequiredKeyedService<NpgsqlDataSource>(dataSourceKey),
			provider.GetService<ILogger<OpsRotaPlusAlertStore>>()));
		serviceDescriptors.TryAddKeyedSingleton<IOpsRotaPlusAcknowledgeTokenStore>(key, (provider, _) => new OpsRotaPlusAcknowledgeTokenStore(
			provider.GetRequiredKeyedService<NpgsqlDataSource>(dataSourceKey),
			provider.GetService<ILogger<OpsRotaPlusAcknowledgeTokenStore>>()));
		serviceDescriptors.TryAddKeyedSingleton<IOpsRotaPlusSlaStore>(key, (provider, _) => new OpsRotaPlusSlaStore(
			provider.GetRequiredKeyedService<NpgsqlDataSource>(dataSourceKey),
			provider.GetService<ILogger<OpsRotaPlusSlaStore>>()));
		serviceDescriptors.TryAddKeyedSingleton<IOpsRotaPlusOverrideStore>(key, (provider, _) => new OpsRotaPlusOverrideStore(
			provider.GetRequiredKeyedService<NpgsqlDataSource>(dataSourceKey),
			provider.GetService<ILogger<OpsRotaPlusOverrideStore>>()));
		serviceDescriptors.TryAddKeyedSingleton<IOpsRotaPlusCalendarFeedStore>(key, (provider, _) => new OpsRotaPlusCalendarFeedStore(
			provider.GetRequiredKeyedService<NpgsqlDataSource>(dataSourceKey),
			provider.GetService<ILogger<OpsRotaPlusCalendarFeedStore>>()));

		SchemaVersionCheck.Register(serviceDescriptors, npgsqlDataSourceServiceKey);

		// Return the service collection for method chaining
		return serviceDescriptors;
	}
}
