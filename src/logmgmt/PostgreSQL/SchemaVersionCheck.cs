// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>A data source whose <c>logging</c> schema is checked when the host starts.</summary>
/// <param name="ServiceKey">The service key of the data source, or <see langword="null"/> for the default one.</param>
/// <param name="RequiredVersion">The lowest version the store needs.</param>
/// <param name="Store">The name of the store in the message.</param>
internal sealed record SchemaVersionCheckTarget(string? ServiceKey, int RequiredVersion, string Store);

/// <summary>Fails the start of a host whose database holds an older <c>logging</c> schema than a registered log store needs.</summary>
/// <remarks>
/// <para>
/// Only a version the database reports, or the absence of the schema or of its version function, fails the start. A database
/// that cannot be reached, a refused login or a missing grant logs a warning and the start goes on.
/// </para>
/// <para>
/// The check runs in <see cref="StartingAsync"/>, before any hosted service starts. A process without a generic host runs
/// no hosted service and is not checked.
/// </para>
/// </remarks>
internal sealed partial class SchemaVersionCheck(
	IServiceProvider serviceProvider,
	IEnumerable<SchemaVersionCheckTarget> targets,
	ILogger<SchemaVersionCheck> logger) : IHostedLifecycleService
{
	/// <summary>The version the writing store needs.</summary>
	internal const int REQUIRED_VERSION = 1;

	/// <summary>The version the query and audit stores need.</summary>
	internal const int QUERY_VERSION = 2;

	/// <summary>The version the retention store and service need.</summary>
	internal const int RETENTION_VERSION = 4;

	/// <summary>The version the checkpoint service needs.</summary>
	internal const int CHECKPOINT_VERSION = 5;

	/// <summary>Adds the check of one data source; the check itself is added once.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="dataSourceKey">The service key of the data source, or <see langword="null"/> or white space for the default one.</param>
	/// <param name="requiredVersion">The lowest version the store needs.</param>
	/// <param name="store">The name of the store in the message.</param>
	internal static void Register(IServiceCollection services, string? dataSourceKey, int requiredVersion = REQUIRED_VERSION, string store = "log store")
	{
		services.AddSingleton(new SchemaVersionCheckTarget(string.IsNullOrWhiteSpace(dataSourceKey) ? null : dataSourceKey, requiredVersion, store));
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, SchemaVersionCheck>());
	}

	/// <inheritdoc/>
	public async Task StartingAsync(CancellationToken cancellationToken)
	{
		HashSet<NpgsqlDataSource> checkedSources = [];
		// The highest requirement first, so that a data source that two stores share is asked once, for that one.
		foreach (SchemaVersionCheckTarget target in targets.Distinct().OrderByDescending(static target => target.RequiredVersion))
		{
			// A data source that is not registered is reported by the store that needs it.
			NpgsqlDataSource? dataSource = target.ServiceKey is null
				? serviceProvider.GetService<NpgsqlDataSource>()
				: serviceProvider.GetKeyedService<NpgsqlDataSource>(target.ServiceKey);
			if (dataSource is not null && checkedSources.Add(dataSource))
			{
				await CheckAsync(dataSource, target, cancellationToken).ConfigureAwait(false);
			}
		}
	}

	/// <inheritdoc/>
	public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	/// <inheritdoc/>
	public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	/// <inheritdoc/>
	public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	/// <inheritdoc/>
	public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	/// <inheritdoc/>
	public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	private async Task CheckAsync(NpgsqlDataSource dataSource, SchemaVersionCheckTarget target, CancellationToken cancellationToken)
	{
		int version;
		PostgresException? missing;
		try
		{
			(version, missing) = await PostgreSqlSchema.ReadVersionAsync(dataSource, "logging", cancellationToken).ConfigureAwait(false);
		}
		catch (NpgsqlException exception) when (!cancellationToken.IsCancellationRequested)
		{
			LogSchemaVersionUnknown(logger, exception);
			return;
		}

		if (version < target.RequiredVersion)
		{
			string message = PostgreSqlSchema.OutdatedMessage("logging", version, target.RequiredVersion, target.Store, target.ServiceKey);

			throw new InvalidOperationException(message, missing);
		}
	}

	[LocalizedLoggerMessage(LogLevel.Warning, "The version of the logging schema could not be read, so it is not checked.")]
	private static partial void LogSchemaVersionUnknown(ILogger logger, Exception exception);
}
