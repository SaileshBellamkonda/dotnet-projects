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
/// <item><see cref="ILogQueryRepository"/> and <see cref="ILogQueryAuditStore"/>, by <see cref="AddLogManagementPostgreSqlQuery"/></item>
/// <item><see cref="ILogRetentionStore"/>, by <see cref="AddLogManagementPostgreSqlRetention"/></item>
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
		// A null key is the unkeyed registration.
		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string? dataSourceKey = string.IsNullOrWhiteSpace(npgsqlDataSourceServiceKey) ? null : npgsqlDataSourceServiceKey;

		if (dataSourceKey is null)
		{
			// Registered by type, so that a host that validates its services on build sees the dependencies.
			services.TryAddKeyedSingleton<ILogRepository, LogRepository>(key);
		}
		else
		{
			services.TryAddKeyedSingleton<ILogRepository>(key, (sp, _) => new LogRepository(
				sp.GetRequiredKeyedService<NpgsqlDataSource>(dataSourceKey),
				sp.GetRequiredService<ILogger<LogRepository>>()));
		}

		SchemaVersionCheck.Register(services, npgsqlDataSourceServiceKey);

		return services;
	}

	/// <summary>
	/// Registers the PostgreSQL store that reads log entries, apart from the one that writes them.
	/// </summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to add services to.</param>
	/// <param name="serviceKey">The service key of the registration, or <see langword="null"/> or white space for an unkeyed one.</param>
	/// <param name="npgsqlDataSourceServiceKey">The service key of the <see cref="NpgsqlDataSource"/>, or <see langword="null"/> or white space for the default one.</param>
	/// <param name="statementTimeout">The longest a statement of a search may run, 30 seconds when <see langword="null"/>.</param>
	/// <returns>The <see cref="IServiceCollection"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="statementTimeout"/> is not from 1 millisecond to 1 day.</exception>
	/// <remarks>
	/// <para>
	/// Registers <see cref="ILogQueryRepository"/> and <see cref="ILogQueryAuditStore"/> as singletons. The host fails to
	/// start against a <c>logging</c> schema older than version 2; the writing registration still accepts version 1.
	/// </para>
	/// <para>
	/// The stores do no authorization or redaction. The database role needs <c>SELECT</c> on <c>logging.logs</c> and
	/// <c>INSERT</c> on <c>logging.query_audit</c>.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddLogManagementPostgreSqlQuery(
		this IServiceCollection services,
		string? serviceKey = null,
		string? npgsqlDataSourceServiceKey = null,
		TimeSpan? statementTimeout = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		TimeSpan timeout = statementTimeout ?? TimeSpan.FromSeconds(30);
		ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.FromMilliseconds(1), nameof(statementTimeout));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(timeout, TimeSpan.FromDays(1), nameof(statementTimeout));

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string? dataSourceKey = string.IsNullOrWhiteSpace(npgsqlDataSourceServiceKey) ? null : npgsqlDataSourceServiceKey;

		services.TryAddKeyedSingleton<ILogQueryRepository>(key, (sp, _) => new LogQueryRepository(
			sp.GetRequiredKeyedService<NpgsqlDataSource>(dataSourceKey),
			timeout));
		services.TryAddKeyedSingleton<ILogQueryAuditStore>(key, (sp, _) => new LogQueryAuditStore(
			sp.GetRequiredKeyedService<NpgsqlDataSource>(dataSourceKey)));

		SchemaVersionCheck.Register(services, dataSourceKey, SchemaVersionCheck.QUERY_VERSION, "log query store");

		return services;
	}

	/// <summary>Registers the PostgreSQL store of legal holds and monthly partitions. It removes no data.</summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to add services to.</param>
	/// <param name="serviceKey">The service key of the registration, or <see langword="null"/> or white space for an unkeyed one.</param>
	/// <param name="npgsqlDataSourceServiceKey">The service key of the <see cref="NpgsqlDataSource"/>, or <see langword="null"/> or white space for the default one.</param>
	/// <param name="holdLockTimeout">The longest a new hold waits for a running retention, 30 seconds when <see langword="null"/>.</param>
	/// <returns>The <see cref="IServiceCollection"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="holdLockTimeout"/> is not from 1 millisecond to 1 day.</exception>
	/// <remarks>
	/// <para>
	/// Registers <see cref="ILogRetentionStore"/> as a singleton. The host fails to start against a <c>logging</c> schema older
	/// than version 4.
	/// </para>
	/// <para>
	/// The store does no authorization. The database role needs <c>EXECUTE</c> on the functions it calls.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddLogManagementPostgreSqlRetention(
		this IServiceCollection services,
		string? serviceKey = null,
		string? npgsqlDataSourceServiceKey = null,
		TimeSpan? holdLockTimeout = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		TimeSpan timeout = holdLockTimeout ?? TimeSpan.FromSeconds(30);
		ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.FromMilliseconds(1), nameof(holdLockTimeout));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(timeout, TimeSpan.FromDays(1), nameof(holdLockTimeout));

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string? dataSourceKey = string.IsNullOrWhiteSpace(npgsqlDataSourceServiceKey) ? null : npgsqlDataSourceServiceKey;

		services.TryAddKeyedSingleton<ILogRetentionStore>(key, (sp, _) => new LogRetentionStore(
			sp.GetRequiredKeyedService<NpgsqlDataSource>(dataSourceKey),
			timeout));

		SchemaVersionCheck.Register(services, dataSourceKey, SchemaVersionCheck.RETENTION_VERSION, "log retention store");

		return services;
	}

	/// <summary>Registers the service that drops the months of stored logs that are older than the kept ones and not held.</summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to add services to.</param>
	/// <param name="npgsqlDataSourceServiceKey">The service key of the <see cref="NpgsqlDataSource"/> of the retention login.</param>
	/// <param name="configure">Sets the options. The service does nothing until <see cref="LogRetentionOptions.Enabled"/> is set.</param>
	/// <returns>The <see cref="IServiceCollection"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the key or the actor is empty or white space.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when an option is outside its range.</exception>
	/// <remarks>
	/// <para>
	/// The login must be a member of <c>goldbull_owner</c>, so it needs a data source of its own; do not give the
	/// application that login for anything else. The host fails to start against a <c>logging</c> schema older than version 4.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddLogManagementPostgreSqlRetentionService(
		this IServiceCollection services,
		string npgsqlDataSourceServiceKey,
		Action<LogRetentionOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentException.ThrowIfNullOrWhiteSpace(npgsqlDataSourceServiceKey);
		ArgumentNullException.ThrowIfNull(configure);

		LogRetentionOptions options = new();
		configure(options);

		ArgumentOutOfRangeException.ThrowIfLessThan(options.KeepMonths, 1, nameof(configure));
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.Interval, TimeSpan.Zero, nameof(configure));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.Interval, TimeSpan.FromDays(31), nameof(configure));
		ArgumentOutOfRangeException.ThrowIfLessThan(options.LockTimeout, TimeSpan.FromMilliseconds(1), nameof(configure));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.LockTimeout, TimeSpan.FromDays(1), nameof(configure));
		ArgumentException.ThrowIfNullOrWhiteSpace(options.Actor, nameof(configure));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.Actor.Length, 255, nameof(configure));

		services.AddSingleton<IHostedService>(sp =>
		{
			LogRetirementRecorder? recorder = sp.GetService<LogRetirementRecorder>();
			return options.RequireCheckpointBeforeDrop && recorder is null
				? throw new InvalidOperationException(
					$"{nameof(LogRetentionOptions.RequireCheckpointBeforeDrop)} needs AddLogManagementPostgreSqlCheckpoints in this host.")
				: new LogRetentionService(
					sp.GetRequiredKeyedService<NpgsqlDataSource>(npgsqlDataSourceServiceKey),
					options,
					sp.GetService<TimeProvider>() ?? TimeProvider.System,
					sp.GetRequiredService<ILogger<LogRetentionService>>(),
					recorder);
		});

		SchemaVersionCheck.Register(services, npgsqlDataSourceServiceKey, SchemaVersionCheck.RETENTION_VERSION, "log retention service");

		return services;
	}

	/// <summary>
	/// Registers the service that seals the entries into signed checkpoints, and lets the retention service record what
	/// was covered of a month before it drops it.
	/// </summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to add services to.</param>
	/// <param name="npgsqlDataSourceServiceKey">The service key of the <see cref="NpgsqlDataSource"/>, or <see langword="null"/> or white space for the default one.</param>
	/// <param name="configure">Sets the options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The <see cref="IServiceCollection"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when an option is outside its range.</exception>
	/// <remarks>
	/// <para>
	/// The host registers an <see cref="ILogCheckpointSigner"/> and, to keep copies outside the database, an
	/// <see cref="ILogCheckpointPublisher"/>. The host fails to start against a <c>logging</c> schema older than version 5.
	/// </para>
	/// <para>
	/// The login needs <c>SELECT</c> on <c>logging.logs</c> and <c>SELECT, INSERT</c> on <c>logging.checkpoints</c>.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddLogManagementPostgreSqlCheckpoints(
		this IServiceCollection services,
		string? npgsqlDataSourceServiceKey = null,
		Action<LogCheckpointOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		LogCheckpointOptions options = new();
		configure?.Invoke(options);
		ArgumentOutOfRangeException.ThrowIfLessThan(options.WindowLength, TimeSpan.FromMinutes(1), nameof(configure));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.WindowLength, TimeSpan.FromDays(1), nameof(configure));
		ArgumentOutOfRangeException.ThrowIfLessThan(options.GracePeriod, TimeSpan.Zero, nameof(configure));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.GracePeriod, TimeSpan.FromDays(1), nameof(configure));
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.Interval, TimeSpan.Zero, nameof(configure));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.Interval, TimeSpan.FromDays(1), nameof(configure));

		string? dataSourceKey = string.IsNullOrWhiteSpace(npgsqlDataSourceServiceKey) ? null : npgsqlDataSourceServiceKey;

		services.TryAddSingleton(sp => new LogRetirementRecorder(
			sp.GetRequiredService<ILogCheckpointSigner>(),
			sp.GetService<TimeProvider>() ?? TimeProvider.System));
		services.AddSingleton<IHostedService>(sp => new LogCheckpointService(
			sp.GetRequiredKeyedService<NpgsqlDataSource>(dataSourceKey),
			sp.GetRequiredService<ILogCheckpointSigner>(),
			sp.GetService<ILogCheckpointPublisher>(),
			options,
			sp.GetService<TimeProvider>() ?? TimeProvider.System,
			sp.GetRequiredService<ILogger<LogCheckpointService>>()));

		SchemaVersionCheck.Register(services, dataSourceKey, SchemaVersionCheck.CHECKPOINT_VERSION, "log checkpoint service");

		return services;
	}

	/// <summary>Registers the store that an export reads and records with.</summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to add services to.</param>
	/// <param name="npgsqlDataSourceServiceKey">The service key of the <see cref="NpgsqlDataSource"/>, or <see langword="null"/> or white space for the default one.</param>
	/// <returns>The <see cref="IServiceCollection"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>The host fails to start against a <c>logging</c> schema older than version 5.</para>
	/// <para>The login needs <c>SELECT</c> on <c>logging.logs</c> and <c>INSERT</c> on <c>logging.exports</c>.</para>
	/// </remarks>
	public static IServiceCollection AddLogManagementPostgreSqlExport(this IServiceCollection services, string? npgsqlDataSourceServiceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		string? dataSourceKey = string.IsNullOrWhiteSpace(npgsqlDataSourceServiceKey) ? null : npgsqlDataSourceServiceKey;
		services.TryAddSingleton<ILogExportStore>(sp => new LogExportStore(sp.GetRequiredKeyedService<NpgsqlDataSource>(dataSourceKey)));
		SchemaVersionCheck.Register(services, dataSourceKey, SchemaVersionCheck.CHECKPOINT_VERSION, "log export store");

		return services;
	}
}
