// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Data.Internal;

internal sealed partial class DatabaseSteps
{
	/// <inheritdoc/>
	/// <exception cref="OperationCanceledException">
	/// Thrown, unwrapped, when the <paramref name="cancellationToken"/> is canceled, so the dispatcher can tell an abort or attempt timeout from a step failure.
	/// </exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Suppression justified: General exception handling is required for step reliability and workflow error reporting.")]
	public async Task<StepResponse<DatabaseTransactionResultV1>> ExecuteTransactionV1Async(IReadOnlyList<DatabaseStatementV1> statements,
		IsolationLevel? isolation = null,
		CancellationToken cancellationToken = default)
	{
		ValidateStatements(statements);

		DbProviderFactory factory = GetDbProviderFactory(_databaseOptions.ProviderName);
		_transactionCountV1.Add(1);
		long startTimestamp = Stopwatch.GetTimestamp();
		try
		{
			DbConnection connection = factory.CreateConnection()!;
			await using (connection.ConfigureAwait(false))
			{
				await OpenWithoutSecretsAsync(connection, cancellationToken).ConfigureAwait(false);
				DatabaseTransactionResultV1 result = await RunInTransactionAsync(connection, statements, isolation, cancellationToken).ConfigureAwait(false);
				return new StepResponse<DatabaseTransactionResultV1>() { Code = StepCode.Success, Data = result };
			}
		}
		finally
		{
			_transactionCountV1.Add(-1);
			_transactionDurationV1.Record(Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds);
		}
	}

	/// <summary>Refuses a missing statement or command before a connection is opened.</summary>
	private static void ValidateStatements(IReadOnlyList<DatabaseStatementV1> statements)
	{
		if (statements is not { Count: > 0 })
		{
			throw new StepFailureException("Database/Transaction needs at least one statement.", failureDetails: null);
		}

		for (int index = 0; index < statements.Count; index++)
		{
			if (string.IsNullOrWhiteSpace(statements[index]?.Command))
			{
				throw new StepFailureException(string.Create(CultureInfo.InvariantCulture, $"Statement {index + 1} of {statements.Count} has no command."), failureDetails: null);
			}
		}
	}

	/// <summary>
	/// Opens the connection. A provider can quote the connection string, password included, in the message of a failure here, so the failure holds neither that
	/// message nor the exception.
	/// </summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Suppression justified: whatever the provider throws may hold a part of the connection string.")]
	private async Task OpenWithoutSecretsAsync(DbConnection connection, CancellationToken cancellationToken)
	{
		try
		{
			connection.ConnectionString = _databaseOptions.ConnectionString;
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex)
		{
			string state = ex is DbException { SqlState: { } sqlState } ? $", SQLSTATE {sqlState}" : string.Empty;
			StepFailureException failure = new($"The database connection could not be opened ({ex.GetType().Name}{state}).", failureDetails: null);
			_logger.LogException(failure.Message, failure);
			throw failure;
		}
	}

	/// <summary>Runs the statements in one transaction. Leaving the transaction without a commit rolls it back.</summary>
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The command texts and their types come from the step input and are trusted: a workflow author runs them with the rights of the connection. Values go through the parameters.")]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Suppression justified: General exception handling is required for step reliability and workflow error reporting.")]
	private async Task<DatabaseTransactionResultV1> RunInTransactionAsync(DbConnection connection,
		IReadOnlyList<DatabaseStatementV1> statements,
		IsolationLevel? isolation,
		CancellationToken cancellationToken)
	{
		// What the failure message says about where the transaction stopped.
		string stage = "The transaction could not be started";
		try
		{
			DbTransaction transaction = isolation is { } level
				? await connection.BeginTransactionAsync(level, cancellationToken).ConfigureAwait(false)
				: await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
			await using (transaction.ConfigureAwait(false))
			{
				List<int> rowsAffected = new(statements.Count);
				bool skipped = false;
				for (int index = 0; index < statements.Count && !skipped; index++)
				{
					DatabaseStatementV1 statement = statements[index];
					stage = string.Create(CultureInfo.InvariantCulture, $"Statement {index + 1} of {statements.Count} failed and the transaction was rolled back");

					DbCommand dbCommand = connection.CreateCommand();
					await using (dbCommand.ConfigureAwait(false))
					{
						dbCommand.Transaction = transaction;
						dbCommand.CommandText = statement.Command;
						dbCommand.CommandType = statement.CommandType;

						foreach (KeyValuePair<string, object?> param in statement.Parameters ?? [])
						{
							DbParameter dbParameter = dbCommand.CreateParameter();
							dbParameter.ParameterName = param.Key;
							dbParameter.Value = ConvertParameterType(param.Value) ?? DBNull.Value;
							_databaseOptions.ConfigureDbParameter?.Invoke(dbParameter);
							dbCommand.Parameters.Add(dbParameter);
						}

						if (_databaseOptions.CommandTimeout is { } commandTimeout)
						{
							dbCommand.CommandTimeout = (int)commandTimeout.TotalSeconds;
						}

						_databaseOptions.ConfigureDbCommand?.Invoke(dbCommand);

						int affected = await dbCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

						// A guard that cannot report a row count would never fire, and a retry would repeat what follows it.
						if (statement.SkipRestIfNoRows && affected < 0)
						{
							throw new InvalidOperationException($"{nameof(DatabaseStatementV1.SkipRestIfNoRows)} needs a statement that reports the number of rows it changed.");
						}

						rowsAffected.Add(affected);
						skipped = statement.SkipRestIfNoRows && affected == 0;
					}
				}

				stage = "The transaction could not be committed";
				await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
				return new DatabaseTransactionResultV1(rowsAffected, skipped);
			}
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex)
		{
			string message = $"{stage}: {ex.Message}";
			_logger.LogException(message, ex);
			throw new StepFailureException(message, ex);
		}
	}
}
