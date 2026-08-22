// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// Defines database activity methods for DTFx workflows.
/// </summary>
/// <remarks>
/// <para>
/// This interface abstracts database operations for use in Durable Task Framework (DTFx) workflows,
/// enabling reliable, resumable database interactions as part of larger orchestrations.
/// All methods return <see cref="ActivityResponse{T}"/> for consistent error handling and telemetry.
/// </para>
/// <para>
/// Key features:
/// <list type="bullet">
///   <item>Standardized database operation patterns for DTFx activities</item>
///   <item>Support for parameterized queries to prevent SQL injection</item>
///   <item>Flexible command type support (Text, StoredProcedure, TableDirect)</item>
///   <item>JSON-based result serialization for workflow state persistence</item>
///   <item>Activity attribution for proper orchestration scheduling and monitoring</item>
///   <item>Version-aware method signatures for backward compatibility</item>
/// </list>
/// </para>
/// <para>
/// Security considerations: the command text and its command type come from the orchestration input and are trusted. Whoever can
/// start an orchestration that schedules these activities runs that text, and any stored procedure, with the rights of the
/// configured connection, and a query result is not limited in rows before it goes into the orchestration history unless
/// <see cref="DatabaseOptions.MaxRows"/> is set. Only parameter values are kept out of the text.
/// <list type="bullet">
///   <item>Always use parameterized queries when dealing with dynamic data</item>
///   <item>Validate input parameters before database execution</item>
///   <item>Implement proper connection string management and security</item>
///   <item>Consider database transaction boundaries in workflow contexts</item>
/// </list>
/// </para>
/// <para>
/// <b>Inheritance and Implementation Notes:</b>
/// <list type="bullet">
///   <item>All implementations must provide asynchronous, exception-safe database operations suitable for DTFx orchestration.</item>
///   <item>Return types must always be <see cref="ActivityResponse{T}"/> for telemetry and error propagation.</item>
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
/// <example>
/// <code>
/// // Query example with parameters
/// Dictionary&lt;string, object?&gt; parameters = new()
/// {
///     [&quot;UserId&quot;] = userId,
///     [&quot;Status&quot;] = &quot;Active&quot;
/// };
///
/// ActivityResponse&lt;JArray&gt; result = await databaseActivities.ExecuteQueryV2Async(
///     &quot;SELECT * FROM Users WHERE Id = @UserId AND Status = @Status&quot;,
///     parameters);
///
/// // Non-query example for updates
/// Dictionary&lt;string, object?&gt; updateParams = new()
/// {
///     [&quot;UserId&quot;] = userId,
///     [&quot;LastLogin&quot;] = DateTime.UtcNow
/// };
///
/// ActivityResponse&lt;int&gt; rowsAffected = await databaseActivities.ExecuteNonQueryV2Async(
///     &quot;UPDATE Users SET LastLogin = @LastLogin WHERE Id = @UserId&quot;,
///     updateParams);
/// </code>
/// </example>
/// <seealso cref="ActivityResponse{T}"/>
/// <seealso cref="CommandType"/>
/// <seealso cref="JArray"/>
/// <seealso cref="JToken"/>
/// <seealso href="https://docs.microsoft.com/en-us/dotnet/api/system.data.commandtype">CommandType Documentation</seealso>
public interface IDatabaseActivities
{
	/// <summary>
	/// Executes a database query command and returns the result set as a <see cref="JArray"/> for JSON-based workflow processing.
	/// Enables data retrieval operations within DTFx orchestrations with full result set serialization.
	/// </summary>
	/// <param name="command">The SQL query statement or stored procedure name to execute. Should use parameterized queries for security.</param>
	/// <param name="parameters">Optional dictionary of parameter names and values for the SQL command. Helps prevent SQL injection attacks. Activity arguments are JSON, which has no date type: unless the implementation is configured otherwise, a string value that looks like a date (ISO 8601, for example <c>2026-01-01T10:00:00+05:30</c>) is passed to the provider as a UTC <see cref="DateTime"/> and an array of such strings as a <c>List&lt;DateTime&gt;</c>. A text value that merely looks like a date is converted too.</param>
	/// <param name="commandType">The type of command being executed: <see cref="CommandType.Text"/> for SQL statements or <see cref="CommandType.StoredProcedure"/> for stored procedures.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns an <see cref="ActivityResponse{JArray}"/> containing the query results serialized as JSON.
	/// The JArray contains one JObject per result row with column names as property keys.
	/// </returns>
	/// <remarks>
	/// This method is ideal for SELECT queries that return multiple rows of data.
	/// The results are serialized to JSON for compatibility with DTFx workflow state persistence.
	/// Use parameterized queries to prevent SQL injection vulnerabilities.
	/// Every column becomes a property of the row object, so each column needs its own non-empty name: the query fails when two columns share a name (for example <c>a.id</c> and <c>b.id</c> of a join) or a column has none (an expression without an alias); alias them.
	/// The whole result is buffered in memory as a <see cref="JArray"/> that becomes part of the orchestration history. <see cref="DatabaseOptions.MaxRows"/> is the bound on its rows: a larger result fails the activity, and without it there is no limit.
	/// </remarks>
	/// <example>
	/// <code>
	/// Dictionary&lt;string, object?&gt; parameters = new() { [&quot;Status&quot;] = &quot;Active&quot; };
	/// ActivityResponse&lt;JArray&gt; response = await ExecuteQueryV2Async(&quot;SELECT Id, Name FROM Users WHERE Status = @Status&quot;, parameters);
	/// if (response.Code == ActivityCode.Success)
	/// {
	///     JArray? users = response.Data; // one JObject per row
	/// }
	/// </code>
	/// </example>
	/// <seealso cref="JArray"/>
	/// <seealso cref="CommandType"/>
	/// <seealso cref="ActivityResponse{T}"/>
	[Activity(Name = "Database/Query", Version = "V2")]
	Task<ActivityResponse<JArray>> ExecuteQueryV2Async(string command,
		Dictionary<string, object?>? parameters = null,
		CommandType commandType = CommandType.Text);

	/// <summary>
	/// Executes a database non-query command (INSERT, UPDATE, DELETE, or DDL) and returns the number of rows affected.
	/// Enables data modification operations within DTFx orchestrations with transaction support and row count reporting.
	/// </summary>
	/// <param name="command">The SQL statement or stored procedure name for data modification. Should use parameterized queries for security.</param>
	/// <param name="parameters">Optional dictionary of parameter names and values for the SQL command. Helps prevent SQL injection attacks. Activity arguments are JSON, which has no date type: unless the implementation is configured otherwise, a string value that looks like a date (ISO 8601, for example <c>2026-01-01T10:00:00+05:30</c>) is passed to the provider as a UTC <see cref="DateTime"/> and an array of such strings as a <c>List&lt;DateTime&gt;</c>. A text value that merely looks like a date is converted too.</param>
	/// <param name="commandType">The type of command being executed: <see cref="CommandType.Text"/> for SQL statements or <see cref="CommandType.StoredProcedure"/> for stored procedures.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns an <see cref="ActivityResponse{T}"/> of <see cref="int"/> containing the number of database rows affected by the operation.
	/// For DDL commands (CREATE, ALTER, DROP), the return value may be -1 or undefined.
	/// </returns>
	/// <remarks>
	/// This method is used for INSERT, UPDATE, DELETE, and DDL operations that don't return result sets.
	/// The affected row count helps verify the success and scope of data modification operations.
	/// Use transactions for multiple related operations to ensure data consistency.
	/// </remarks>
	/// <example>
	/// <code>
	/// Dictionary&lt;string, object?&gt; parameters = new()
	/// {
	///     [&quot;UserId&quot;] = userId,
	///     [&quot;LastLogin&quot;] = DateTime.UtcNow
	/// };
	/// ActivityResponse&lt;int&gt; response = await ExecuteNonQueryV2Async(
	///     &quot;UPDATE Users SET LastLogin = @LastLogin WHERE Id = @UserId&quot;,
	///     parameters);
	/// if (response.Code == ActivityCode.Success &amp;&amp; response.Data > 0)
	/// {
	///     // User record was updated successfully
	/// }
	/// </code>
	/// </example>
	/// <seealso cref="CommandType"/>
	/// <seealso cref="ActivityResponse{T}"/>
	[Activity(Name = "Database/NonQuery", Version = "V2")]
	Task<ActivityResponse<int>> ExecuteNonQueryV2Async(string command,
		Dictionary<string, object?>? parameters = null,
		CommandType commandType = CommandType.Text);

	/// <summary>
	/// Executes a database scalar command and returns a single value result as a <see cref="JToken"/> for workflow processing.
	/// Ideal for aggregate functions, counts, lookups, and queries that return a single value.
	/// </summary>
	/// <param name="command">The SQL query or stored procedure name that returns a scalar value. Should use parameterized queries for security.</param>
	/// <param name="parameters">Optional dictionary of parameter names and values for the SQL command. Helps prevent SQL injection attacks. Activity arguments are JSON, which has no date type: unless the implementation is configured otherwise, a string value that looks like a date (ISO 8601, for example <c>2026-01-01T10:00:00+05:30</c>) is passed to the provider as a UTC <see cref="DateTime"/> and an array of such strings as a <c>List&lt;DateTime&gt;</c>. A text value that merely looks like a date is converted too.</param>
	/// <param name="commandType">The type of command being executed: <see cref="CommandType.Text"/> for SQL statements or <see cref="CommandType.StoredProcedure"/> for stored procedures.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns an <see cref="ActivityResponse{JToken}"/> containing the scalar result serialized as JSON.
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
	/// The result is serialized as a JToken for compatibility with DTFx workflow state.
	/// </remarks>
	/// <example>
	/// <code>
	/// // Count records
	/// ActivityResponse&lt;JToken&gt; countResponse = await ExecuteScalarV2Async(&quot;SELECT COUNT(*) FROM Users WHERE Status = @Status&quot;,
	///     new Dictionary&lt;string, object?&gt; { [&quot;Status&quot;] = &quot;Active&quot; });
	/// if (countResponse.Code == ActivityCode.Success &amp;&amp; countResponse.Data is not null)
	/// {
	///     int userCount = countResponse.Data.Value&lt;int&gt;();
	/// }
	///
	/// // Get single value
	/// ActivityResponse&lt;JToken&gt; nameResponse = await ExecuteScalarV2Async(&quot;SELECT Name FROM Users WHERE Id = @UserId&quot;,
	///     new Dictionary&lt;string, object?&gt; { [&quot;UserId&quot;] = userId });
	/// if (nameResponse.Code == ActivityCode.Success &amp;&amp; nameResponse.Data is not null)
	/// {
	///     string? userName = nameResponse.Data.Value&lt;string&gt;();
	/// }
	/// </code>
	/// </example>
	/// <seealso cref="JToken"/>
	/// <seealso cref="CommandType"/>
	/// <seealso cref="ActivityResponse{T}"/>
	[Activity(Name = "Database/Scalar", Version = "V2")]
	Task<ActivityResponse<JToken>> ExecuteScalarV2Async(string command,
		Dictionary<string, object?>? parameters = null,
		CommandType commandType = CommandType.Text);
}
