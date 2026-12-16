// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>A data source whose <c>workflow</c> schema is checked when the host starts.</summary>
/// <param name="ServiceKey">The service key of the data source, or <see langword="null"/> for the default one.</param>
internal sealed record SchemaVersionCheckTarget(string? ServiceKey);

/// <summary>Fails the start of a host whose database holds an older <c>workflow</c> schema than the workflow store needs.</summary>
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
	private const int REQUIRED_VERSION = 1;

	/// <summary>Adds the check of one data source; the check itself is added once.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="dataSourceKey">The service key of the data source, or <see langword="null"/> or white space for the default one.</param>
	internal static void Register(IServiceCollection services, string? dataSourceKey)
	{
		services.AddSingleton(new SchemaVersionCheckTarget(string.IsNullOrWhiteSpace(dataSourceKey) ? null : dataSourceKey));
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, SchemaVersionCheck>());
	}

	/// <inheritdoc/>
	public async Task StartingAsync(CancellationToken cancellationToken)
	{
		HashSet<NpgsqlDataSource> checkedSources = [];
		foreach (SchemaVersionCheckTarget target in targets.Distinct())
		{
			// A data source that is not registered is reported by the store that needs it.
			NpgsqlDataSource? dataSource = target.ServiceKey is null
				? serviceProvider.GetService<NpgsqlDataSource>()
				: serviceProvider.GetKeyedService<NpgsqlDataSource>(target.ServiceKey);
			if (dataSource is not null && checkedSources.Add(dataSource))
			{
				await CheckAsync(dataSource, target.ServiceKey, cancellationToken).ConfigureAwait(false);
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

	private async Task CheckAsync(NpgsqlDataSource dataSource, string? dataSourceKey, CancellationToken cancellationToken)
	{
		int version;
		PostgresException? missing = null;
		try
		{
			// Npgsql does not observe the token while a connection handshake is pending; WaitAsync does.
			version = await ReadVersionAsync(dataSource, cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (PostgresException exception) when (exception.SqlState is PostgresErrorCodes.UndefinedFunction or PostgresErrorCodes.InvalidSchemaName)
		{
			// An older schema has no version function, or does not exist at all.
			version = 0;
			missing = exception;
		}
		catch (NpgsqlException exception) when (!cancellationToken.IsCancellationRequested)
		{
			LogSchemaVersionUnknown(logger, exception);
			return;
		}

		if (version < REQUIRED_VERSION)
		{
			string database = dataSourceKey is null ? "the PostgreSQL database" : $"the PostgreSQL database of the data source '{dataSourceKey}'";
			string message = $"The 'workflow' schema of {database} is at version {version}; the workflow store requires version {REQUIRED_VERSION}. "
				+ "Run the scripts of database/postgresql/core and then of database/postgresql/workflow that are numbered above the version each schema reports "
				+ "(every script where it reports none), in number order, as docs/guide/database-setup.md says. "
				+ "A database built from a prerelease is rebuilt instead: create a new database and run the scripts on it.";

			throw new WorkflowStoreConfigurationException(message, providerErrorCode: null, missing);
		}
	}

	private static async Task<int> ReadVersionAsync(NpgsqlDataSource dataSource, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = dataSource.CreateCommand("SELECT workflow.get_version()");
		await using (command.ConfigureAwait(false))
		{
			return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is int version ? version : 0;
		}
	}

	[LocalizedLoggerMessage(LogLevel.Warning, "The version of the workflow schema could not be read, so it is not checked.")]
	private static partial void LogSchemaVersionUnknown(ILogger logger, Exception exception);
}
