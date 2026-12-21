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

	// Built-in names are qualified: the runner often connects as a superuser, and a function of another schema with a better
	// matching signature would otherwise be called instead. No search_path is set, because the scripts rely on the default.

	// Every run of the tool takes the same key, so two runs against one database never overlap.
	private const string LOCK_KEY = "pg_catalog.hashtextextended('goldbull-db', 0::pg_catalog.int8)";

	// What a script leaves in the session. DISCARD ALL would also release the lock of the run.
	private const string RESET_STATEMENT = "RESET ROLE; RESET ALL; DISCARD TEMP";

	// The casts to oid keep the comparisons on the built-in operator.
	private const string FUNCTION_STATEMENT =
		"SELECT o.rolname::pg_catalog.text, o.rolsuper, o.rolname = current_user, p.prosecdef, "
		+ "p.prorettype = 'pg_catalog.int4'::pg_catalog.regtype::pg_catalog.oid AND p.prokind = 'f' AND NOT p.proretset "
		+ "FROM pg_catalog.pg_proc AS p JOIN pg_catalog.pg_roles AS o ON o.oid = p.proowner "
		+ "WHERE p.oid = pg_catalog.to_regprocedure($1)::pg_catalog.oid";

	// The role that the core scripts create to own the schemas.
	private const string OWNER_ROLE = "goldbull_owner";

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
	/// Gets what is called once when another deployment holds the lock, before the wait for it starts.
	/// </summary>
	internal Action? Waiting { get; init; }

	/// <summary>
	/// Gets a value indicating whether the old scripts of a schema that can no longer be added in order may run.
	/// </summary>
	/// <value>The default is <see langword="false"/>.</value>
	internal bool Replay { get; init; }

	/// <summary>
	/// Reads the installed and available version of each selected schema.
	/// </summary>
	/// <param name="schemas">The selected schemas.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns one entry for each schema, dependencies first.</returns>
	/// <exception cref="ArgumentException">A schema is unknown or the connection string cannot be read.</exception>
	/// <exception cref="InvalidDataException">A <c>get_version()</c> of the database is not trusted.</exception>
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
	/// <exception cref="InvalidDataException">A <c>get_version()</c> of the database is not trusted.</exception>
	/// <exception cref="NpgsqlException">
	/// The database cannot be reached or the connection is lost before the first script. Once scripts run, whatever stops the
	/// run is returned in the result, so that what was applied is not lost.
	/// </exception>
	internal async Task<DeploymentResult> ApplyAsync(IReadOnlyCollection<string> schemas, CancellationToken cancellationToken = default)
	{
		_catalog.RequiredSchemas(schemas);

		NpgsqlConnection connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			await LockAsync(connection, cancellationToken).ConfigureAwait(false);

			DeploymentPlan plan = await ReadPlanAsync(connection, schemas, cancellationToken).ConfigureAwait(false);
			if (plan.Refusal is not null)
			{
				return new DeploymentResult([], null, plan.Refusal);
			}

			// The scripts of a group count as applied only when its transaction has committed.
			List<DatabaseScript> applied = [];
			List<string> notices = [.. plan.Notices];
			foreach (IReadOnlyList<DatabaseScript> group in plan.Groups)
			{
				string[] replayed =
				[
					.. group.Where(script => plan.Replayed.Contains(script.Id))
						.Select(static script => script.Schema)
						.Distinct()
						.Order(StringComparer.Ordinal),
				];
				ScriptFailure? failure = await ApplyGroupAsync(connection, group, applied.Count > 0, cancellationToken).ConfigureAwait(false);
				if (failure is not null)
				{
					if (plan.Replayed.Contains(failure.Script.Id))
					{
						failure = failure with { ReplayedFromVersion = plan.Installed.GetValueOrDefault(failure.Script.Schema) };
					}

					return new DeploymentResult(applied, failure) { Notices = notices };
				}

				applied.AddRange(group);
				notices.AddRange(replayed.Select(static schema =>
					$"the schema '{schema}' was replayed: PostgreSQL accepted its old scripts after the change that they preceded, "
					+ "but a function body is not checked until it runs and can fail when it is called. Test the schema before you rely on it."));
			}

			return new DeploymentResult(applied, null) { Notices = notices };
		}
	}

	// Returns what stopped the group, or null when it committed. Nothing escapes, because the caller holds what was applied.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "An escaping exception would lose the list of the scripts that are already committed.")]
	private async Task<ScriptFailure?> ApplyGroupAsync(
		NpgsqlConnection connection,
		IReadOnlyList<DatabaseScript> group,
		bool scriptsHaveRun,
		CancellationToken cancellationToken)
	{
		DatabaseScript current = group[0];
		string? transactionId = null;
		try
		{
			// Read before anything is sent, so that a file that cannot be read leaves no doubt about the database.
			List<string> texts = [];
			foreach (DatabaseScript script in group)
			{
				current = script;
				texts.Add(_source.ReadScript(script.Path));
			}

			current = group[0];
			if (scriptsHaveRun)
			{
				await ExecuteAsync(connection, RESET_STATEMENT, cancellationToken).ConfigureAwait(false);
			}

			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
			await using (transaction.ConfigureAwait(false))
			{
				transactionId = (string?)await ReadScalarAsync(connection, "SELECT pg_catalog.pg_current_xact_id()::pg_catalog.text", cancellationToken)
					.ConfigureAwait(false);
				foreach ((DatabaseScript script, string text) in group.Zip(texts))
				{
					current = script;
					await ExecuteAsync(connection, text, cancellationToken).ConfigureAwait(false);

					// A script with its own COMMIT or ROLLBACK leaves no transaction, or another one.
					object? after = await ReadScalarAsync(
						connection,
						"SELECT pg_catalog.pg_current_xact_id_if_assigned()::pg_catalog.text",
						cancellationToken).ConfigureAwait(false);
					if (after as string != transactionId)
					{
						return new ScriptFailure(script, string.Empty, string.Empty) { Group = group, EndedTransaction = true };
					}
				}

				await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
			}

			return null;
		}
		catch (PostgresException exception)
		{
			// The script can have committed before it failed, which the server knows from the transaction id.
			string? status = transactionId is null
				? "aborted"
				: await TryReadTransactionStatusAsync(connection, transactionId, cancellationToken).ConfigureAwait(false);

			return new ScriptFailure(current, exception.SqlState, exception.MessageText)
			{
				Group = group,
				EndedTransaction = status == "committed",
				OutcomeUnknown = status is null,
			};
		}
		catch (Exception exception)
		{
			// Without a transaction id no statement of the group was sent.
			return new ScriptFailure(current, string.Empty, string.Empty)
			{
				Group = group,
				OutcomeUnknown = transactionId is not null,
				Interruption = exception,
			};
		}
	}

	// Null when the server cannot be asked, for example after an error that ended the session.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "A second error must not replace the error of the script.")]
	private static async Task<string?> TryReadTransactionStatusAsync(NpgsqlConnection connection, string transactionId, CancellationToken cancellationToken)
	{
		try
		{
			return (string?)await ReadScalarAsync(
				connection,
				$"SELECT pg_catalog.pg_xact_status('{transactionId}'::pg_catalog.xid8)",
				cancellationToken).ConfigureAwait(false);
		}
		catch (Exception)
		{
			return null;
		}
	}

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "The text is a constant of this class or a schema script that the operator deploys.")]
	private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new(sql, connection);
		await using (command.ConfigureAwait(false))
		{
			await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "The text is built from constants of this class, a checked schema name or a transaction id of the server.")]
	private static async Task<object?> ReadScalarAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new(sql, connection);
		await using (command.ConfigureAwait(false))
		{
			return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	// A schema or a get_version() that does not exist is version 0. A function that someone could have planted is not called.
	// The only variable part of the call is the schema name, which the catalog restricts to lower case letters, digits and '_'.
	private static async Task<int> ReadVersionAsync(NpgsqlConnection connection, string schema, CancellationToken cancellationToken)
	{
		string function = $"\"{schema}\".get_version()";

		NpgsqlCommand lookup = new(FUNCTION_STATEMENT, connection) { Parameters = { new NpgsqlParameter { Value = function } } };
		await using (lookup.ConfigureAwait(false))
		{
			NpgsqlDataReader reader = await lookup.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					return 0;
				}

				CheckTrust(schema, reader.GetString(0), reader.GetBoolean(1), reader.GetBoolean(2), reader.GetBoolean(3), reader.GetBoolean(4));
			}
		}

		return (int)(await ReadScalarAsync(connection, $"SELECT {function}", cancellationToken).ConfigureAwait(false))!;
	}

	private static void CheckTrust(string schema, string owner, bool superuser, bool currentUser, bool securityDefiner, bool returnsInteger)
	{
		bool ownerRole = string.Equals(owner, OWNER_ROLE, StringComparison.Ordinal);
		if (returnsInteger && (superuser || currentUser || (ownerRole && securityDefiner)))
		{
			return;
		}

		string reason = !returnsInteger ? "it does not return one integer"
			: ownerRole ? $"a function of {OWNER_ROLE} is trusted only when it is SECURITY DEFINER"
			: $"its owner '{owner}' is not a superuser, the connected user or {OWNER_ROLE}";

		throw new InvalidDataException($"the function {schema}.get_version() is not trusted and was not called: {reason}. No script was run.");
	}

	// The wait for another run may take longer than the timeouts of the role, which apply to the scripts again afterwards.
	private async Task LockAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
	{
		// A session lock, which closing the connection releases.
		if (await ReadScalarAsync(connection, $"SELECT pg_catalog.pg_try_advisory_lock({LOCK_KEY})", cancellationToken).ConfigureAwait(false) is true)
		{
			return;
		}

		Waiting?.Invoke();
		await ExecuteAsync(connection, "SET lock_timeout = 0; SET statement_timeout = 0", cancellationToken).ConfigureAwait(false);
		await ExecuteAsync(connection, $"SELECT pg_catalog.pg_advisory_lock({LOCK_KEY})", cancellationToken).ConfigureAwait(false);
		await ExecuteAsync(connection, "RESET lock_timeout; RESET statement_timeout", cancellationToken).ConfigureAwait(false);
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

		return _catalog.Plan(installed, schemas, Replay);
	}

	private async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken)
	{
		NpgsqlConnectionStringBuilder builder = ReadConnectionString();

		// The scripts record the application name as the actor, so a name in the connection string does not replace it.
		builder.ApplicationName = APPLICATION_NAME;

		// A script, its commit and the reads take as long as they take; Ctrl+C ends them.
		builder.CommandTimeout = 0;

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
