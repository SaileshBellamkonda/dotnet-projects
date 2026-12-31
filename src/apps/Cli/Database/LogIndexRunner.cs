// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using Npgsql;

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Builds the indexes that <c>logging.logs</c> has on the table but not yet on every partition, while entries are written.
/// </summary>
/// <param name="connectionString">The connection string of the database. It is never written to output.</param>
/// <remarks>
/// <para>
/// A partitioned table cannot be indexed concurrently, so each partition gets its own index with
/// <c>CREATE INDEX CONCURRENTLY</c>, outside a transaction, and the index is then attached. The statement of a partition
/// comes from the definition of the index of the table, so that every invalid index of <c>logging.logs</c> is handled.
/// </para>
/// <para>
/// A run that stops leaves at most one invalid index, which the next run drops and builds again. A lock on the database
/// keeps two runs apart.
/// </para>
/// </remarks>
internal sealed class LogIndexRunner(string connectionString)
{
	private const string LOCK_KEY = "pg_catalog.hashtextextended('goldbull-db index-logs', 0::pg_catalog.int8)";

	// Attaching takes the index of the table for itself, so every later reader would queue behind a long wait.
	private const string ATTACH_LOCK_TIMEOUT = "2s";
	private const int ATTACH_ATTEMPTS = 60;

	private const int MAXIMUM_NAME_LENGTH = 63;

	private const string TABLE_PREFIX = "idx_logging_logs_";

	// The casts to oid keep the comparisons on the built-in operators.
	private const string INVALID_INDEXES =
		"SELECT c.oid, c.relname::pg_catalog.text, pg_catalog.format('%I', c.relname), i.indisunique, pg_catalog.pg_get_indexdef(c.oid) "
		+ "FROM pg_catalog.pg_index AS i JOIN pg_catalog.pg_class AS c ON c.oid = i.indexrelid "
		+ "WHERE i.indrelid = pg_catalog.to_regclass('logging.logs')::pg_catalog.oid AND NOT i.indisvalid ORDER BY c.relname";

	private const string PARTITIONS_WITHOUT_INDEX =
		"SELECT c.oid, c.relname::pg_catalog.text, pg_catalog.format('%I', n.nspname), pg_catalog.format('%I', c.relname) "
		+ "FROM pg_catalog.pg_partition_tree('logging.logs') AS t "
		+ "JOIN pg_catalog.pg_class AS c ON c.oid = t.relid::pg_catalog.oid "
		+ "JOIN pg_catalog.pg_namespace AS n ON n.oid = c.relnamespace "
		+ "WHERE t.isleaf AND NOT EXISTS (SELECT 1 FROM pg_catalog.pg_inherits AS h "
		+ "JOIN pg_catalog.pg_index AS i ON i.indexrelid = h.inhrelid "
		+ "WHERE h.inhparent = $1 AND i.indrelid = c.oid) ORDER BY c.relname";

	// No row when there is no relation of the name, NULL columns when it is not an index.
	private const string EXISTING_INDEX =
		"SELECT i.indrelid = $1, i.indisvalid FROM pg_catalog.pg_class AS c "
		+ "LEFT JOIN pg_catalog.pg_index AS i ON i.indexrelid = c.oid "
		+ "WHERE c.oid = pg_catalog.to_regclass($2)::pg_catalog.oid";

	// Whether an index of the partition is attached to the index of the table.
	private const string PARTITION_HAS_INDEX =
		"SELECT EXISTS (SELECT 1 FROM pg_catalog.pg_inherits AS h JOIN pg_catalog.pg_index AS i ON i.indexrelid = h.inhrelid "
		+ "WHERE h.inhparent = $1 AND i.indrelid = $2)";

	/// <summary>
	/// Builds and attaches the missing indexes, one index and one partition at a time.
	/// </summary>
	/// <param name="dryRun">Whether only the work is listed.</param>
	/// <param name="progress">Receives one line for each step.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns why the run failed, or <see langword="null"/> when no index is left invalid or the run was dry.</returns>
	/// <exception cref="ArgumentException">The connection string cannot be read.</exception>
	/// <exception cref="NpgsqlException">The database cannot be reached or refuses a statement.</exception>
	internal async Task<string?> RunAsync(bool dryRun, Action<string> progress, CancellationToken cancellationToken = default)
	{
		NpgsqlConnection connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			if (await ScalarAsync(connection, "SELECT pg_catalog.to_regclass('logging.logs') IS NOT NULL", cancellationToken).ConfigureAwait(false) is not true)
			{
				return "there is no table logging.logs; apply the logging scripts first";
			}

			// A session lock, which closing the connection releases.
			if (!dryRun && await ScalarAsync(connection, $"SELECT pg_catalog.pg_try_advisory_lock({LOCK_KEY})", cancellationToken).ConfigureAwait(false) is not true)
			{
				return "another index-logs run is working on this database";
			}

			// A build takes as long as it takes, whatever the timeouts of the role are.
			await ExecuteAsync(connection, "SET statement_timeout = 0; SET lock_timeout = 0", cancellationToken).ConfigureAwait(false);

			List<PartitionIndex> work = await ReadWorkAsync(connection, cancellationToken).ConfigureAwait(false);
			if (work.Count == 0 && await CountInvalidAsync(connection, cancellationToken).ConfigureAwait(false) == 0)
			{
				progress("No indexes to build.");
				return null;
			}

			for (int number = 0; number < work.Count; number++)
			{
				PartitionIndex index = work[number];
				string step = string.Create(CultureInfo.InvariantCulture, $"{index.Name} on {index.Table} ({number + 1}/{work.Count})");
				if (dryRun)
				{
					progress("would build " + step);
					continue;
				}

				if (await BuildAsync(connection, index, step, progress, cancellationToken).ConfigureAwait(false) is { } failure)
				{
					return failure;
				}
			}

			if (dryRun)
			{
				return null;
			}

			int invalid = await CountInvalidAsync(connection, cancellationToken).ConfigureAwait(false);

			return invalid == 0 ? null : string.Create(CultureInfo.InvariantCulture, $"{invalid} indexes of logging.logs are still invalid; run index-logs again");
		}
	}

	private static async Task<string?> BuildAsync(
		NpgsqlConnection connection,
		PartitionIndex index,
		string step,
		Action<string> progress,
		CancellationToken cancellationToken)
	{
		// The list of work is older than this step: the partition can have got its index from elsewhere since.
		if (await HasIndexAsync(connection, index, cancellationToken).ConfigureAwait(false))
		{
			progress($"{index.Table} already has an index of {index.Parent}");
			return null;
		}

		bool exists = false;
		bool valid = false;
		NpgsqlCommand lookup = new(EXISTING_INDEX, connection)
		{
			Parameters = { new NpgsqlParameter<uint> { TypedValue = index.TableId, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Oid }, new NpgsqlParameter { Value = index.QualifiedName } },
		};
		await using (lookup.ConfigureAwait(false))
		{
			NpgsqlDataReader reader = await lookup.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					if (await reader.IsDBNullAsync(0, cancellationToken).ConfigureAwait(false) || !reader.GetBoolean(0))
					{
						return $"{index.QualifiedName} exists and is not an index of {index.Table}";
					}

					exists = true;
					valid = reader.GetBoolean(1);
				}
			}
		}

		if (exists && !valid)
		{
			progress($"dropping the invalid {index.QualifiedName} that an earlier run left");
			await ExecuteAsync(connection, $"DROP INDEX CONCURRENTLY {index.QualifiedName}", cancellationToken).ConfigureAwait(false);
		}

		if (!valid)
		{
			progress("building " + step);
			await ExecuteAsync(connection, index.CreateStatement, cancellationToken).ConfigureAwait(false);
		}

		return await AttachAsync(connection, index, progress, cancellationToken).ConfigureAwait(false);
	}

	private static async Task<string?> AttachAsync(
		NpgsqlConnection connection,
		PartitionIndex index,
		Action<string> progress,
		CancellationToken cancellationToken)
	{
		await ExecuteAsync(connection, $"SET lock_timeout = '{ATTACH_LOCK_TIMEOUT}'", cancellationToken).ConfigureAwait(false);
		bool done = false;
		for (int attempt = 1; !done && attempt <= ATTACH_ATTEMPTS; attempt++)
		{
			try
			{
				await ExecuteAsync(connection, $"ALTER INDEX logging.{index.Parent} ATTACH PARTITION {index.QualifiedName}", cancellationToken).ConfigureAwait(false);
				done = true;
			}

			// Another index of the partition was attached while this one was built, so the work is done and the copy goes.
			catch (PostgresException exception) when (exception.SqlState == "55000")
			{
				if (!await HasIndexAsync(connection, index, cancellationToken).ConfigureAwait(false))
				{
					throw;
				}

				progress($"{index.Table} already has an index of {index.Parent}; dropping {index.QualifiedName}");
				await ExecuteAsync(connection, "SET lock_timeout = 0", cancellationToken).ConfigureAwait(false);
				await ExecuteAsync(connection, $"DROP INDEX CONCURRENTLY {index.QualifiedName}", cancellationToken).ConfigureAwait(false);
				done = true;
			}

			// lock_not_available and deadlock_detected.
			catch (PostgresException exception) when (exception.SqlState is "55P03" or "40P01")
			{
				progress($"waiting to attach {index.QualifiedName}");
				await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
			}
		}

		if (!done)
		{
			return $"{index.QualifiedName} is built but could not be attached; run index-logs again";
		}

		await ExecuteAsync(connection, "SET lock_timeout = 0", cancellationToken).ConfigureAwait(false);

		return null;
	}

	private static async Task<bool> HasIndexAsync(NpgsqlConnection connection, PartitionIndex index, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new(PARTITION_HAS_INDEX, connection)
		{
			Parameters =
			{
				new NpgsqlParameter<uint> { TypedValue = index.ParentId, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Oid },
				new NpgsqlParameter<uint> { TypedValue = index.TableId, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Oid },
			},
		};
		await using (command.ConfigureAwait(false))
		{
			return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true;
		}
	}

	private static async Task<List<PartitionIndex>> ReadWorkAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
	{
		List<(uint Id, string Name, string Quoted, bool Unique, string Definition)> parents = [];
		NpgsqlCommand invalid = new(INVALID_INDEXES, connection);
		await using (invalid.ConfigureAwait(false))
		{
			NpgsqlDataReader reader = await invalid.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					parents.Add((
						await reader.GetFieldValueAsync<uint>(0, cancellationToken).ConfigureAwait(false),
						reader.GetString(1),
						reader.GetString(2),
						reader.GetBoolean(3),
						reader.GetString(4)));
				}
			}
		}

		List<PartitionIndex> work = [];
		foreach ((uint id, string name, string quoted, bool unique, string definition) in parents)
		{
			// "CREATE INDEX name ON ONLY logging.logs USING ...": what follows the table is the same on a partition.
			string method = definition[definition.IndexOf(" USING ", StringComparison.Ordinal)..];

			NpgsqlCommand partitions = new(PARTITIONS_WITHOUT_INDEX, connection)
			{
				Parameters = { new NpgsqlParameter<uint> { TypedValue = id, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Oid } },
			};
			await using (partitions.ConfigureAwait(false))
			{
				NpgsqlDataReader reader = await partitions.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
					{
						uint tableId = await reader.GetFieldValueAsync<uint>(0, cancellationToken).ConfigureAwait(false);
						string child = ChildName(reader.GetString(1), name);
						string schema = reader.GetString(2);
						string table = $"{schema}.{reader.GetString(3)}";
						string create = $"CREATE {(unique ? "UNIQUE " : string.Empty)}INDEX CONCURRENTLY \"{child.Replace("\"", "\"\"", StringComparison.Ordinal)}\" ON {table}{method}";
						work.Add(new PartitionIndex(
							id,
							quoted,
							child,
							$"{schema}.\"{child.Replace("\"", "\"\"", StringComparison.Ordinal)}\"",
							table,
							tableId,
							create));
					}
				}
			}
		}

		return work;
	}

	// The name the search script gives the index of a partition, so that either can finish what the other began.
	private static string ChildName(string partition, string parent)
	{
		string name = $"{partition}_{(parent.StartsWith(TABLE_PREFIX, StringComparison.Ordinal) ? parent[TABLE_PREFIX.Length..] : parent)}";
		if (Encoding.UTF8.GetByteCount(name) <= MAXIMUM_NAME_LENGTH)
		{
			return name;
		}

		// PostgreSQL would cut the name, which could make two names one.
		string hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name)))[..8];
		while (Encoding.UTF8.GetByteCount(name) > MAXIMUM_NAME_LENGTH - hash.Length - 1)
		{
			name = name[..^1];
		}

		return $"{name}_{hash}";
	}

	private static async Task<int> CountInvalidAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
		=> (int)(long)(await ScalarAsync(
			connection,
			"SELECT pg_catalog.count(*) FROM pg_catalog.pg_index WHERE indrelid = pg_catalog.to_regclass('logging.logs')::pg_catalog.oid AND NOT indisvalid",
			cancellationToken).ConfigureAwait(false))!;

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "The text is built from constants of this class and from names and definitions that the server quoted.")]
	private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new(sql, connection);
		await using (command.ConfigureAwait(false))
		{
			await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The text is built from constants of this class.")]
	private static async Task<object?> ScalarAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new(sql, connection);
		await using (command.ConfigureAwait(false))
		{
			return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken)
	{
		NpgsqlConnectionStringBuilder builder;
		try
		{
			builder = new NpgsqlConnectionStringBuilder(connectionString);
		}
		catch (Exception exception) when (exception is ArgumentException or FormatException)
		{
			// The message of Npgsql can repeat a part of a password, so it is replaced.
			throw new ArgumentException("The connection string cannot be read.");
		}

		builder.ApplicationName = DeploymentRunner.APPLICATION_NAME;
		builder.CommandTimeout = 0;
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

	private sealed record PartitionIndex(uint ParentId, string Parent, string Name, string QualifiedName, string Table, uint TableId, string CreateStatement);
}
