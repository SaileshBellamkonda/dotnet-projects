// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Provides extension methods for registering the PostgreSQL <see cref="IWorkflowApiKeyStore"/> implementation in
/// the dependency injection container.
/// </summary>
/// <remarks>
/// Registered once per deployment, never keyed per hub — <see cref="PostgreSqlApiKeyStore"/> takes the hub name as
/// a call parameter, unlike <see cref="WorkflowStorePostgreSQLServiceCollectionExtensions.AddPostgreSqlWorkflowStore"/>,
/// which binds one store instance to one hub. Opt-in: a deployment that never calls this registers nothing for
/// <see cref="IWorkflowApiKeyStore"/>, and <c>ApiKeyAuthenticationHandler</c> falls back to its static-key-only path.
/// </remarks>
/// <example>
/// <code>
/// services.AddNpgsqlDataSource(connectionString);
/// services.AddPostgreSqlApiKeyStore(options => configuration.GetSection("ApiKeyStore").Bind(options));
/// </code>
/// </example>
/// <seealso cref="IServiceCollection"/>
/// <seealso cref="IWorkflowApiKeyStore"/>
public static class WorkflowApiKeyStorePostgreSQLServiceCollectionExtensions
{
	/// <summary>
	/// Registers the PostgreSQL <see cref="IWorkflowApiKeyStore"/> implementation in the dependency injection container.
	/// </summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to add services to.</param>
	/// <param name="configureOptions">
	/// Configures the peppers keys are stored and verified under. <see cref="PostgreSqlApiKeyStoreOptions.Pepper"/> is required.
	/// </param>
	/// <param name="npgsqlDataSourceServiceKey">
	/// Optional service key for resolving a keyed <see cref="NpgsqlDataSource"/> from the DI container. If
	/// <see langword="null"/> or whitespace, resolves the default <see cref="NpgsqlDataSource"/>.
	/// </param>
	/// <returns>The <see cref="IServiceCollection"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="configureOptions"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Prerequisite: an <see cref="NpgsqlDataSource"/> must already be registered in the DI container (either as
	/// default or keyed), and the target database must already have the workflow scripts applied.
	/// <para>
	/// The options are validated when the host starts: a missing or short pepper, and a platform without HMAC-SHA3-256 (the
	/// store runs on Linux with OpenSSL 1.1.1 or later and on Windows build 25324 or later), fail the start with an
	/// <see cref="OptionsValidationException"/>.
	/// </para>
	/// <para>
	/// Creating and validating a key sends the database an HMAC of the key, never the key.
	/// </para>
	/// <para>
	/// Also registers a check that runs when the host starts, once per data source: a <c>workflow</c> schema older than the store
	/// needs fails the start with a <see cref="WorkflowStoreConfigurationException"/>, while a database that cannot be asked only
	/// logs a warning. A process without a generic host is not checked.
	/// </para>
	/// </remarks>
	/// <seealso cref="IWorkflowApiKeyStore"/>
	/// <seealso cref="PostgreSqlApiKeyStore"/>
	/// <seealso cref="NpgsqlDataSource"/>
	public static IServiceCollection AddPostgreSqlApiKeyStore(
		this IServiceCollection services,
		Action<PostgreSqlApiKeyStoreOptions> configureOptions,
		string? npgsqlDataSourceServiceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configureOptions);

		bool alreadyRegistered = services.Any(static descriptor =>
			descriptor.ServiceType == typeof(IValidateOptions<PostgreSqlApiKeyStoreOptions>) && descriptor.ImplementationType == typeof(PostgreSqlApiKeyStoreOptionsValidator));

		OptionsBuilder<PostgreSqlApiKeyStoreOptions> builder = services.AddOptions<PostgreSqlApiKeyStoreOptions>().Configure(configureOptions);
		if (!alreadyRegistered)
		{
			builder.ValidateOnStart();
		}

		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<PostgreSqlApiKeyStoreOptions>, PostgreSqlApiKeyStoreOptionsValidator>());

		if (string.IsNullOrWhiteSpace(npgsqlDataSourceServiceKey))
		{
			services.TryAddSingleton<IWorkflowApiKeyStore>(sp => new PostgreSqlApiKeyStore(
				sp.GetRequiredService<NpgsqlDataSource>(),
				sp.GetRequiredService<IOptions<PostgreSqlApiKeyStoreOptions>>().Value));
		}
		else
		{
			services.TryAddSingleton<IWorkflowApiKeyStore>(sp => new PostgreSqlApiKeyStore(
				sp.GetRequiredKeyedService<NpgsqlDataSource>(npgsqlDataSourceServiceKey),
				sp.GetRequiredService<IOptions<PostgreSqlApiKeyStoreOptions>>().Value));
		}

		SchemaVersionCheck.Register(services, npgsqlDataSourceServiceKey);

		return services;
	}
}
