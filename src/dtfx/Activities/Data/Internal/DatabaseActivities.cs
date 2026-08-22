// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Data.Internal;

/// <summary>
/// Provides database activity implementations for DTFx orchestrations, supporting parameterized query, non-query, and scalar command execution.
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
///   <item>Automatic exception handling with conversion to <see cref="DurableTaskFailureException"/> for orchestration error recovery</item>
///   <item>Support for custom command and parameter configuration via <see cref="DatabaseOptions"/></item>
///   <item>An optional bound on the rows a query returns (<see cref="DatabaseOptions.MaxRows"/>)</item>
///   <item>Result set mapping to JSON tokens (<see cref="JArray"/>, <see cref="JToken"/>) for flexible data handling</item>
/// </list>
/// </para>
/// <para>
/// Exception handling:
/// All database exceptions are caught, logged, and re-thrown as <see cref="DurableTaskFailureException"/> to enable DTFx orchestration
/// error handling and retry policies. Network timeouts, connection failures, and SQL errors are all handled consistently.
/// </para>
/// <para>
/// Telemetry:
/// The implementation tracks active operation counts (UpDownCounter) and execution durations (Histogram) for non-query, query,
/// and scalar operations. No instrument carries a per-execution identifier as a tag: such a value is unbounded, so it would mint a new
/// metric series on every call; the only tag is the database provider name, which is bounded and set on every instrument, and on the
/// meter when a meter factory creates it.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Execute a non-query command with parameters
/// ActivityResponse&lt;int&gt; response = await activities.ExecuteNonQueryV2Async(
///     "UPDATE Users SET IsActive = 0 WHERE LastLogin &lt; @cutoffDate",
///     new Dictionary&lt;string, object?&gt; { ["cutoffDate"] = DateTime.UtcNow.AddMonths(-6) },
///     CommandType.Text);
/// if (response.Code == ActivityCode.Success)
/// {
///     Console.WriteLine($"Rows affected: {response.Data}");
/// }
/// </code>
/// </example>
/// <seealso cref="IDatabaseActivities"/>
/// <seealso cref="DatabaseOptions"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.data.common.dbproviderfactory"/>
/// <seealso href="https://opentelemetry.io/docs/instrumentation/net/"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via reflection in DTFx orchestration and used as the implementation of IDatabaseActivities, so it is not actually unused.")]
internal sealed class DatabaseActivities : IDatabaseActivities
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
	/// Gets the logger for recording activity execution details, errors, and diagnostic information.
	/// </summary>
	/// <value>
	/// An <see cref="ILogger{TCategoryName}"/> instance for <see cref="DatabaseActivities"/>.
	/// </value>
	private readonly ILogger<DatabaseActivities> _logger;

	/// <summary>
	/// Initializes a new instance of the <see cref="DatabaseActivities"/> class with required dependencies and telemetry instrumentation.
	/// </summary>
	/// <param name="databaseOptions">The database configuration options containing provider and connection settings.</param>
	/// <param name="logger">The logger instance for recording operation details and errors.</param>
	/// <param name="meterFactory">The optional meter factory for creating custom telemetry metrics. If <see langword="null"/>, uses <see cref="DTFxMeter.Instance"/>.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <see cref="DatabaseOptions.MaxRows"/> is below 1.</exception>
	/// <remarks>
	/// <para>
	/// This constructor initializes the telemetry infrastructure by creating OpenTelemetry counters and histograms for tracking
	/// database operations. Every instrument is tagged with the database provider name for correlation and filtering, and so is the meter
	/// that a meter factory creates; the shared fallback meter carries no tag of its own.
	/// </para>
	/// <para>
	/// Telemetry metrics created:
	/// <list type="bullet">
	///   <item>activity.db.execute.non_query.active - UpDownCounter for active non-query operations</item>
	///   <item>activity.db.execute.non_query.duration - Histogram for non-query durations in milliseconds</item>
	///   <item>activity.db.execute.query.active - UpDownCounter for active query operations</item>
	///   <item>activity.db.execute.query.duration - Histogram for query durations in milliseconds</item>
	///   <item>activity.db.execute.scalar.active - UpDownCounter for active scalar operations</item>
	///   <item>activity.db.execute.scalar.duration - Histogram for scalar durations in milliseconds</item>
	/// </list>
	/// </para>
	/// </remarks>
	public DatabaseActivities(
		DatabaseOptions databaseOptions,
		ILogger<DatabaseActivities> logger,
		IMeterFactory? meterFactory)
	{
		if (databaseOptions.MaxRows is < 1)
		{
			throw new ArgumentOutOfRangeException(nameof(databaseOptions), databaseOptions.MaxRows, "DatabaseOptions.MaxRows must be at least 1, or null for no limit.");
		}

		_databaseOptions = databaseOptions;
		_logger = logger;

		// The provider name is the only tag (bounded); never tag a measurement with a per-call identifier. The instruments carry it
		// too, because the shared fallback meter has no tags of its own
		KeyValuePair<string, object?>[] tags = [new("db.provider", databaseOptions.ProviderName)];
		_meterV1 = meterFactory?.Create(DTFxMeter.METER_NAME, "V1", tags) ?? DTFxMeter.Instance;
		_nonQueryCountV1 = _meterV1.CreateUpDownCounter<long>("activity.db.execute.non_query.active", unit: null, description: null, tags);
		_queryCountV1 = _meterV1.CreateUpDownCounter<long>("activity.db.execute.query.active", unit: null, description: null, tags);
		_scalarCountV1 = _meterV1.CreateUpDownCounter<long>("activity.db.execute.scalar.active", unit: null, description: null, tags);
		_nonQueryDurationV1 = _meterV1.CreateHistogram<double>("activity.db.execute.non_query.duration", "ms", description: null, tags);
		_queryDurationV1 = _meterV1.CreateHistogram<double>("activity.db.execute.query.duration", "ms", description: null, tags);
		_scalarDurationV1 = _meterV1.CreateHistogram<double>("activity.db.execute.scalar.duration", "ms", description: null, tags);
	}

	/// <summary>
	/// Retrieves the database provider factory for the specified provider invariant name.
	/// </summary>
	/// <param name="providerName">The invariant name of the database provider (e.g., "System.Data.SqlClient", "Npgsql").</param>
	/// <returns>
	/// A <see cref="DbProviderFactory"/> instance for creating provider-specific database objects.
	/// </returns>
	/// <exception cref="InvalidOperationException">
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
			throw new InvalidOperationException($"Unable to get '{providerName}' DB provider factory.");
		}
		return factory!;
	}

	/// <summary>
	/// Reads the names of the columns of a result set and checks that each can be a property name of the row objects.
	/// </summary>
	/// <param name="columns">The column schema of the result set.</param>
	/// <returns>The column names, in column order.</returns>
	/// <exception cref="InvalidOperationException">A column has no name, or two columns have the same name.</exception>
	private static string[] GetColumnNames(ReadOnlyCollection<DbColumn> columns)
	{
		string[] names = new string[columns.Count];
		HashSet<string> seen = new(StringComparer.Ordinal);
		for (int ordinal = 0; ordinal < names.Length; ordinal++)
		{
			string name = columns[ordinal].ColumnName;
			if (string.IsNullOrWhiteSpace(name))
			{
				throw new InvalidOperationException($"Column {ordinal + 1} of the result set has no name; give it an alias, for example SELECT 1 + 1 AS total.");
			}

			if (!seen.Add(name))
			{
				throw new InvalidOperationException($"The result set returns the column '{name}' more than once; give each column of the query a unique alias, for example SELECT a.id AS a_id, b.id AS b_id.");
			}

			names[ordinal] = name;
		}

		return names;
	}

	/// <inheritdoc/>
	/// <exception cref="DurableTaskFailureException">
	/// Thrown when a database error occurs, including connection failures, syntax errors, constraint violations, or timeout errors.
	/// </exception>
	public Task<ActivityResponse<int>> ExecuteNonQueryV2Async(string command,
		Dictionary<string, object?>? parameters = null,
		CommandType commandType = CommandType.Text)
		=> ExecuteAsync(command, parameters, commandType, _nonQueryCountV1, _nonQueryDurationV1,
			static dbCommand => dbCommand.ExecuteNonQueryAsync());

	/// <inheritdoc/>
	/// <exception cref="DurableTaskFailureException">
	/// Thrown when a database error occurs, including connection failures, syntax errors, or timeout errors, or when the result has more rows than <see cref="DatabaseOptions.MaxRows"/>.
	/// </exception>
	public Task<ActivityResponse<JArray>> ExecuteQueryV2Async(string command,
		Dictionary<string, object?>? parameters = null,
		CommandType commandType = CommandType.Text)
		=> ExecuteAsync(command, parameters, commandType, _queryCountV1, _queryDurationV1,
			dbCommand => ReadRowsAsync(dbCommand, _databaseOptions.MaxRows));

	/// <inheritdoc/>
	/// <exception cref="DurableTaskFailureException">
	/// Thrown when a database error occurs, including connection failures, syntax errors, or timeout errors.
	/// </exception>
	public Task<ActivityResponse<JToken>> ExecuteScalarV2Async(string command,
		Dictionary<string, object?>? parameters = null,
		CommandType commandType = CommandType.Text)
		=> ExecuteAsync<JToken>(command, parameters, commandType, _scalarCountV1, _scalarDurationV1,
			static async dbCommand => await dbCommand.ExecuteScalarAsync().ConfigureAwait(false) is { } result ? JToken.FromObject(result) : null);

	/// <summary>
	/// Opens a connection, creates the command, binds its parameters, runs it and reports the run, the same way for every activity.
	/// </summary>
	/// <typeparam name="TResult">The type of the data of the response.</typeparam>
	/// <param name="command">The command text.</param>
	/// <param name="parameters">The parameters of the command, or <see langword="null"/> for none.</param>
	/// <param name="commandType">The command type.</param>
	/// <param name="activeCount">The counter of the runs in progress.</param>
	/// <param name="duration">The histogram of the run durations.</param>
	/// <param name="run">Runs the configured command and builds the data of the response.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a successful response with the data <paramref name="run"/> built.</returns>
	/// <exception cref="DurableTaskFailureException">
	/// Thrown when anything fails, from finding the provider to reading the result; the failure is logged first.
	/// </exception>
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The command text and its type come from the orchestration input and are trusted: an orchestration runs it with the rights of the connection. Values go through the parameters.")]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Suppression justified: General exception handling is required for DTFx activity reliability and orchestration error reporting.")]
	private async Task<ActivityResponse<TResult>> ExecuteAsync<TResult>(string command,
		Dictionary<string, object?>? parameters,
		CommandType commandType,
		UpDownCounter<long> activeCount,
		Histogram<double> duration,
		Func<DbCommand, Task<TResult?>> run)
		where TResult : notnull
	{
		activeCount.Add(1);
		long startTimestamp = Stopwatch.GetTimestamp();
		try
		{
			// Create and open the database connection
			DbConnection connection = GetDbProviderFactory(_databaseOptions.ProviderName).CreateConnection()!;
			await using (connection.ConfigureAwait(false))
			{
				connection.ConnectionString = _databaseOptions.ConnectionString;
				await connection.OpenAsync().ConfigureAwait(false);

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
							dbParameter.Value = ConvertParameterType(param.Value, _databaseOptions.ParseDateParameters) ?? DBNull.Value;
							_databaseOptions.ConfigureDbParameter?.Invoke(dbParameter);
							dbCommand.Parameters.Add(dbParameter);
						}
					}

					_databaseOptions.ConfigureDbCommand?.Invoke(dbCommand);

					TResult? data = await run(dbCommand).ConfigureAwait(false);
					return new ActivityResponse<TResult> { Code = ActivityCode.Success, Data = data };
				}
			}
		}
		catch (Exception ex)
		{
			// Log exception and rethrow as durable task failure
			_logger.LogException(ex.Message, ex);
			throw new DurableTaskFailureException(ex.Message, ex);
		}
		finally
		{
			// Decrement active counter and record execution duration
			activeCount.Add(-1);
			TimeSpan durationTime = Stopwatch.GetElapsedTime(startTimestamp, Stopwatch.GetTimestamp());
			duration.Record(durationTime.TotalMilliseconds);
		}
	}

	/// <summary>
	/// Runs a query and maps every row of its result to a JSON object.
	/// </summary>
	/// <param name="dbCommand">The command to run.</param>
	/// <param name="maxRows">The largest number of rows the result may have, or <see langword="null"/> for no limit.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns one object per row, keyed by column name.</returns>
	/// <exception cref="InvalidOperationException">A column has no name, two columns have the same name, or the result has more than <paramref name="maxRows"/> rows.</exception>
	private static async Task<JArray?> ReadRowsAsync(DbCommand dbCommand, int? maxRows)
	{
		// Execute the query and get the data reader
		DbDataReader result = await dbCommand.ExecuteReaderAsync().ConfigureAwait(false);

		await using (result.ConfigureAwait(false))
		{
			// Get column schema for building result objects
			ReadOnlyCollection<DbColumn> columns = await result.GetColumnSchemaAsync().ConfigureAwait(false);
			string[] columnNames = GetColumnNames(columns);

			JArray jArray = [];
			// Read each row and build a JObject for each result
			while (await result.ReadAsync().ConfigureAwait(false))
			{
				// One row past the limit shows that the result is too large; fail rather than hand back a part of it
				if (jArray.Count == maxRows)
				{
					throw new InvalidOperationException($"The query returned more rows than {nameof(DatabaseOptions)}.{nameof(DatabaseOptions.MaxRows)} ({maxRows}).");
				}

				JObject jObject = [];
				// Read by position: a name lookup finds only the first of two columns with the same name
				for (int ordinal = 0; ordinal < columnNames.Length; ordinal++)
				{
					jObject.Add(columnNames[ordinal], JToken.FromObject(result.GetValue(ordinal)));
				}

				jArray.Add(jObject);
			}

			return jArray;
		}
	}

	/// <summary>
	/// Converts parameter values to appropriate database types, handling special cases like JSON arrays and date-shaped text.
	/// </summary>
	/// <param name="paramValue">The parameter value to convert.</param>
	/// <param name="parseDates">Whether date-shaped text is converted to <see cref="DateTime"/> (see <see cref="DatabaseOptions.ParseDateParameters"/>).</param>
	/// <returns>
	/// The converted parameter value, or <see langword="null"/> if the input is <see langword="null"/>.
	/// </returns>
	/// <remarks>
	/// <para>
	/// This method delegates to <see cref="DatabaseParameterConverter.Convert(object?, bool)"/>, which converts <see cref="JArray"/> parameters to strongly-typed lists
	/// for database compatibility (empty JSON arrays become empty string arrays) and, when <paramref name="parseDates"/> is set, date-shaped text to UTC <see cref="DateTime"/> values.
	/// </para>
	/// </remarks>
	private static object? ConvertParameterType(object? paramValue, bool parseDates)
		=> DatabaseParameterConverter.Convert(paramValue, parseDates);
}
