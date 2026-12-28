// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.Workflow.Steps.Data.Internal;

internal sealed partial class DatabaseSteps
{
	// ASCII only, at most as long as PostgreSQL keeps a name: a longer one is cut there and can then mean another table or column.
	[GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_]{0,62}\z", RegexOptions.CultureInvariant)]
	private static partial Regex SqlName();

	/// <inheritdoc/>
	/// <exception cref="OperationCanceledException">
	/// Thrown, unwrapped, when the <paramref name="cancellationToken"/> is canceled, so the dispatcher can tell an abort or attempt timeout from a step failure.
	/// </exception>
	public async Task<StepResponse<DatabaseBulkInsertResultV1>> ExecuteBulkInsertV1Async(string table,
		IReadOnlyList<string> columns,
		JsonArray rows,
		int batchSize = 500,
		CancellationToken cancellationToken = default)
	{
		string[] tableParts = SplitTableName(table);
		ValidateColumns(columns);
		ValidateRows(rows, columns.Count, batchSize);

		DbProviderFactory factory = GetDbProviderFactory(_databaseOptions.ProviderName);
		string insert = BuildInsert(factory, tableParts, columns);
		if (rows.Count == 0)
		{
			return new StepResponse<DatabaseBulkInsertResultV1>() { Code = StepCode.Success, Data = new DatabaseBulkInsertResultV1(0) };
		}

		_bulkInsertCountV1.Add(1);
		long startTimestamp = Stopwatch.GetTimestamp();
		try
		{
			DbConnection connection = factory.CreateConnection()!;
			await using (connection.ConfigureAwait(false))
			{
				await OpenWithoutSecretsAsync(connection, cancellationToken).ConfigureAwait(false);
				long inserted = await InsertInTransactionAsync(new(factory, connection, insert, rows), batchSize, cancellationToken).ConfigureAwait(false);
				return new StepResponse<DatabaseBulkInsertResultV1>() { Code = StepCode.Success, Data = new DatabaseBulkInsertResultV1(inserted) };
			}
		}
		finally
		{
			_bulkInsertCountV1.Add(-1);
			_bulkInsertDurationV1.Record(Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds);
		}
	}

	/// <summary>Splits a table name into its schema and name, and refuses a part that is not a plain name. The refused text is not repeated.</summary>
	private static string[] SplitTableName(string table)
	{
		string[] parts = table?.Split('.') ?? [];
		if (parts.Length is < 1 or > 2 || !parts.All(static part => SqlName().IsMatch(part)))
		{
			throw new StepFailureException(
				"The table name of the bulk insert is not allowed. A name, and a schema name before a dot, is an ASCII letter or underscore followed by letters, digits and underscores, at most 63 characters.",
				failureDetails: null);
		}

		return parts;
	}

	/// <summary>Refuses a missing, unusable or repeated column name before a connection is opened.</summary>
	private static void ValidateColumns(IReadOnlyList<string> columns)
	{
		if (columns is not { Count: > 0 })
		{
			throw new StepFailureException("Database/BulkInsert needs at least one column.", failureDetails: null);
		}

		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
		for (int index = 0; index < columns.Count; index++)
		{
			if (columns[index] is not { } column || !SqlName().IsMatch(column))
			{
				throw new StepFailureException(
					string.Create(CultureInfo.InvariantCulture, $"Column {index + 1} of {columns.Count} has a name that is not allowed. A column name is an ASCII letter or underscore followed by letters, digits and underscores, at most 63 characters."),
					failureDetails: null);
			}

			if (!seen.Add(column))
			{
				throw new StepFailureException(string.Create(CultureInfo.InvariantCulture, $"Column {index + 1} of {columns.Count} repeats the name of an earlier column."), failureDetails: null);
			}
		}
	}

	/// <summary>Refuses a load that is too large or a row that does not fit the columns before a connection is opened.</summary>
	private void ValidateRows(JsonArray rows, int width, int batchSize)
	{
		if (rows is null)
		{
			throw new StepFailureException("Database/BulkInsert needs an array of rows.", failureDetails: null);
		}

		if (batchSize < 1)
		{
			throw new StepFailureException("The batch size of a bulk insert must be at least 1.", failureDetails: null);
		}

		if (rows.Count > _databaseOptions.MaxBulkRows)
		{
			throw new StepFailureException(
				string.Create(CultureInfo.InvariantCulture, $"The bulk insert has {rows.Count} rows, more than {nameof(DatabaseOptions)}.{nameof(DatabaseOptions.MaxBulkRows)} ({_databaseOptions.MaxBulkRows})."),
				failureDetails: null);
		}

		for (int index = 0; index < rows.Count; index++)
		{
			if (rows[index] is not JsonArray row || row.Count != width)
			{
				throw new StepFailureException(string.Create(CultureInfo.InvariantCulture, $"Row {index + 1} of {rows.Count} is not an array of {width} values, one for each column."), failureDetails: null);
			}
		}
	}

	/// <summary>Writes the statement that inserts one row. Only checked names, quoted by the provider, and parameter placeholders go into it.</summary>
	private string BuildInsert(DbProviderFactory factory, string[] tableParts, IReadOnlyList<string> columns)
	{
		using DbCommandBuilder builder = factory.CreateCommandBuilder()
			?? throw new StepFailureException($"The '{_databaseOptions.ProviderName}' DB provider has no command builder to quote the names of a bulk insert.", failureDetails: null);

		string target = string.Join('.', tableParts.Select(builder.QuoteIdentifier));
		string names = string.Join(", ", columns.Select(builder.QuoteIdentifier));
		string values = string.Join(", ", columns.Select(static (_, index) => string.Create(CultureInfo.InvariantCulture, $"@p{index}")));
		return $"INSERT INTO {target} ({names}) VALUES ({values})";
	}

	/// <summary>Inserts every row in one transaction. Leaving the transaction without a commit rolls it back.</summary>
	/// <remarks>A provider can quote row values in the message of an error, so a failure holds the type and the SQL state of the error only.</remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Suppression justified: whatever the provider throws may hold row values.")]
	private async Task<long> InsertInTransactionAsync(BulkLoad load, int batchSize, CancellationToken cancellationToken)
	{
		try
		{
			DbTransaction transaction = await load.Connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
			await using (transaction.ConfigureAwait(false))
			{
				// The hook for commands cannot reach the commands of a batch, so a host that sets it gets one command for each row.
				bool batched = load.Factory.CanCreateBatch && _databaseOptions.ConfigureDbCommand is null;
				long inserted = 0;
				for (int first = 0; first < load.Rows.Count;)
				{
					int count = Math.Min(batchSize, load.Rows.Count - first);
					inserted += batched
						? await InsertBatchAsync(load, transaction, first, count, cancellationToken).ConfigureAwait(false)
						: await InsertOneByOneAsync(load, transaction, first, count, cancellationToken).ConfigureAwait(false);
					first += count;
				}

				load.Stage = "The bulk insert could not be committed";
				await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
				return inserted;
			}
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex)
		{
			StepFailureException failure = new($"{load.Stage} ({DescribeWithoutText(ex)}).", failureDetails: null);
			_logger.LogException(failure.Message, failure);
			throw failure;
		}
	}

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The text holds checked and quoted names and placeholders only. Values go through the parameters.")]
	private async Task<long> InsertBatchAsync(BulkLoad load, DbTransaction transaction, int first, int count, CancellationToken cancellationToken)
	{
		DbBatch batch = load.Factory.CreateBatch();
		await using (batch.ConfigureAwait(false))
		{
			batch.Connection = load.Connection;
			batch.Transaction = transaction;
			if (_databaseOptions.CommandTimeout is { } commandTimeout)
			{
				batch.Timeout = (int)commandTimeout.TotalSeconds;
			}

			for (int index = first; index < first + count; index++)
			{
				load.FailsAt(index, index);
				DbBatchCommand command = batch.CreateBatchCommand();
				command.CommandText = load.Insert;
				AddRowParameters(command.Parameters, load, index);
				batch.BatchCommands.Add(command);
			}

			load.FailsAt(first, first + count - 1);
			try
			{
				int affected = await batch.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
				return affected < 0 ? count : affected;
			}
			catch (DbException ex) when (ex.BatchCommand is { } failed)
			{
				// A provider that says which command failed gives the row.
				int position = batch.BatchCommands.IndexOf(failed);
				if (position >= 0)
				{
					load.FailsAt(first + position, first + position);
				}

				throw;
			}
		}
	}

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The text holds checked and quoted names and placeholders only. Values go through the parameters.")]
	private async Task<long> InsertOneByOneAsync(BulkLoad load, DbTransaction transaction, int first, int count, CancellationToken cancellationToken)
	{
		long inserted = 0;
		for (int index = first; index < first + count; index++)
		{
			load.FailsAt(index, index);
			DbCommand dbCommand = load.Connection.CreateCommand();
			await using (dbCommand.ConfigureAwait(false))
			{
				dbCommand.Transaction = transaction;
				dbCommand.CommandText = load.Insert;
				AddRowParameters(dbCommand.Parameters, load, index);
				if (_databaseOptions.CommandTimeout is { } commandTimeout)
				{
					dbCommand.CommandTimeout = (int)commandTimeout.TotalSeconds;
				}

				_databaseOptions.ConfigureDbCommand?.Invoke(dbCommand);
				int affected = await dbCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
				inserted += affected < 0 ? 1 : affected;
			}
		}

		return inserted;
	}

	private void AddRowParameters(DbParameterCollection parameters, BulkLoad load, int rowIndex)
	{
		JsonArray row = (JsonArray)load.Rows[rowIndex]!;
		for (int column = 0; column < row.Count; column++)
		{
			DbParameter dbParameter = load.Factory.CreateParameter()!;
			dbParameter.ParameterName = string.Create(CultureInfo.InvariantCulture, $"p{column}");
			dbParameter.Value = ConvertCell(row[column]) ?? DBNull.Value;
			_databaseOptions.ConfigureDbParameter?.Invoke(dbParameter);
			parameters.Add(dbParameter);
		}
	}

	/// <summary>Converts a value of a row as <see cref="ConvertJsonElement"/> does, so a step called directly binds what a dispatched one binds.</summary>
	private static object? ConvertCell(JsonNode? cell)
	{
		if (cell is null)
		{
			return null;
		}

		if (cell is JsonValue value && value.TryGetValue(out JsonElement element))
		{
			return ConvertJsonElement(element);
		}

		using JsonDocument document = JsonDocument.Parse(cell.ToJsonString());
		return ConvertJsonElement(document.RootElement);
	}

	/// <summary>One bulk insert in progress, and what its failure says about where it stopped.</summary>
	private sealed class BulkLoad(DbProviderFactory factory, DbConnection connection, string insert, JsonArray rows)
	{
		public DbProviderFactory Factory { get; } = factory;

		public DbConnection Connection { get; } = connection;

		public string Insert { get; } = insert;

		public JsonArray Rows { get; } = rows;

		public string Stage { get; set; } = "The bulk insert could not be started";

		public void FailsAt(int first, int last)
		{
			string which = first == last
				? string.Create(CultureInfo.InvariantCulture, $"Row {first + 1}")
				: string.Create(CultureInfo.InvariantCulture, $"Rows {first + 1} to {last + 1}");
			Stage = string.Create(CultureInfo.InvariantCulture, $"{which} of {Rows.Count} could not be inserted and nothing was inserted");
		}
	}
}
