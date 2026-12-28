// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Data.Internal;

/// <summary>
/// Provides database step implementations for workflows, supporting parameterized query, non-query, scalar, transaction, bulk insert and export execution.
/// </summary>
/// <remarks>
/// <para>
/// This implementation executes parameterized SQL commands with comprehensive OpenTelemetry telemetry tracking for monitoring and observability.
/// All database operations are provider-agnostic using <see cref="DbProviderFactory"/> and configured via <see cref="DatabaseOptions"/>.
/// </para>
/// <para>
/// Key features:
/// <list type="bullet">
///   <item>Parameterized query execution with automatic parameter binding and type conversion</item>
///   <item>OpenTelemetry metrics for operation counts, durations, and correlation tracking</item>
///   <item>Automatic exception handling with conversion to <see cref="StepFailureException"/> for workflow error recovery</item>
///   <item>Support for custom command and parameter configuration via <see cref="DatabaseOptions"/></item>
///   <item>Result set mapping to JSON nodes (<see cref="JsonArray"/>, <see cref="JsonNode"/>) for flexible data handling</item>
/// </list>
/// </para>
/// <para>
/// Exception handling:
/// All database exceptions are caught, logged, and re-thrown as <see cref="StepFailureException"/> to enable workflow
/// error handling and retry policies. The message of a failed command is kept. A failure to open the connection holds only the type and the SQL state
/// of the provider's error, since its message can quote the connection string, and so does a failed bulk insert or export, since the message can quote row values.
/// </para>
/// <para>
/// Telemetry:
/// The implementation tracks active operation counts (UpDownCounter) and execution durations (Histogram) for non-query, query,
/// and scalar operations. Each execution includes a unique correlation ID for distributed tracing.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Execute a non-query command with parameters
/// var response = await steps.ExecuteNonQueryV2Async(
///     "UPDATE Users SET IsActive = 0 WHERE LastLogin &lt; @cutoffDate",
///     new Dictionary&lt;string, object?&gt; { ["cutoffDate"] = DateTime.UtcNow.AddMonths(-6) },
///     CommandType.Text);
/// if (response.Code == StepCode.Success)
/// {
///     Console.WriteLine($"Rows affected: {response.Data}");
/// }
/// </code>
/// </example>
/// <seealso cref="IDatabaseSteps"/>
/// <seealso cref="DatabaseOptions"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.data.common.dbproviderfactory"/>
/// <seealso href="https://opentelemetry.io/docs/instrumentation/net/"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via reflection in workflow and used as the implementation of IDatabaseSteps, so it is not actually unused.")]
internal sealed partial class DatabaseSteps : IDatabaseSteps
{
	#region Meters
	/// <summary>
	/// Gets the meter instance for collecting telemetry metrics across all database operations.
	/// </summary>
	/// <value>
	/// A <see cref="Meter"/> instance tagged with the database provider name for correlation.
	/// </value>
	private readonly Meter _meterV1;
	#endregion

	#region Meter V1 Counters
	/// <summary>
	/// Gets the up-down counter for tracking the number of active non-query command executions.
	/// </summary>
	/// <value>
	/// An <see cref="UpDownCounter{T}"/> of <see langword="long"/> tracking concurrent non-query operations.
	/// </value>
	private readonly UpDownCounter<long> _nonQueryCountV1;

	/// <summary>
	/// Gets the histogram for recording non-query command execution durations.
	/// </summary>
	/// <value>
	/// A <see cref="Histogram{T}"/> of <see langword="double"/> measuring durations in milliseconds.
	/// </value>
	private readonly Histogram<double> _nonQueryDurationV1;

	/// <summary>
	/// Gets the up-down counter for tracking the number of active query executions.
	/// </summary>
	/// <value>
	/// An <see cref="UpDownCounter{T}"/> of <see langword="long"/> tracking concurrent query operations.
	/// </value>
	private readonly UpDownCounter<long> _queryCountV1;

	/// <summary>
	/// Gets the histogram for recording query execution durations.
	/// </summary>
	/// <value>
	/// A <see cref="Histogram{T}"/> of <see langword="double"/> measuring durations in milliseconds.
	/// </value>
	private readonly Histogram<double> _queryDurationV1;

	/// <summary>
	/// Gets the up-down counter for tracking the number of active scalar command executions.
	/// </summary>
	/// <value>
	/// An <see cref="UpDownCounter{T}"/> of <see langword="long"/> tracking concurrent scalar operations.
	/// </value>
	private readonly UpDownCounter<long> _scalarCountV1;

	/// <summary>
	/// Gets the histogram for recording scalar command execution durations.
	/// </summary>
	/// <value>
	/// A <see cref="Histogram{T}"/> of <see langword="double"/> measuring durations in milliseconds.
	/// </value>
	private readonly Histogram<double> _scalarDurationV1;

	/// <summary>
	/// Gets the up-down counter for tracking the number of active transactions.
	/// </summary>
	/// <value>
	/// An <see cref="UpDownCounter{T}"/> of <see langword="long"/> tracking concurrent transactions.
	/// </value>
	private readonly UpDownCounter<long> _transactionCountV1;

	/// <summary>
	/// Gets the histogram for recording transaction durations.
	/// </summary>
	/// <value>
	/// A <see cref="Histogram{T}"/> of <see langword="double"/> measuring durations in milliseconds.
	/// </value>
	private readonly Histogram<double> _transactionDurationV1;

	/// <summary>
	/// Gets the up-down counter for tracking the number of active bulk inserts.
	/// </summary>
	/// <value>
	/// An <see cref="UpDownCounter{T}"/> of <see langword="long"/> tracking concurrent bulk inserts.
	/// </value>
	private readonly UpDownCounter<long> _bulkInsertCountV1;

	/// <summary>
	/// Gets the histogram for recording bulk insert durations.
	/// </summary>
	/// <value>
	/// A <see cref="Histogram{T}"/> of <see langword="double"/> measuring durations in milliseconds.
	/// </value>
	private readonly Histogram<double> _bulkInsertDurationV1;

	/// <summary>
	/// Gets the up-down counter for tracking the number of active exports.
	/// </summary>
	/// <value>
	/// An <see cref="UpDownCounter{T}"/> of <see langword="long"/> tracking concurrent exports.
	/// </value>
	private readonly UpDownCounter<long> _exportCountV1;

	/// <summary>
	/// Gets the histogram for recording export durations.
	/// </summary>
	/// <value>
	/// A <see cref="Histogram{T}"/> of <see langword="double"/> measuring durations in milliseconds.
	/// </value>
	private readonly Histogram<double> _exportDurationV1;
	#endregion

	/// <summary>
	/// Gets the database configuration options containing provider name, connection string, and custom configuration actions.
	/// </summary>
	/// <value>
	/// A <see cref="DatabaseOptions"/> instance with database connection and command configuration.
	/// </value>
	private readonly DatabaseOptions _databaseOptions;

	/// <summary>
	/// Gets the logger for recording step execution details, errors, and diagnostic information.
	/// </summary>
	/// <value>
	/// An <see cref="ILogger{TCategoryName}"/> instance for <see cref="DatabaseSteps"/>.
	/// </value>
	private readonly ILogger<DatabaseSteps> _logger;

	/// <summary>
	/// Initializes a new instance of the <see cref="DatabaseSteps"/> class with required dependencies and telemetry instrumentation.
	/// </summary>
	/// <param name="databaseOptions">The database configuration options containing provider and connection settings.</param>
	/// <param name="logger">The logger instance for recording operation details and errors.</param>
	/// <param name="meterFactory">The optional meter factory for creating custom telemetry metrics. If <see langword="null"/>, uses <see cref="WorkflowInfrastructureMeter.Instance"/>.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <see cref="DatabaseOptions.MaxRows"/>, <see cref="DatabaseOptions.MaxBulkRows"/> or <see cref="DatabaseOptions.MaxExportBytes"/> is below 1.</exception>
	/// <remarks>
	/// <para>
	/// This constructor initializes the telemetry infrastructure by creating OpenTelemetry counters and histograms for tracking
	/// database operations. The meter is tagged with the database provider name for correlation and filtering.
	/// </para>
	/// <para>
	/// Telemetry metrics created:
	/// <list type="bullet">
	///   <item>step.db.execute.non_query.active - UpDownCounter for active non-query operations</item>
	///   <item>step.db.execute.non_query.duration - Histogram for non-query durations in milliseconds</item>
	///   <item>step.db.execute.query.active - UpDownCounter for active query operations</item>
	///   <item>step.db.execute.query.duration - Histogram for query durations in milliseconds</item>
	///   <item>step.db.execute.scalar.active - UpDownCounter for active scalar operations</item>
	///   <item>step.db.execute.scalar.duration - Histogram for scalar durations in milliseconds</item>
	///   <item>step.db.execute.transaction.active - UpDownCounter for active transactions</item>
	///   <item>step.db.execute.transaction.duration - Histogram for transaction durations in milliseconds</item>
	///   <item>step.db.execute.bulk_insert.active - UpDownCounter for active bulk inserts</item>
	///   <item>step.db.execute.bulk_insert.duration - Histogram for bulk insert durations in milliseconds</item>
	///   <item>step.db.execute.export.active - UpDownCounter for active exports</item>
	///   <item>step.db.execute.export.duration - Histogram for export durations in milliseconds</item>
	/// </list>
	/// </para>
	/// </remarks>
	public DatabaseSteps(
		DatabaseOptions databaseOptions,
		ILogger<DatabaseSteps> logger,
		IMeterFactory? meterFactory)
	{
		if (databaseOptions.MaxRows is < 1)
		{
			throw new ArgumentOutOfRangeException(nameof(databaseOptions), databaseOptions.MaxRows, "DatabaseOptions.MaxRows must be at least 1, or null for no limit.");
		}

		if (databaseOptions.MaxBulkRows is < 1)
		{
			throw new ArgumentOutOfRangeException(nameof(databaseOptions), databaseOptions.MaxBulkRows, "DatabaseOptions.MaxBulkRows must be at least 1, or null for no limit.");
		}

		if (databaseOptions.MaxExportBytes is < 1)
		{
			throw new ArgumentOutOfRangeException(nameof(databaseOptions), databaseOptions.MaxExportBytes, "DatabaseOptions.MaxExportBytes must be at least 1, or null for no limit.");
		}

		_databaseOptions = databaseOptions;
		_logger = logger;

		// Create meter instance with provider name tag for telemetry
		_meterV1 = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1", [new("db.provider", databaseOptions.ProviderName)]) ?? WorkflowInfrastructureMeter.Instance;
		_nonQueryCountV1 = _meterV1.CreateUpDownCounter<long>("step.db.execute.non_query.active");
		_queryCountV1 = _meterV1.CreateUpDownCounter<long>("step.db.execute.query.active");
		_scalarCountV1 = _meterV1.CreateUpDownCounter<long>("step.db.execute.scalar.active");
		_nonQueryDurationV1 = _meterV1.CreateHistogram<double>("step.db.execute.non_query.duration", "ms");
		_queryDurationV1 = _meterV1.CreateHistogram<double>("step.db.execute.query.duration", "ms");
		_scalarDurationV1 = _meterV1.CreateHistogram<double>("step.db.execute.scalar.duration", "ms");
		_transactionCountV1 = _meterV1.CreateUpDownCounter<long>("step.db.execute.transaction.active");
		_transactionDurationV1 = _meterV1.CreateHistogram<double>("step.db.execute.transaction.duration", "ms");
		_bulkInsertCountV1 = _meterV1.CreateUpDownCounter<long>("step.db.execute.bulk_insert.active");
		_bulkInsertDurationV1 = _meterV1.CreateHistogram<double>("step.db.execute.bulk_insert.duration", "ms");
		_exportCountV1 = _meterV1.CreateUpDownCounter<long>("step.db.execute.export.active");
		_exportDurationV1 = _meterV1.CreateHistogram<double>("step.db.execute.export.duration", "ms");
	}

	/// <summary>
	/// Retrieves the database provider factory for the specified provider invariant name.
	/// </summary>
	/// <param name="providerName">The invariant name of the database provider (e.g., "System.Data.SqlClient", "Npgsql").</param>
	/// <returns>
	/// A <see cref="DbProviderFactory"/> instance for creating provider-specific database objects.
	/// </returns>
	/// <exception cref="StepFailureException">
	/// Thrown when the database provider factory cannot be found or loaded for the specified provider name.
	/// </exception>
	/// <remarks>
	/// <para>
	/// This method uses <see cref="DbProviderFactories.TryGetFactory(string, out DbProviderFactory?)"/> to locate
	/// registered database providers. Providers must be registered in the application configuration or machine.config.
	/// </para>
	/// </remarks>
	private static DbProviderFactory GetDbProviderFactory(string providerName)
	{
		if (!DbProviderFactories.TryGetFactory(providerName, out DbProviderFactory? factory))
		{
			throw new StepFailureException($"Unable to get '{providerName}' DB provider factory.", failureDetails: null);
		}
		return factory!;
	}

	/// <inheritdoc/>
	/// <exception cref="StepFailureException">
	/// Thrown when a database error occurs, including connection failures, syntax errors, constraint violations, or timeout errors.
	/// A failure to open the connection does not hold the message of the provider.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// Thrown, unwrapped, when the <paramref name="cancellationToken"/> is canceled, so the dispatcher can tell an abort or attempt timeout from a step failure.
	/// </exception>
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The command text and its type come from the step input and are trusted: a workflow author runs it with the rights of the connection. Values go through the parameters.")]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Suppression justified: General exception handling is required for step reliability and workflow error reporting.")]
	public async Task<StepResponse<int>> ExecuteNonQueryV2Async(string command,
		Dictionary<string, object?>? parameters = null,
		CommandType commandType = CommandType.Text,
		CancellationToken cancellationToken = default)
	{
		// Get the provider factory and increment active counter
		DbProviderFactory factory = GetDbProviderFactory(_databaseOptions.ProviderName);
		_nonQueryCountV1.Add(1);
		long startTimestamp = Stopwatch.GetTimestamp();
		try
		{
			// Create and open the database connection
			DbConnection connection = factory.CreateConnection()!;
			await using (connection.ConfigureAwait(false))
			{
				await OpenWithoutSecretsAsync(connection, cancellationToken).ConfigureAwait(false);

				// Create and configure the command
				DbCommand dbCommand = connection.CreateCommand();
				await using (dbCommand.ConfigureAwait(false))
				{
					dbCommand.CommandText = command;
					dbCommand.CommandType = commandType;

					if (parameters is not null)
					{
						// Add parameters to the command if provided
						foreach (KeyValuePair<string, object?> param in parameters)
						{
							DbParameter dbParameter = dbCommand.CreateParameter();
							dbParameter.ParameterName = param.Key;
							dbParameter.Value = ConvertParameterType(param.Value) ?? DBNull.Value;
							_databaseOptions.ConfigureDbParameter?.Invoke(dbParameter);
							dbCommand.Parameters.Add(dbParameter);
						}
					}

					if (_databaseOptions.CommandTimeout is { } commandTimeout)
					{
						dbCommand.CommandTimeout = (int)commandTimeout.TotalSeconds;
					}

					_databaseOptions.ConfigureDbCommand?.Invoke(dbCommand);

					// Execute the non-query command and return the result
					int result = await dbCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
					return new StepResponse<int>() { Code = StepCode.Success, Data = result };
				}
			}
		}
		// A cancellation requested through the step's own token is the dispatcher's signal (a lost lease, a pump abort or an
		// attempt timeout) and must reach it as a cancellation, not as a step failure. The filter keeps a timeout that did not
		// come from that token (for example the provider's own command timeout) a genuine step failure.
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		// A StepFailureException is passed on as it is: the one of a failed open is logged already, without the text of the provider
		catch (Exception ex) when (ex is not StepFailureException)
		{
			// Log exception and rethrow as step failure
			_logger.LogException(ex.Message, ex);
			throw new StepFailureException(ex.Message, ex);
		}
		finally
		{
			// Decrement active counter and record execution duration
			_nonQueryCountV1.Add(-1);
			TimeSpan durationTime = Stopwatch.GetElapsedTime(startTimestamp, Stopwatch.GetTimestamp());
			_nonQueryDurationV1.Record(durationTime.TotalMilliseconds);
		}
	}

	/// <inheritdoc/>
	/// <exception cref="StepFailureException">
	/// Thrown when a database error occurs, including connection failures, syntax errors, or timeout errors, or when the result has more rows than <see cref="DatabaseOptions.MaxRows"/>.
	/// A failure to open the connection does not hold the message of the provider.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// Thrown, unwrapped, when the <paramref name="cancellationToken"/> is canceled, so the dispatcher can tell an abort or attempt timeout from a step failure.
	/// </exception>
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The command text and its type come from the step input and are trusted: a workflow author runs it with the rights of the connection. Values go through the parameters.")]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Suppression justified: General exception handling is required for step reliability and workflow error reporting.")]
	public async Task<StepResponse<JsonArray>> ExecuteQueryV2Async(string command,
		Dictionary<string, object?>? parameters = null,
		CommandType commandType = CommandType.Text,
		CancellationToken cancellationToken = default)
	{
		// Get the provider factory and increment active counter
		DbProviderFactory factory = GetDbProviderFactory(_databaseOptions.ProviderName);
		_queryCountV1.Add(1);
		long startTimestamp = Stopwatch.GetTimestamp();
		try
		{
			// Create and open the database connection
			DbConnection connection = factory.CreateConnection()!;
			await using (connection.ConfigureAwait(false))
			{
				await OpenWithoutSecretsAsync(connection, cancellationToken).ConfigureAwait(false);

				// Create and configure the command
				DbCommand dbCommand = connection.CreateCommand();
				await using (dbCommand.ConfigureAwait(false))
				{
					dbCommand.CommandText = command;
					dbCommand.CommandType = commandType;

					if (parameters is not null)
					{
						// Add parameters to the command if provided
						foreach (KeyValuePair<string, object?> param in parameters)
						{
							DbParameter dbParameter = dbCommand.CreateParameter();
							dbParameter.ParameterName = param.Key;
							dbParameter.Value = ConvertParameterType(param.Value) ?? DBNull.Value;
							_databaseOptions.ConfigureDbParameter?.Invoke(dbParameter);
							dbCommand.Parameters.Add(dbParameter);
						}
					}

					if (_databaseOptions.CommandTimeout is { } commandTimeout)
					{
						dbCommand.CommandTimeout = (int)commandTimeout.TotalSeconds;
					}

					_databaseOptions.ConfigureDbCommand?.Invoke(dbCommand);

					// Execute the query and get the data reader
					DbDataReader result = await dbCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

					await using (result.ConfigureAwait(false))
					{
						// Get column schema for building result objects
						ReadOnlyCollection<DbColumn> columns = await result.GetColumnSchemaAsync(cancellationToken).ConfigureAwait(false);
						List<string> columnNames = columns.Select(a => a.ColumnName).ToList();

						JsonArray rows = [];
						// Read each row and build a JsonObject for each result
						while (await result.ReadAsync(cancellationToken).ConfigureAwait(false))
						{
							// One row past the limit shows that the result is too large; fail rather than hand back a part of it
							if (rows.Count == _databaseOptions.MaxRows)
							{
								throw new InvalidOperationException($"The query returned more rows than {nameof(DatabaseOptions)}.{nameof(DatabaseOptions.MaxRows)} ({_databaseOptions.MaxRows}).");
							}

							JsonObject row = [];
							foreach (string column in columnNames)
							{
								row.Add(column, ToJsonNode(result[column]));
							}

							rows.Add(row);
						}

						// Return the results as a JsonArray
						return new StepResponse<JsonArray>() { Code = StepCode.Success, Data = rows };
					}
				}
			}
		}
		// A cancellation requested through the step's own token is the dispatcher's signal (a lost lease, a pump abort or an
		// attempt timeout) and must reach it as a cancellation, not as a step failure. The filter keeps a timeout that did not
		// come from that token (for example the provider's own command timeout) a genuine step failure.
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		// A StepFailureException is passed on as it is: the one of a failed open is logged already, without the text of the provider
		catch (Exception ex) when (ex is not StepFailureException)
		{
			// Log exception and rethrow as step failure
			_logger.LogException(ex.Message, ex);
			throw new StepFailureException(ex.Message, ex);
		}
		finally
		{
			// Decrement active counter and record execution duration
			_queryCountV1.Add(-1);
			TimeSpan durationTime = Stopwatch.GetElapsedTime(startTimestamp, Stopwatch.GetTimestamp());
			_queryDurationV1.Record(durationTime.TotalMilliseconds);
		}
	}

	/// <inheritdoc/>
	/// <exception cref="StepFailureException">
	/// Thrown when a database error occurs, including connection failures, syntax errors, or timeout errors.
	/// A failure to open the connection does not hold the message of the provider.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// Thrown, unwrapped, when the <paramref name="cancellationToken"/> is canceled, so the dispatcher can tell an abort or attempt timeout from a step failure.
	/// </exception>
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The command text and its type come from the step input and are trusted: a workflow author runs it with the rights of the connection. Values go through the parameters.")]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Suppression justified: General exception handling is required for step reliability and workflow error reporting.")]
	public async Task<StepResponse<JsonNode>> ExecuteScalarV2Async(string command,
		Dictionary<string, object?>? parameters = null,
		CommandType commandType = CommandType.Text,
		CancellationToken cancellationToken = default)
	{
		// Get the provider factory and increment active counter
		DbProviderFactory factory = GetDbProviderFactory(_databaseOptions.ProviderName);
		_scalarCountV1.Add(1);
		long startTimestamp = Stopwatch.GetTimestamp();
		try
		{
			// Create and open the database connection
			DbConnection connection = factory.CreateConnection()!;
			await using (connection.ConfigureAwait(false))
			{
				await OpenWithoutSecretsAsync(connection, cancellationToken).ConfigureAwait(false);

				// Create and configure the command
				DbCommand dbCommand = connection.CreateCommand();
				await using (dbCommand.ConfigureAwait(false))
				{
					dbCommand.CommandText = command;
					dbCommand.CommandType = commandType;

					if (parameters is not null)
					{
						// Add parameters to the command if provided
						foreach (KeyValuePair<string, object?> param in parameters)
						{
							DbParameter dbParameter = dbCommand.CreateParameter();
							dbParameter.ParameterName = param.Key;
							dbParameter.Value = ConvertParameterType(param.Value) ?? DBNull.Value;
							_databaseOptions.ConfigureDbParameter?.Invoke(dbParameter);
							dbCommand.Parameters.Add(dbParameter);
						}
					}

					if (_databaseOptions.CommandTimeout is { } commandTimeout)
					{
						dbCommand.CommandTimeout = (int)commandTimeout.TotalSeconds;
					}

					_databaseOptions.ConfigureDbCommand?.Invoke(dbCommand);

					// Execute the scalar command and get the result
					object? result = await dbCommand.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);

					// Return the result as a JsonNode (null if no result)
					return new StepResponse<JsonNode> { Code = StepCode.Success, Data = ToJsonNode(result) };
				}
			}
		}
		// A cancellation requested through the step's own token is the dispatcher's signal (a lost lease, a pump abort or an
		// attempt timeout) and must reach it as a cancellation, not as a step failure. The filter keeps a timeout that did not
		// come from that token (for example the provider's own command timeout) a genuine step failure.
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		// A StepFailureException is passed on as it is: the one of a failed open is logged already, without the text of the provider
		catch (Exception ex) when (ex is not StepFailureException)
		{
			// Log exception and rethrow as step failure
			_logger.LogException(ex.Message, ex);
			throw new StepFailureException(ex.Message, ex);
		}
		finally
		{
			// Decrement active counter and record execution duration
			_scalarCountV1.Add(-1);
			TimeSpan durationTime = Stopwatch.GetElapsedTime(startTimestamp, Stopwatch.GetTimestamp());
			_scalarDurationV1.Record(durationTime.TotalMilliseconds);
		}
	}
}
