// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// Defines database step methods for workflows.
/// </summary>
/// <remarks>
/// <para>
/// This interface abstracts database operations for use in workflows,
/// enabling reliable, resumable database interactions as part of larger workflows.
/// All methods return <see cref="StepResponse{T}"/> for consistent error handling and telemetry.
/// </para>
/// <para>
/// Key features:
/// <list type="bullet">
///   <item>Standardized database operation patterns for steps</item>
///   <item>Support for parameterized queries to prevent SQL injection</item>
///   <item>Flexible command type support (Text, StoredProcedure, TableDirect)</item>
///   <item>JSON-based result serialization for workflow state persistence</item>
///   <item>Step attribution for proper workflow scheduling and monitoring</item>
///   <item>Version-aware method signatures for backward compatibility</item>
/// </list>
/// </para>
/// <para>
/// Numbers of a parameter or a row that come from JSON, as the input of a dispatched step does, are bound this way: a whole number in the range of
/// <see cref="long"/>, written without a period or an exponent, as <see cref="long"/>; any other number as <see cref="decimal"/>, so that a fraction keeps its
/// digits. Only a number that <see cref="decimal"/> cannot hold as exactly as a <see cref="double"/>, one past its range or one so small that it would be cut,
/// is bound as <see cref="double"/>. A list takes one of these types for all its numbers. A provider decides what a <see cref="decimal"/> is to its database:
/// <c>numeric</c> for Npgsql, and text for Microsoft.Data.Sqlite, which <see cref="DatabaseOptions.ConfigureDbParameter"/> can turn back into a number.
/// </para>
/// <para>
/// Security considerations: the command text and its command type come from the step input and are trusted. Whoever can start a
/// workflow that runs these steps runs that text, and any stored procedure, with the rights of the configured connection, and a
/// result is not limited in rows before it goes into the workflow history. Only parameter values are kept out of the text.
/// <list type="bullet">
///   <item>Always use parameterized queries when dealing with dynamic data</item>
///   <item>Validate input parameters before database execution</item>
///   <item>Implement proper connection string management and security</item>
///   <item>Consider database transaction boundaries in workflow contexts</item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Query example with parameters
/// var parameters = new Dictionary&lt;string, object?&gt;
/// {
///     [&quot;UserId&quot;] = userId,
///     [&quot;Status&quot;] = &quot;Active&quot;
/// };
///
/// var result = await databaseSteps.ExecuteQueryV2Async(
///     &quot;SELECT * FROM Users WHERE Id = @UserId AND Status = @Status&quot;,
///     parameters);
///
/// // Non-query example for updates
/// var updateParams = new Dictionary&lt;string, object?&gt;
/// {
///     [&quot;UserId&quot;] = userId,
///     [&quot;LastLogin&quot;] = DateTime.UtcNow
/// };
///
/// var rowsAffected = await databaseSteps.ExecuteNonQueryV2Async(
///     &quot;UPDATE Users SET LastLogin = @LastLogin WHERE Id = @UserId&quot;,
///     updateParams);
/// </code>
/// </example>
/// <seealso cref="StepResponse{T}"/>
/// <seealso cref="CommandType"/>
/// <seealso cref="JsonArray"/>
/// <seealso cref="JsonNode"/>
/// <seealso href="https://docs.microsoft.com/en-us/dotnet/api/system.data.commandtype">CommandType Documentation</seealso>
/// <remarks>
/// <para>
/// <b>Inheritance and Implementation Notes:</b>
/// <list type="bullet">
///   <item>All implementations must provide asynchronous, exception-safe database operations suitable for workflow.</item>
///   <item>Return types must always be <see cref="StepResponse{T}"/> for telemetry and error propagation.</item>
///   <item>Implementations should use dependency injection for configuration, logging, and telemetry.</item>
///   <item>For custom providers, extend this interface and follow the same contract for all methods.</item>
/// </list>
/// </para>
/// <para>
/// <b>Extensibility:</b>
/// <list type="bullet">
///   <item>Additional methods for bulk operations, transactions, or streaming can be added in derived interfaces.</item>
///   <item>Versioning should be explicit in method names or attributes to ensure backward compatibility.</item>
///   <item>All breaking changes require a new versioned interface or method.</item>
/// </list>
/// </para>
/// </remarks>
public interface IDatabaseSteps
{
	/// <summary>
	/// Executes a database query command and returns the result set as a <see cref="JsonArray"/> for JSON-based workflow processing.
	/// Enables data retrieval operations within workflows with full result set serialization.
	/// </summary>
	/// <param name="command">The SQL query statement or stored procedure name to execute. Should use parameterized queries for security.</param>
	/// <param name="parameters">Optional dictionary of parameter names and values for the SQL command. Helps prevent SQL injection attacks.</param>
	/// <param name="commandType">The type of command being executed: <see cref="CommandType.Text"/> for SQL statements or <see cref="CommandType.StoredProcedure"/> for stored procedures.</param>
	/// <param name="cancellationToken">A token honored by the connection open and query execution calls, in addition to <see cref="DatabaseOptions.CommandTimeout"/>.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns a <see cref="StepResponse{T}"/> of <see cref="JsonArray"/> containing the query results serialized as JSON.
	/// The JsonArray contains one JsonObject per result row with column names as property keys.
	/// </returns>
	/// <remarks>
	/// This method is ideal for SELECT queries that return multiple rows of data.
	/// The results are serialized to JSON for compatibility with workflow state persistence. An array column becomes a JSON array and a key and value column a
	/// JSON object. Dates, times, durations and bit strings are written as <see cref="ExecuteExportV1Async"/> writes them, the same under every culture, and a
	/// floating point number that is NaN or infinite is the text <c>NaN</c>, <c>Infinity</c> or <c>-Infinity</c>.
	/// The whole result is buffered in memory as the <see cref="JsonArray"/>; <see cref="DatabaseOptions.MaxRows"/> is the bound,
	/// and a query that returns more rows fails the step.
	/// Use parameterized queries to prevent SQL injection vulnerabilities.
	/// </remarks>
	/// <example>
	/// <code>
	/// var parameters = new Dictionary&lt;string, object?&gt; { [&quot;Status&quot;] = &quot;Active&quot; };
	/// var response = await ExecuteQueryV2Async(&quot;SELECT Id, Name FROM Users WHERE Status = @Status&quot;, parameters);
	/// if (response.IsSuccess)
	/// {
	///     var users = response.Data; // JsonArray with user records
	/// }
	/// </code>
	/// </example>
	/// <seealso cref="JsonArray"/>
	/// <seealso cref="CommandType"/>
	/// <seealso cref="StepResponse{T}"/>
	/// <exception cref="StepFailureException">
	/// The connection cannot be opened or the command fails. A failure to open the connection holds the type and the SQL state of the provider's error only,
	/// since its message can quote the connection string.
	/// </exception>
	[Step(Name = "Database/Query", Version = "V2")]
	Task<StepResponse<JsonArray>> ExecuteQueryV2Async(string command,
		Dictionary<string, object?>? parameters = null,
		CommandType commandType = CommandType.Text,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Executes a database non-query command (INSERT, UPDATE, DELETE, or DDL) and returns the number of rows affected.
	/// Enables data modification operations within workflows with transaction support and row count reporting.
	/// </summary>
	/// <param name="command">The SQL statement or stored procedure name for data modification. Should use parameterized queries for security.</param>
	/// <param name="parameters">Optional dictionary of parameter names and values for the SQL command. Helps prevent SQL injection attacks.</param>
	/// <param name="commandType">The type of command being executed: <see cref="CommandType.Text"/> for SQL statements or <see cref="CommandType.StoredProcedure"/> for stored procedures.</param>
	/// <param name="cancellationToken">A token honored by the connection open and command execution calls, in addition to <see cref="DatabaseOptions.CommandTimeout"/>.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns a <see cref="StepResponse{T}"/> of <see cref="int"/> containing the number of database rows affected by the operation.
	/// For DDL commands (CREATE, ALTER, DROP), the return value may be -1 or undefined.
	/// </returns>
	/// <remarks>
	/// This method is used for INSERT, UPDATE, DELETE, and DDL operations that don't return result sets.
	/// The affected row count helps verify the success and scope of data modification operations.
	/// Use transactions for multiple related operations to ensure data consistency.
	/// </remarks>
	/// <example>
	/// <code>
	/// var parameters = new Dictionary&lt;string, object?&gt;
	/// {
	///     [&quot;UserId&quot;] = userId,
	///     [&quot;LastLogin&quot;] = DateTime.UtcNow
	/// };
	/// var response = await ExecuteNonQueryV2Async(
	///     &quot;UPDATE Users SET LastLogin = @LastLogin WHERE Id = @UserId&quot;,
	///     parameters);
	/// if (response.IsSuccess &amp;&amp; response.Data > 0)
	/// {
	///     // User record was updated successfully
	/// }
	/// </code>
	/// </example>
	/// <seealso cref="CommandType"/>
	/// <seealso cref="StepResponse{T}"/>
	/// <exception cref="StepFailureException">
	/// The connection cannot be opened or the command fails. A failure to open the connection holds the type and the SQL state of the provider's error only,
	/// since its message can quote the connection string.
	/// </exception>
	[Step(Name = "Database/NonQuery", Version = "V2")]
	Task<StepResponse<int>> ExecuteNonQueryV2Async(string command,
		Dictionary<string, object?>? parameters = null,
		CommandType commandType = CommandType.Text,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Executes a database scalar command and returns a single value result as a <see cref="JsonNode"/> for workflow processing.
	/// Ideal for aggregate functions, counts, lookups, and queries that return a single value.
	/// </summary>
	/// <param name="command">The SQL query or stored procedure name that returns a scalar value. Should use parameterized queries for security.</param>
	/// <param name="parameters">Optional dictionary of parameter names and values for the SQL command. Helps prevent SQL injection attacks.</param>
	/// <param name="commandType">The type of command being executed: <see cref="CommandType.Text"/> for SQL statements or <see cref="CommandType.StoredProcedure"/> for stored procedures.</param>
	/// <param name="cancellationToken">A token honored by the connection open and command execution calls, in addition to <see cref="DatabaseOptions.CommandTimeout"/>.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns a <see cref="StepResponse{T}"/> of <see cref="JsonNode"/> containing the scalar result serialized as JSON.
	/// Returns null if the query returns no results or the first column of the first row if multiple values are returned.
	/// </returns>
	/// <remarks>
	/// This method is optimized for queries that return a single value such as:
	/// <list type="bullet">
	///   <item>Aggregate functions (COUNT, SUM, MAX, MIN, AVG)</item>
	///   <item>Existence checks (SELECT 1 WHERE condition)</item>
	///   <item>Single value lookups (SELECT Name WHERE Id = @Id)</item>
	///   <item>Identity or sequence value retrieval</item>
	/// </list>
	/// The result is serialized as a JsonNode for compatibility with workflow state, converted as a value of <see cref="ExecuteQueryV2Async"/> is.
	/// </remarks>
	/// <example>
	/// <code>
	/// // Count records
	/// var countResponse = await ExecuteScalarV2Async(&quot;SELECT COUNT(*) FROM Users WHERE Status = @Status&quot;,
	///     new Dictionary&lt;string, object?&gt; { [&quot;Status&quot;] = &quot;Active&quot; });
	/// if (countResponse.IsSuccess)
	/// {
	///     int userCount = countResponse.Data.GetValue&lt;int&gt;();
	/// }
	///
	/// // Get single value
	/// var nameResponse = await ExecuteScalarV2Async(&quot;SELECT Name FROM Users WHERE Id = @UserId&quot;,
	///     new Dictionary&lt;string, object?&gt; { [&quot;UserId&quot;] = userId });
	/// if (nameResponse.IsSuccess &amp;&amp; nameResponse.Data != null)
	/// {
	///     string userName = nameResponse.Data.GetValue&lt;string&gt;();
	/// }
	/// </code>
	/// </example>
	/// <seealso cref="JsonNode"/>
	/// <seealso cref="CommandType"/>
	/// <seealso cref="StepResponse{T}"/>
	/// <exception cref="StepFailureException">
	/// The connection cannot be opened or the command fails. A failure to open the connection holds the type and the SQL state of the provider's error only,
	/// since its message can quote the connection string.
	/// </exception>
	[Step(Name = "Database/Scalar", Version = "V2")]
	Task<StepResponse<JsonNode>> ExecuteScalarV2Async(string command,
		Dictionary<string, object?>? parameters = null,
		CommandType commandType = CommandType.Text,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Runs statements in one database transaction: they all commit, or none of them does.
	/// </summary>
	/// <param name="statements">The statements, which run in this order. There has to be at least one.</param>
	/// <param name="isolation">The isolation level of the transaction, or <see langword="null"/> for the default of the database.</param>
	/// <param name="cancellationToken">A token honored by the connection open, the statements and the commit, in addition to <see cref="DatabaseOptions.CommandTimeout"/>, which applies to each statement.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns a <see cref="StepResponse{T}"/> with the number of rows each statement changed, and whether the rest was skipped.
	/// </returns>
	/// <remarks>
	/// <para>
	/// The step returns no rows of a result, so <see cref="DatabaseOptions.MaxRows"/> does not apply to it.
	/// </para>
	/// <para>
	/// A step runs at least once: it can run again after the transaction committed, for example when the worker stops before the result is recorded or the
	/// connection is lost during the commit. To keep a second run from repeating the effect, make the first statement insert a business key with
	/// <c>ON CONFLICT DO NOTHING</c> and set <see cref="DatabaseStatementV1.SkipRestIfNoRows"/> on it.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// StepResponse&lt;DatabaseTransactionResultV1&gt; response = await db.ExecuteTransactionV1Async(
	/// [
	///     new DatabaseStatementV1(
	///         "INSERT INTO payments (id) VALUES (@Id) ON CONFLICT DO NOTHING",
	///         new Dictionary&lt;string, object?&gt; { [&quot;Id&quot;] = paymentId },
	///         SkipRestIfNoRows: true),
	///     new DatabaseStatementV1(
	///         "UPDATE accounts SET balance = balance - @Amount WHERE id = @Account",
	///         new Dictionary&lt;string, object?&gt; { [&quot;Amount&quot;] = amount, [&quot;Account&quot;] = account }),
	/// ], IsolationLevel.Serializable);
	/// </code>
	/// </example>
	/// <exception cref="StepFailureException">
	/// There is no statement or one without a command, the connection cannot be opened, or a statement or the commit fails. A failure to open the connection
	/// holds the type and the SQL state of the provider's error only, since its message can quote the connection string.
	/// </exception>
	[Step(Name = "Database/Transaction", Version = "V1", Label = "Run SQL statements in a transaction",
		Description = "Runs SQL statements in one database transaction, so that all of them commit or none does.")]
	Task<StepResponse<DatabaseTransactionResultV1>> ExecuteTransactionV1Async(IReadOnlyList<DatabaseStatementV1> statements,
		IsolationLevel? isolation = null,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Inserts rows into one table in one database transaction: all rows are inserted, or none is.
	/// </summary>
	/// <param name="table">
	/// The name of the table, with an optional schema before a dot. Each part is an ASCII letter or underscore followed by letters, digits and underscores, at most
	/// 63 characters.
	/// </param>
	/// <param name="columns">The names of the columns, each of the same form as a part of <paramref name="table"/> and named once.</param>
	/// <param name="rows">The rows, each an array with one value for each column, in the order of <paramref name="columns"/>.</param>
	/// <param name="batchSize">The number of rows sent to the database at a time, at least 1.</param>
	/// <param name="cancellationToken">A token honored by the connection open, the inserts and the commit, in addition to <see cref="DatabaseOptions.CommandTimeout"/>, which applies to each batch.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a <see cref="StepResponse{T}"/> with the number of rows inserted.</returns>
	/// <remarks>
	/// <para>
	/// The names are quoted by the <see cref="DbCommandBuilder"/> of the provider, so they are matched as they are written: PostgreSQL keeps a name that was
	/// created without quotes in lower case. A provider without a command builder cannot run this step. The table name decides where the rows go, so the rights
	/// of the configured connection are what bounds a name that comes from the input of a run.
	/// </para>
	/// <para>
	/// The values are bound as parameters named <c>@p0</c> onwards, one command for each row, so the parameter limit of a provider applies to the columns and not
	/// to the rows. The commands are sent in a <see cref="DbBatch"/> where the provider has one and <see cref="DatabaseOptions.ConfigureDbCommand"/> is not set,
	/// since that hook cannot reach the commands of a batch; otherwise they run one by one.
	/// </para>
	/// <para>
	/// A value is bound as the other steps bind a parameter: text as text and a number as the remarks of this interface say. A
	/// database that does not turn text into the type of a column by itself, as PostgreSQL does not for dates or UUIDs, needs the type set with
	/// <see cref="DatabaseOptions.ConfigureDbParameter"/>.
	/// </para>
	/// <para>
	/// The rows are step input and are kept in the workflow history, so they must hold no secret. A failure holds the number of the row, the type of the
	/// provider's error and its SQL state, but not its message or the exception, since they can quote row values. For a batch whose provider does not say which
	/// command failed, the failure names the rows of the batch; Npgsql says it when the connection string sets <c>Include Failed Batched Command=true</c>.
	/// </para>
	/// <para>
	/// A step runs at least once: it can run again after the transaction committed. A unique constraint on the table makes a second run fail instead of
	/// inserting the rows again.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// StepResponse&lt;DatabaseBulkInsertResultV1&gt; response = await db.ExecuteBulkInsertV1Async(
	///     "sales.order_lines",
	///     ["order_id", "sku", "quantity"],
	///     [new JsonArray(17, "A-1", 2), new JsonArray(17, "B-4", 1)]);
	/// </code>
	/// </example>
	/// <exception cref="StepFailureException">
	/// A name is not allowed, a column is named twice, a row does not fit the columns, there are more rows than <see cref="DatabaseOptions.MaxBulkRows"/>, the
	/// batch size is below 1, the provider has no command builder, the connection cannot be opened, or an insert or the commit fails.
	/// </exception>
	[Step(Name = "Database/BulkInsert", Version = "V1", Label = "Insert many rows", ConnectionsMarked = true,
		Description = "Inserts rows into a table in one database transaction, so that all rows are inserted or none is.")]
	Task<StepResponse<DatabaseBulkInsertResultV1>> ExecuteBulkInsertV1Async(string table,
		IReadOnlyList<string> columns,
		JsonArray rows,
		int batchSize = 500,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Writes the result of a query to a file on the worker, row by row, as CSV or JSON lines.
	/// </summary>
	/// <param name="command">The SQL text or the name of a stored procedure. It is trusted input, as for the other steps.</param>
	/// <param name="parameters">The parameter values by name, bound as <see cref="DbParameter"/>s and never put into the text, or <see langword="null"/>.</param>
	/// <param name="commandType">What <paramref name="command"/> holds: SQL text or the name of a stored procedure.</param>
	/// <param name="format">The form of the file.</param>
	/// <param name="localPath">
	/// The absolute path of the file to write on the worker, below one of <see cref="DatabaseOptions.AllowedRoots"/>. Its folder has to exist. A folder or a
	/// configured root is not written.
	/// </param>
	/// <param name="overwrite">Whether an existing file may be replaced.</param>
	/// <param name="cancellationToken">A token honored by the connection open, the query and the writing, in addition to <see cref="DatabaseOptions.CommandTimeout"/>.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a <see cref="StepResponse{T}"/> with the number of rows, the size of the file and its SHA-256.</returns>
	/// <remarks>
	/// <para>
	/// The path is checked before the connection is opened, and again when the file is written. The rows go into a temporary file beside the target, which
	/// takes its place only when the whole result is written: a failed, canceled or too large export cancels the command and leaves no file and no changed
	/// file. On Unix a replaced file keeps its permissions and gets none it did not have, a new one gets those any new file gets in that folder, and only the
	/// owner can read the temporary file.
	/// </para>
	/// <para>
	/// The result is read with a sequential reader, so its size is bounded by <see cref="DatabaseOptions.MaxExportBytes"/> and not by memory, and
	/// <see cref="DatabaseOptions.MaxRows"/> does not apply. Only the first result set is written. A value of more than 1,048,576 characters, as it is written,
	/// or a row of more than 4,194,304 characters fails the step. Text and binary values are read only up to that length. A value of another type, such as an
	/// array, is read whole by the provider before it is measured. A provider that cannot stream holds a text or binary value whole too, and so do the values
	/// of Microsoft.Data.Sqlite, whose stream readers can end the process.
	/// </para>
	/// <para>
	/// Values are written the same way under every culture: numbers with a period and their scale, dates and times in ISO 8601, durations as
	/// <c>[-][d.]hh:mm:ss[.fffffff]</c>, binary as Base64, arrays as JSON, and a type the step does not know, such as a range, as its own text with dates and
	/// times year first. A value that the provider cannot turn into a .NET value fails the step. In CSV a null is an empty field, and text and column names that a spreadsheet could
	/// run as a formula get an apostrophe in front; what the step formats itself, such as a negative number, does not. In JSON lines a null is <c>null</c>,
	/// numbers and booleans are JSON values, every column name has to be different, and JSON text of the database stays a string.
	/// </para>
	/// <para>
	/// The command has run by the time the file is complete, so a statement that changes data keeps what the database did, also when the step fails. A step
	/// runs at least once: with <paramref name="overwrite"/> set to <see langword="false"/> a second run fails on the file of the first one.
	/// </para>
	/// <para>
	/// A failure holds the type of the error, its SQL state and, for a value that cannot be written, the numbers of its row and column, but no message of the
	/// provider or the exception, since they can quote row values.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// StepResponse&lt;DatabaseExportResultV1&gt; response = await db.ExecuteExportV1Async(
	///     "SELECT id, total FROM orders WHERE placed_on = @Day",
	///     new Dictionary&lt;string, object?&gt; { [&quot;Day&quot;] = day },
	///     CommandType.Text,
	///     DatabaseExportFormat.Csv,
	///     "/srv/exports/orders.csv",
	///     overwrite: true);
	/// </code>
	/// </example>
	/// <exception cref="StepFailureException">
	/// The path is refused, the connection cannot be opened, the command fails or returns no columns, a value cannot be written, the file would be larger than
	/// <see cref="DatabaseOptions.MaxExportBytes"/>, or the file cannot be written.
	/// </exception>
	[Step(Name = "Database/Export", Version = "V1", Label = "Export a query to a file",
		Description = "Writes the result of a query to a CSV or JSON lines file on the worker.")]
	Task<StepResponse<DatabaseExportResultV1>> ExecuteExportV1Async(string command,
		Dictionary<string, object?>? parameters,
		CommandType commandType,
		DatabaseExportFormat format,
		string localPath,
		bool overwrite = false,
		CancellationToken cancellationToken = default);
}
