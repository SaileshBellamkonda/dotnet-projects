// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Provides extension methods for registering the PostgreSQL workflow store in the dependency injection
/// container.
/// </summary>
/// <remarks>
/// <para>
/// Registers <see cref="PostgreSqlWorkflowStore"/> as a singleton and maps <see cref="IWorkflowStore"/> to resolve
/// that same instance. One object satisfies <see cref="IWorkflowStore"/>, <see cref="IWorkAvailableSignal"/>,
/// <see cref="IWorkflowStoreMaintenance"/>, <see cref="IWorkflowEntityStore"/>, <see cref="IWorkflowInsightsStore"/>,
/// <see cref="IWorkflowApprovalStore"/>, <see cref="IWorkflowStepQueueStore"/>, <see cref="IWorkflowLogStore"/>,
/// <see cref="IWorkflowWorkerRegistry"/> and <see cref="IWorkflowChangeFeed"/> at once, so a caller holding the store
/// discovers the optional capabilities by pattern-matching it
/// (<c>store is IWorkAvailableSignal</c>) rather than by resolving a second
/// service — exactly as <see cref="IWorkAvailableSignal"/>'s own remarks describe.
/// </para>
/// <para>
/// One store instance is bound to exactly one hub (<see cref="PostgreSqlWorkflowStoreOptions.HubName"/>).
/// Multi-tenancy — more than one hub in the same process — is achieved by calling this method more than
/// once with distinct <c>serviceKey</c> values, not by a per-call task hub parameter.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddPostgreSqlWorkflowStore(options => options.HubName = "my-task-hub");
/// </code>
/// </example>
/// <seealso cref="IServiceCollection"/>
/// <seealso cref="IWorkflowStore"/>
public static class WorkflowStorePostgreSQLServiceCollectionExtensions
{
	/// <summary>The two work-available listeners and the change feed's, and one more for a reconnect that overlaps.</summary>
	private const int LISTENER_POOL_SIZE = 4;

	/// <summary>A maintenance round runs one statement at a time; the second place is for a connection that is being replaced.</summary>
	private const int MAINTENANCE_POOL_SIZE = 2;

	/// <summary>
	/// Registers the PostgreSQL <see cref="IWorkflowStore"/> implementation in the dependency injection container.
	/// </summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to add services to.</param>
	/// <param name="configureOptions">Configures the store's options — <see cref="PostgreSqlWorkflowStoreOptions.HubName"/> is required.</param>
	/// <param name="serviceKey">
	/// Optional service key for keyed registration, enabling more than one task hub's store in the same process.
	/// If <see langword="null"/> or whitespace, the store is registered as a standard (non-keyed) singleton.
	/// </param>
	/// <param name="npgsqlDataSourceServiceKey">
	/// Optional service key for resolving a keyed <see cref="NpgsqlDataSource"/> from the DI container. If
	/// <see langword="null"/> or whitespace, the store resolves the default <see cref="NpgsqlDataSource"/>.
	/// </param>
	/// <returns>The <see cref="IServiceCollection"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="configureOptions"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Prerequisite: an <see cref="NpgsqlDataSource"/> must already be registered in the DI container (either as
	/// default or keyed), and the target database must already have the workflow scripts applied.
	/// </para>
	/// <para>
	/// The options are checked when the store is resolved: a value <see cref="PostgreSqlWorkflowStoreOptions"/> documents as
	/// refused throws an <see cref="InvalidOperationException"/> that names the property.
	/// </para>
	/// <para>
	/// Also registers a check that runs when the host starts, once per data source: a <c>workflow</c> schema older than the store
	/// needs fails the start with a <see cref="WorkflowStoreConfigurationException"/>. A database that cannot be asked, for example one
	/// that is unreachable or a role without the grant, only logs a warning. A process without a generic host is not checked.
	/// </para>
	/// </remarks>
	/// <example>
	/// <para><b>Non-Keyed Registration:</b></para>
	/// <code>
	/// builder.Services.AddNpgsqlDataSource(connectionString);
	/// builder.Services.AddPostgreSqlWorkflowStore(options => options.HubName = "default");
	/// </code>
	/// <para><b>Keyed Registration (Multiple Hubs):</b></para>
	/// <code>
	/// builder.Services.AddNpgsqlDataSource(connectionString, serviceKey: "tenant1");
	/// builder.Services.AddPostgreSqlWorkflowStore(
	///     options => options.HubName = "tenant1-hub",
	///     serviceKey: "tenant1",
	///     npgsqlDataSourceServiceKey: "tenant1");
	/// </code>
	/// </example>
	/// <seealso cref="IWorkflowStore"/>
	/// <seealso cref="PostgreSqlWorkflowStore"/>
	/// <seealso cref="NpgsqlDataSource"/>
	public static IServiceCollection AddPostgreSqlWorkflowStore(
		this IServiceCollection services,
		Action<PostgreSqlWorkflowStoreOptions> configureOptions,
		string? serviceKey = null,
		string? npgsqlDataSourceServiceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configureOptions);

		if (string.IsNullOrWhiteSpace(serviceKey))
		{
			services.Configure(configureOptions);
		}
		else
		{
			services.Configure(serviceKey, configureOptions);
		}

		if (!string.IsNullOrWhiteSpace(serviceKey) && !string.IsNullOrWhiteSpace(npgsqlDataSourceServiceKey))
		{
			services.TryAddKeyedSingleton(serviceKey, (sp, key) => CreateStore(sp, sp.GetRequiredKeyedService<NpgsqlDataSource>(npgsqlDataSourceServiceKey), sp.GetRequiredService<IOptionsMonitor<PostgreSqlWorkflowStoreOptions>>().Get((string)key!), serviceKey));
			services.TryAddKeyedSingleton<IWorkflowStore>(serviceKey, (sp, key) => sp.GetRequiredKeyedService<PostgreSqlWorkflowStore>(key));
		}
		else if (string.IsNullOrWhiteSpace(serviceKey) && !string.IsNullOrWhiteSpace(npgsqlDataSourceServiceKey))
		{
			services.TryAddSingleton(sp => CreateStore(sp, sp.GetRequiredKeyedService<NpgsqlDataSource>(npgsqlDataSourceServiceKey), sp.GetRequiredService<IOptions<PostgreSqlWorkflowStoreOptions>>().Value, serviceKey: null));
			services.TryAddSingleton<IWorkflowStore>(sp => sp.GetRequiredService<PostgreSqlWorkflowStore>());
		}
		else if (!string.IsNullOrWhiteSpace(serviceKey) && string.IsNullOrWhiteSpace(npgsqlDataSourceServiceKey))
		{
			services.TryAddKeyedSingleton(serviceKey, (sp, key) => CreateStore(sp, sp.GetRequiredService<NpgsqlDataSource>(), sp.GetRequiredService<IOptionsMonitor<PostgreSqlWorkflowStoreOptions>>().Get((string)key!), serviceKey));
			services.TryAddKeyedSingleton<IWorkflowStore>(serviceKey, (sp, key) => sp.GetRequiredKeyedService<PostgreSqlWorkflowStore>(key));
		}
		else
		{
			services.TryAddSingleton(sp => CreateStore(sp, sp.GetRequiredService<NpgsqlDataSource>(), sp.GetRequiredService<IOptions<PostgreSqlWorkflowStoreOptions>>().Value, serviceKey: null));
			services.TryAddSingleton<IWorkflowStore>(sp => sp.GetRequiredService<PostgreSqlWorkflowStore>());
		}

		SchemaVersionCheck.Register(services, npgsqlDataSourceServiceKey);

		return services;
	}

	/// <summary>
	/// Registers a data source of its own for the <c>LISTEN</c> connections of one store, with a pool that holds them
	/// and one more.
	/// </summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to add services to.</param>
	/// <param name="connectionString">The connection string of the store's database. Its pool size settings are replaced.</param>
	/// <param name="serviceKey">The <c>serviceKey</c> the store is registered with, or <see langword="null"/> for the store registered without one.</param>
	/// <param name="configureDataSource">Optional further configuration of the data source, such as what the store's own data source is configured with.</param>
	/// <returns>The <see cref="IServiceCollection"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="connectionString"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="connectionString"/> is empty or white space.</exception>
	/// <remarks>
	/// <para>
	/// Without it the store opens those connections from its own data source, where each of them takes a place in the
	/// pool for as long as it listens. The order of this call and of
	/// <see cref="AddPostgreSqlWorkflowStore"/> does not matter.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// builder.Services.AddNpgsqlDataSource(connectionString);
	/// builder.Services.AddPostgreSqlWorkflowStore(options => options.HubName = "default");
	/// builder.Services.AddPostgreSqlWorkflowListenerDataSource(connectionString);
	/// </code>
	/// </example>
	public static IServiceCollection AddPostgreSqlWorkflowListenerDataSource(
		this IServiceCollection services,
		string connectionString,
		string? serviceKey = null,
		Action<NpgsqlDataSourceBuilder>? configureDataSource = null)
		=> AddStoreDataSource(services, StoreDataSourceKey.LISTENER, LISTENER_POOL_SIZE, connectionString, serviceKey, configureDataSource);

	/// <summary>
	/// Registers a data source for the partition maintenance of one store: the statements that detach and drop expired
	/// partitions run on it.
	/// </summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to add services to.</param>
	/// <param name="connectionString">
	/// The connection string of the store's database, with the user of a role that is a member of <c>goldbull_owner</c>.
	/// Its pool size settings are replaced.
	/// </param>
	/// <param name="serviceKey">The <c>serviceKey</c> the store is registered with, or <see langword="null"/> for the store registered without one.</param>
	/// <param name="configureDataSource">Optional further configuration of the data source, such as what the store's own data source is configured with.</param>
	/// <returns>The <see cref="IServiceCollection"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="connectionString"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="connectionString"/> is empty or white space.</exception>
	/// <remarks>
	/// <para>
	/// Without it the statements run on the store's own data source, which then has to connect as a member of
	/// <c>goldbull_owner</c> itself. The order of this call and of <see cref="AddPostgreSqlWorkflowStore"/> does not matter.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// builder.Services.AddNpgsqlDataSource(applicationConnectionString);
	/// builder.Services.AddPostgreSqlWorkflowStore(options => options.HubName = "default");
	/// builder.Services.AddPostgreSqlWorkflowMaintenanceDataSource(maintenanceConnectionString);
	/// </code>
	/// </example>
	public static IServiceCollection AddPostgreSqlWorkflowMaintenanceDataSource(
		this IServiceCollection services,
		string connectionString,
		string? serviceKey = null,
		Action<NpgsqlDataSourceBuilder>? configureDataSource = null)
		=> AddStoreDataSource(services, StoreDataSourceKey.MAINTENANCE, MAINTENANCE_POOL_SIZE, connectionString, serviceKey, configureDataSource);

	/// <summary>Registers one of the data sources a store takes beside its main one.</summary>
	private static IServiceCollection AddStoreDataSource(
		IServiceCollection services,
		string purpose,
		int maxPoolSize,
		string connectionString,
		string? serviceKey,
		Action<NpgsqlDataSourceBuilder>? configureDataSource)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

		services.TryAddKeyedSingleton(new StoreDataSourceKey(purpose, string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey), (serviceProvider, _) =>
		{
			NpgsqlDataSourceBuilder builder = new(connectionString);
			builder.UseLoggerFactory(serviceProvider.GetService<ILoggerFactory>());
			configureDataSource?.Invoke(builder);

			// After the caller's settings: a pool sized for the commands of an application is not what this one is for.
			builder.ConnectionStringBuilder.MinPoolSize = 0;
			builder.ConnectionStringBuilder.MaxPoolSize = maxPoolSize;
			return builder.Build();
		});

		return services;
	}

	/// <summary>
	/// Constructs a <see cref="PostgreSqlWorkflowStore"/> from its resolved dependencies.
	/// </summary>
	/// <param name="serviceProvider">The service provider, used to resolve the logger.</param>
	/// <param name="dataSource">The resolved <see cref="NpgsqlDataSource"/>.</param>
	/// <param name="options">The resolved options.</param>
	/// <param name="serviceKey">The key the store is registered with, or <see langword="null"/>.</param>
	/// <returns>The constructed store.</returns>
	private static PostgreSqlWorkflowStore CreateStore(IServiceProvider serviceProvider, NpgsqlDataSource dataSource, PostgreSqlWorkflowStoreOptions options, string? serviceKey)
	{
		ThrowIfInvalid(options);

		return new(dataSource, Options.Create(options), serviceProvider.GetRequiredService<ILogger<PostgreSqlWorkflowStore>>(), serviceProvider.GetService<IMeterFactory>())
		{
			ListenerDataSource = serviceProvider.GetKeyedService<NpgsqlDataSource>(
				new StoreDataSourceKey(StoreDataSourceKey.LISTENER, string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey)),
			MaintenanceDataSource = serviceProvider.GetKeyedService<NpgsqlDataSource>(
				new StoreDataSourceKey(StoreDataSourceKey.MAINTENANCE, string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey)),
		};
	}

	/// <summary>Refuses options the store cannot run with, before it is built.</summary>
	/// <param name="options">The configured options.</param>
	/// <exception cref="InvalidOperationException">An option holds a value its documentation refuses; the message names the property.</exception>
	private static void ThrowIfInvalid(PostgreSqlWorkflowStoreOptions options)
	{
		Require(!string.IsNullOrWhiteSpace(options.HubName), nameof(options.HubName), "must not be empty");
		Require(options.LeaseDuration > TimeSpan.Zero, nameof(options.LeaseDuration), "must be strictly positive");
		Require(options.PartitionMonthsBack >= 0, nameof(options.PartitionMonthsBack), "must not be negative");
		Require(options.PartitionMonthsAhead >= 0, nameof(options.PartitionMonthsAhead), "must not be negative");
		Require(options.PartitionRetention > TimeSpan.Zero, nameof(options.PartitionRetention), "must be strictly positive");
		Require(options.WorkerRetention > TimeSpan.Zero, nameof(options.WorkerRetention), "must be strictly positive");
		Require(options.PartitionPurgeBatchSize > 0, nameof(options.PartitionPurgeBatchSize), "must be strictly positive");

		static void Require(bool holds, string property, string rule)
		{
			if (!holds)
			{
				throw new InvalidOperationException($"{nameof(PostgreSqlWorkflowStoreOptions)}.{property} {rule}.");
			}
		}
	}
}
