// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Npgsql;

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Reads the installed versions of a database and applies the pending scripts.
/// </summary>
/// <remarks>
/// <para>
/// A script is pending when its number is above the installed version of its schema. Each pending script is sent whole in a
/// transaction of its own, in the order of <see cref="ScriptCatalog.Order"/>, and the first failure stops the run. No grant is
/// issued and no role is created; that is left to the scripts and to the operator.
/// </para>
/// <para>
/// A selection of schemas includes the schemas they depend on, and an empty selection means every schema.
/// </para>
/// </remarks>
internal sealed class DeploymentRunner
{
	/// <summary>
	/// The application name of the connections, which the scripts record as the actor in <c>core.schema_versions</c>.
	/// </summary>
	internal const string APPLICATION_NAME = "goldbull-db";

	// Every run of the tool takes the same key, so two runs against one database never overlap.
	private const string LOCK_STATEMENT = "SELECT pg_advisory_lock(hashtextextended('goldbull-db', 0))";

	private readonly ScriptCatalog _catalog;

	private readonly IScriptSource _source;

	private readonly string _connectionString;

	/// <summary>
	/// Initializes a new instance of the <see cref="DeploymentRunner"/> class. No connection is opened.
	/// </summary>
	/// <param name="source">The schema file and the scripts.</param>
	/// <param name="connectionString">The connection string of the database. It is never written to output.</param>
	/// <exception cref="InvalidDataException">The source is not acceptable; see <see cref="ScriptCatalog.Load"/>.</exception>
	internal DeploymentRunner(IScriptSource source, string connectionString)
	{
		_catalog = ScriptCatalog.Load(source);
		_source = source;
		_connectionString = connectionString;
	}

	/// <summary>
	/// Reads the installed and available version of each selected schema.
	/// </summary>
	/// <param name="schemas">The selected schemas.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns one entry for each schema, dependencies first.</returns>
	/// <exception cref="ArgumentException">A schema is unknown or the connection string cannot be read.</exception>
	/// <exception cref="NpgsqlException">The database cannot be reached or refuses a statement.</exception>
	internal async Task<IReadOnlyList<SchemaStatus>> GetStatusAsync(IReadOnlyCollection<string> schemas, CancellationToken cancellationToken = default)
	{
		IReadOnlyList<DatabaseScript> scripts = _catalog.Order(schemas);

		NpgsqlConnection connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			Dictionary<string, int> installed = await ReadVersionsAsync(connection, scripts, cancellationToken).ConfigureAwait(false);

			return [.. scripts.GroupBy(static script => script.Schema).Select(schema => new SchemaStatus(schema.Key, installed[schema.Key], schema.Last().Number))];
		}
	}

	/// <summary>
	/// Lists the pending scripts without changing the database.
	/// </summary>
	/// <param name="schemas">The selected schemas.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the scripts that <see cref="ApplyAsync"/> would run, in order.</returns>
	/// <exception cref="ArgumentException">A schema is unknown or the connection string cannot be read.</exception>
	/// <exception cref="NpgsqlException">The database cannot be reached or refuses a statement.</exception>
	internal async Task<IReadOnlyList<DatabaseScript>> PlanAsync(IReadOnlyCollection<string> schemas, CancellationToken cancellationToken = default)
	{
		IReadOnlyList<DatabaseScript> scripts = _catalog.Order(schemas);

		NpgsqlConnection connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			return await ReadPendingAsync(connection, scripts, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Applies the pending scripts while holding a lock that makes concurrent deployments of the same database wait.
	/// </summary>
	/// <param name="schemas">The selected schemas.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the scripts that were applied and the failure that stopped the run.</returns>
	/// <exception cref="ArgumentException">A schema is unknown or the connection string cannot be read.</exception>
	/// <exception cref="NpgsqlException">The database cannot be reached, or the connection is lost.</exception>
	internal async Task<DeploymentResult> ApplyAsync(IReadOnlyCollection<string> schemas, CancellationToken cancellationToken = default)
	{
		IReadOnlyList<DatabaseScript> scripts = _catalog.Order(schemas);

		NpgsqlConnection connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			// A session lock, which closing the connection releases. The versions are read after it is granted.
			await ExecuteAsync(connection, LOCK_STATEMENT, cancellationToken).ConfigureAwait(false);

			List<DatabaseScript> applied = [];
			foreach (DatabaseScript script in await ReadPendingAsync(connection, scripts, cancellationToken).ConfigureAwait(false))
			{
				try
				{
					NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
					await using (transaction.ConfigureAwait(false))
					{
						await ExecuteAsync(connection, _source.ReadScript(script.Path), cancellationToken).ConfigureAwait(false);
						await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
					}
				}
				catch (PostgresException exception)
				{
					return new DeploymentResult(applied, new ScriptFailure(script, exception.SqlState, exception.MessageText));
				}

				applied.Add(script);
			}

			return new DeploymentResult(applied, null);
		}
	}

	// Runs without a command timeout: a script, and the wait for the lock of another run, take as long as they take.
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "The text is a constant of this class or a schema script that the operator deploys.")]
	private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new(sql, connection) { CommandTimeout = 0 };
		await using (command.ConfigureAwait(false))
		{
			await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	// A schema or a get_version() that does not exist is version 0.
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "The only variable part is a schema name, which the catalog restricts to lower case letters, digits and '_'.")]
	private static async Task<int> ReadVersionAsync(NpgsqlConnection connection, string schema, CancellationToken cancellationToken)
	{
		string function = $"\"{schema}\".get_version()";

		NpgsqlCommand exists = new("SELECT to_regprocedure($1) IS NOT NULL", connection) { Parameters = { new NpgsqlParameter { Value = function } } };
		await using (exists.ConfigureAwait(false))
		{
			if (!(bool)(await exists.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!)
			{
				return 0;
			}
		}

		NpgsqlCommand version = new($"SELECT {function}", connection);
		await using (version.ConfigureAwait(false))
		{
			return (int)(await version.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
		}
	}

	private static async Task<Dictionary<string, int>> ReadVersionsAsync(
		NpgsqlConnection connection,
		IReadOnlyList<DatabaseScript> scripts,
		CancellationToken cancellationToken)
	{
		Dictionary<string, int> versions = new(StringComparer.Ordinal);
		foreach (string schema in scripts.Select(static script => script.Schema).Distinct())
		{
			versions.Add(schema, await ReadVersionAsync(connection, schema, cancellationToken).ConfigureAwait(false));
		}

		return versions;
	}

	private static async Task<IReadOnlyList<DatabaseScript>> ReadPendingAsync(
		NpgsqlConnection connection,
		IReadOnlyList<DatabaseScript> scripts,
		CancellationToken cancellationToken)
	{
		Dictionary<string, int> installed = await ReadVersionsAsync(connection, scripts, cancellationToken).ConfigureAwait(false);

		return [.. scripts.Where(script => script.Number > installed[script.Schema])];
	}

	private async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken)
	{
		NpgsqlConnectionStringBuilder builder = ReadConnectionString();

		// The scripts record the application name as the actor, so a name in the connection string does not replace it.
		builder.ApplicationName = APPLICATION_NAME;

		// A run is short lived and holds a session lock, so its connection is closed and not kept for reuse.
		builder.Pooling = false;

		NpgsqlConnection connection = new(builder.ConnectionString);
		try
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			await connection.DisposeAsync().ConfigureAwait(false);
			throw;
		}

		return connection;
	}

	// The message of Npgsql names the keyword it cannot read, which can be a part of a password that holds an unquoted ';'.
	// The exception is therefore replaced and not wrapped.
	private NpgsqlConnectionStringBuilder ReadConnectionString()
	{
		try
		{
			return new NpgsqlConnectionStringBuilder(_connectionString);
		}
		catch (Exception exception) when (exception is ArgumentException or FormatException)
		{
			throw new ArgumentException("The connection string cannot be read. Quote a value that holds ';' or '='.");
		}
	}
}
