// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Data.Internal;

/// <summary>
/// Provides database step implementations for workflows, supporting parameterized query, non-query, and scalar command execution.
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
/// error handling and retry policies. Network timeouts, connection failures, and SQL errors are all handled consistently.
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
internal sealed class DatabaseSteps : IDatabaseSteps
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
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <see cref="DatabaseOptions.MaxRows"/> is below 1.</exception>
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
				connection.ConnectionString = _databaseOptions.ConnectionString;
				await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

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
		catch (Exception ex)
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
				connection.ConnectionString = _databaseOptions.ConnectionString;
				await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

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
		catch (Exception ex)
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
				connection.ConnectionString = _databaseOptions.ConnectionString;
				await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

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
		catch (Exception ex)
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

	/// <summary>
	/// Converts parameter values to appropriate database types, handling special cases like JSON arrays.
	/// </summary>
	/// <param name="paramValue">The parameter value to convert.</param>
	/// <returns>
	/// The converted parameter value, or <see langword="null"/> if the input is <see langword="null"/>.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Two JSON shapes reach this method. A caller that hands the step a <see cref="Dictionary{TKey, TValue}"/>
	/// in-process keeps whatever it put in it, so a JSON array arrives as a <see cref="JsonArray"/>. A caller that
	/// schedules the step through the worker does not: the argument list is serialized and rehydrated, and
	/// <see cref="Dictionary{TKey, TValue}"/> of <see cref="object"/> rehydrates every value as a
	/// <see cref="JsonElement"/> regardless of what it was. Both shapes are handled, so the same step behaves
	/// identically whether it is called directly or dispatched.
	/// </para>
	/// <para>
	/// Empty JSON arrays are converted to empty string arrays, since an empty array carries no element to infer a
	/// type from. The element type is chosen from the first element's <see cref="JsonValueKind"/> rather than by
	/// calling <see cref="JsonSerializer.Deserialize(JsonNode, Type, JsonSerializerOptions)"/> with a constructed
	/// <see cref="List{T}"/> type: that overload is annotated as requiring unreferenced and dynamic code, which
	/// this assembly cannot use because it is built AOT-compatible.
	/// </para>
	/// </remarks>
	private static object? ConvertParameterType(object? paramValue)
	{
		if (paramValue is null)
		{
			return null;
		}

		if (paramValue is JsonElement jsonElement)
		{
			return ConvertJsonElement(jsonElement);
		}

		if (paramValue is JsonArray jsonArray)
		{
			if (jsonArray.Count == 0)
			{
				return Array.Empty<string>();
			}

			return jsonArray[0]?.GetValueKind() switch
			{
				JsonValueKind.True or JsonValueKind.False => jsonArray.Select(element => element!.GetValue<bool>()).ToList(),
				JsonValueKind.Number when jsonArray[0]!.AsValue().TryGetValue(out long _) => jsonArray.Select(element => element!.GetValue<long>()).ToList(),
				JsonValueKind.Number => jsonArray.Select(element => element!.GetValue<double>()).ToList(),
				_ => jsonArray.Select(element => element?.ToString()).ToList(),
			};
		}

		return paramValue;
	}

	/// <summary>
	/// Converts a <see cref="JsonElement"/> parameter value — the shape every value of a dispatched step's
	/// <see cref="Dictionary{TKey, TValue}"/> argument takes — into the CLR value a <see cref="DbParameter"/> binds.
	/// </summary>
	/// <param name="element">The JSON element to convert.</param>
	/// <returns>
	/// The converted value, or <see langword="null"/> for a JSON null. Objects and any other unrecognized kind fall
	/// back to their raw JSON text, which lets a provider bind them to a native JSON column.
	/// </returns>
	private static object? ConvertJsonElement(JsonElement element) => element.ValueKind switch
	{
		JsonValueKind.Null or JsonValueKind.Undefined => null,
		JsonValueKind.True or JsonValueKind.False => element.GetBoolean(),
		JsonValueKind.String => element.GetString(),
		JsonValueKind.Number => element.TryGetInt64(out long integral) ? (object)integral : element.GetDouble(),
		JsonValueKind.Array => ConvertJsonElementArray(element),
		_ => element.GetRawText(),
	};

	/// <summary>
	/// Converts a JSON array <see cref="JsonElement"/> into a strongly-typed list, mirroring the
	/// <see cref="JsonArray"/> branch of <see cref="ConvertParameterType"/> so a dispatched step binds array
	/// parameters exactly as an in-process call does.
	/// </summary>
	/// <param name="element">The JSON array to convert.</param>
	/// <returns>A list whose element type is inferred from the array's first element, or an empty string array.</returns>
	private static object ConvertJsonElementArray(JsonElement element)
	{
		if (element.GetArrayLength() == 0)
		{
			return Array.Empty<string>();
		}

		JsonElement first = element[0];

		return first.ValueKind switch
		{
			JsonValueKind.True or JsonValueKind.False => element.EnumerateArray().Select(item => item.GetBoolean()).ToList(),
			JsonValueKind.Number when first.TryGetInt64(out long _) => element.EnumerateArray().Select(item => item.GetInt64()).ToList(),
			JsonValueKind.Number => element.EnumerateArray().Select(item => item.GetDouble()).ToList(),
			_ => element.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() : item.GetRawText()).ToList(),
		};
	}

	/// <summary>
	/// Converts a single value read from a <see cref="DbDataReader"/> into the JSON node that represents it in a
	/// result set.
	/// </summary>
	/// <param name="value">The raw provider value, which may be <see langword="null"/> or <see cref="DBNull"/>.</param>
	/// <returns>The JSON representation of <paramref name="value"/>, or <see langword="null"/> for a SQL null.</returns>
	/// <remarks>
	/// <para>
	/// The conversion is an explicit type switch rather than a reflection-based serialization call because this
	/// assembly is built AOT-compatible and a provider value's type is only known at run time:
	/// <see cref="JsonSerializer.SerializeToNode(object?, Type, JsonSerializerOptions?)"/> is annotated as
	/// requiring unreferenced and dynamic code. Every branch below resolves to a <see cref="JsonValue"/> factory
	/// overload that is safe under trimming.
	/// </para>
	/// <para>
	/// Binary columns become base64 text and any type outside the switch becomes its invariant-culture string
	/// form, so an unexpected provider type degrades to readable JSON rather than throwing mid-result-set.
	/// </para>
	/// </remarks>
	private static JsonNode? ToJsonNode(object? value) => value switch
	{
		null or DBNull => null,
		bool typed => JsonValue.Create(typed),
		byte typed => JsonValue.Create(typed),
		sbyte typed => JsonValue.Create(typed),
		short typed => JsonValue.Create(typed),
		ushort typed => JsonValue.Create(typed),
		int typed => JsonValue.Create(typed),
		uint typed => JsonValue.Create(typed),
		long typed => JsonValue.Create(typed),
		ulong typed => JsonValue.Create(typed),
		float typed => JsonValue.Create(typed),
		double typed => JsonValue.Create(typed),
		decimal typed => JsonValue.Create(typed),
		char typed => JsonValue.Create(typed),
		string typed => JsonValue.Create(typed),
		Guid typed => JsonValue.Create(typed),
		DateTime typed => JsonValue.Create(typed),
		DateTimeOffset typed => JsonValue.Create(typed),
		byte[] typed => JsonValue.Create(Convert.ToBase64String(typed)),
		JsonElement typed => JsonNode.Parse(typed.GetRawText()),
		_ => JsonValue.Create(Convert.ToString(value, CultureInfo.InvariantCulture)),
	};
}
