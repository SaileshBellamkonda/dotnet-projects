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
/// A script is pending when its number is above the installed version of its schema. Each script is sent whole, in the
/// order of <see cref="ScriptCatalog.Plan"/>, and each group of the plan runs in one transaction: a script alone, or a breaking
/// script with its repairs. The first failure rolls its transaction back and stops the run. No grant is
/// issued and no role is created; that is left to the scripts and to the operator.
/// </para>
/// <para>
/// A selection of schemas includes what their pending scripts require, and an empty selection means every schema.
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
		IReadOnlyList<string> required = _catalog.RequiredSchemas(schemas);

		NpgsqlConnection connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			Dictionary<string, int> installed = await ReadVersionsAsync(connection, required, cancellationToken).ConfigureAwait(false);

			return [.. required.Select(schema => new SchemaStatus(schema, installed[schema], _catalog.LastNumber(schema)))];
		}
	}

	/// <summary>
	/// Lists the pending scripts without changing the database.
	/// </summary>
	/// <param name="schemas">The selected schemas.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what <see cref="ApplyAsync"/> would run, or why it would refuse.</returns>
	/// <exception cref="ArgumentException">A schema is unknown or the connection string cannot be read.</exception>
	/// <exception cref="NpgsqlException">The database cannot be reached or refuses a statement.</exception>
	internal async Task<DeploymentPlan> PlanAsync(IReadOnlyCollection<string> schemas, CancellationToken cancellationToken = default)
	{
		// Fails for an unknown schema before a connection is opened.
		_catalog.RequiredSchemas(schemas);

		NpgsqlConnection connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			return await ReadPlanAsync(connection, schemas, cancellationToken).ConfigureAwait(false);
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
		_catalog.RequiredSchemas(schemas);

		NpgsqlConnection connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			// A session lock, which closing the connection releases. The versions are read after it is granted.
			await ExecuteAsync(connection, LOCK_STATEMENT, cancellationToken).ConfigureAwait(false);

			DeploymentPlan plan = await ReadPlanAsync(connection, schemas, cancellationToken).ConfigureAwait(false);
			if (plan.Refusal is not null)
			{
				return new DeploymentResult([], null, plan.Refusal);
			}

			// The scripts of a group count as applied only when its transaction has committed.
			List<DatabaseScript> applied = [];
			foreach (IReadOnlyList<DatabaseScript> group in plan.Groups)
			{
				DatabaseScript current = group[0];
				string? transactionId = null;
				ScriptFailure? failure = null;
				try
				{
					NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
					await using (transaction.ConfigureAwait(false))
					{
						transactionId = await ReadTextAsync(connection, "SELECT pg_current_xact_id()::text", cancellationToken).ConfigureAwait(false);
						foreach (DatabaseScript script in group)
						{
							current = script;
							await ExecuteAsync(connection, _source.ReadScript(script.Path), cancellationToken).ConfigureAwait(false);

							// A script with its own COMMIT or ROLLBACK leaves no transaction, or another one.
							string? after = await ReadTextAsync(connection, "SELECT pg_current_xact_id_if_assigned()::text", cancellationToken)
								.ConfigureAwait(false);
							if (after != transactionId)
							{
								failure = new ScriptFailure(script, string.Empty, string.Empty) { Group = group, EndedTransaction = true };
								break;
							}
						}

						if (failure is null)
						{
							await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
						}
					}
				}
				catch (PostgresException exception)
				{
					// The script can have committed before it failed, which the server knows from the transaction id.
					bool committed = transactionId is not null
						&& await ReadTextAsync(connection, $"SELECT pg_xact_status('{transactionId}'::xid8)", cancellationToken).ConfigureAwait(false) == "committed";
					failure = new ScriptFailure(current, exception.SqlState, exception.MessageText) { Group = group, EndedTransaction = committed };
				}

				if (failure is not null)
				{
					return new DeploymentResult(applied, failure) { Notices = plan.Notices };
				}

				applied.AddRange(group);
			}

			return new DeploymentResult(applied, null) { Notices = plan.Notices };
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

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "The text is a constant of this class, or holds a transaction id that the server returned.")]
	private static async Task<string?> ReadTextAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new(sql, connection);
		await using (command.ConfigureAwait(false))
		{
			return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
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
		IReadOnlyCollection<string> schemas,
		CancellationToken cancellationToken)
	{
		Dictionary<string, int> versions = new(StringComparer.Ordinal);
		foreach (string schema in schemas)
		{
			versions.Add(schema, await ReadVersionAsync(connection, schema, cancellationToken).ConfigureAwait(false));
		}

		return versions;
	}

	// Every schema is read, because a script of one schema can break another one.
	private async Task<DeploymentPlan> ReadPlanAsync(NpgsqlConnection connection, IReadOnlyCollection<string> schemas, CancellationToken cancellationToken)
	{
		Dictionary<string, int> installed = await ReadVersionsAsync(connection, _catalog.Schemas, cancellationToken).ConfigureAwait(false);

		return _catalog.Plan(installed, schemas);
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
