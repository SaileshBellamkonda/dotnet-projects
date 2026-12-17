// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Data operations implementation for OpsRotaPlus providing CRUD methods for users, groups, shift rosters, and automation rules.
/// </summary>
/// <param name="dataSource">
/// The <see cref="NpgsqlDataSource"/> for database connections. A plain data source is enough: the escalation action,
/// notification type and automation tool columns are text, read and written as the label strings, and the JSONB columns
/// map to <see cref="JsonNode"/>, which Npgsql reads and writes without <c>EnableDynamicJson</c>.
/// </param>
/// <param name="logger">The <see cref="ILogger{OpsRotaPlusDataOperations}"/> for logging.</param>
/// <remarks>
/// Encapsulates PostgreSQL data access for OpsRotaPlus entities. All methods are asynchronous and support <see cref="CancellationToken"/>.
/// </remarks>
/// <seealso cref="IOpsRotaPlusDataOperations"/>
/// <seealso cref="NpgsqlDataSource"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IOpsRotaPlusDataOperations, so it is not actually unused.")]
internal sealed class OpsRotaPlusDataOperations(
	NpgsqlDataSource dataSource,
	ILogger<OpsRotaPlusDataOperations>? logger
	) : IOpsRotaPlusDataOperations
{
	#region Fields
	/// <summary>The most rows an active-list query returns.</summary>
	private const int DEFAULT_MAX_ACTIVE_ROWS = 100_000;

	/// <summary>
	/// In-memory cache of the active automation rules that <see cref="GetActiveAutomationRulesCachedAsync"/> populates
	/// and every automation-rule mutator invalidates on a successful write.
	/// </summary>
	/// <remarks>
	/// Scoped to this instance so that each keyed (per-tenant) registration maintains an isolated cache;
	/// cached data is never served across different <see cref="NpgsqlDataSource"/> instances. It is local to this
	/// instance, so a change made through another node or process is not seen until the cached list expires.
	/// </remarks>
	private readonly AutomationRuleCache _cache = new(TimeProvider.System);
	#endregion Fields

	#region Properties
	/// <summary>
	/// Gets the most rows an active-list query returns before it fails instead. A test sets a small value.
	/// </summary>
	/// <value>The row cap; 100000 unless set.</value>
	internal int MaxActiveRows { get; init; } = DEFAULT_MAX_ACTIVE_ROWS;
	#endregion Properties

	#region Mapping helpers
	/// <summary>
	/// Reads the column at <paramref name="ordinal"/> of the current row as <typeparamref name="T"/>, observing
	/// <paramref name="cancellationToken"/>.
	/// </summary>
	/// <typeparam name="T">The type to read the column as.</typeparam>
	/// <param name="reader">The <see cref="NpgsqlDataReader"/> positioned on a row.</param>
	/// <param name="ordinal">The zero-based ordinal of the column to read.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the value of the column.</returns>
	private static Task<T> ReadFieldAsync<T>(NpgsqlDataReader reader, int ordinal, CancellationToken cancellationToken)
		=> reader.GetFieldValueAsync<T>(ordinal, cancellationToken);

	/// <summary>
	/// Maps the current row of the specified <paramref name="reader"/> to a <see cref="Group"/> entity.
	/// </summary>
	/// <param name="reader">
	/// The <see cref="NpgsqlDataReader"/> positioned on a group row whose columns are, in order:
	/// ID, NAME, DESCRIPTION, METADATA, IS_ACTIVE, CREATED_AT, UPDATED_AT.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <see cref="Task{Group}"/> representing the asynchronous operation that returns the mapped <see cref="Group"/> entity.</returns>
	/// <remarks>
	/// Centralizes the group column-ordinal mapping so every group query shares a single, consistent projection.
	/// Callers must issue a SELECT whose columns match the documented order.
	/// </remarks>
	/// <seealso cref="Group"/>
	private static async Task<Group> MapGroupAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
	{
		return new Group
		{
			Id = reader.GetGuid(0),
			Name = reader.GetString(1),
			Description = await reader.IsDBNullAsync(2, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(2),
			Metadata = await ReadFieldAsync<JsonNode>(reader, 3, cancellationToken).ConfigureAwait(false),
			IsActive = reader.GetBoolean(4),
			CreatedAt = reader.GetDateTime(5),
			UpdatedAt = reader.GetDateTime(6)
		};
	}

	/// <summary>
	/// Expresses <paramref name="value"/> in UTC, as a <c>timestamptz</c> parameter requires.
	/// </summary>
	/// <param name="value">
	/// The time to bind. A <see cref="DateTimeKind.Local"/> value is converted, and a
	/// <see cref="DateTimeKind.Unspecified"/> value is taken to be UTC already.
	/// </param>
	/// <returns>A <see cref="DateTime"/> of kind <see cref="DateTimeKind.Utc"/>.</returns>
	private static DateTime AsUtc(DateTime value) => value.Kind switch
	{
		DateTimeKind.Utc => value,
		DateTimeKind.Local => value.ToUniversalTime(),
		_ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
	};

	/// <summary>
	/// Fails an active-list query that found more rows than <see cref="MaxActiveRows"/>, rather than returning part of the list.
	/// </summary>
	/// <param name="count">The number of rows read, at most one more than the cap.</param>
	/// <param name="method">The query that read them, filled in by the compiler.</param>
	/// <exception cref="InvalidOperationException">Thrown when <paramref name="count"/> exceeds the cap.</exception>
	private void ThrowIfOverRowCap(int count, [CallerMemberName] string method = "")
	{
		if (count > MaxActiveRows)
		{
			throw new InvalidOperationException($"{method} found more than {MaxActiveRows} active rows and returns no partial list.");
		}
	}

	/// <summary>
	/// Rejects an update request that both gives a field a value and asks to remove it.
	/// </summary>
	/// <param name="hasValue">Whether the request holds a value for the field.</param>
	/// <param name="clear">Whether the request sets the field's clear flag.</param>
	/// <param name="property">The name of the property that holds the value.</param>
	/// <param name="paramName">The name of the request parameter.</param>
	/// <exception cref="ArgumentException">Thrown when both <paramref name="hasValue"/> and <paramref name="clear"/> are <see langword="true"/>.</exception>
	private static void ThrowIfSetAndCleared(bool hasValue, bool clear, string property, string paramName)
	{
		if (hasValue && clear)
		{
			throw new ArgumentException($"{property} has a value and its clear flag is set; give one of the two.", paramName);
		}
	}

	/// <summary>Maps the current row of a <see cref="User"/> query.</summary>
	/// <param name="reader">The reader, positioned on a row whose columns are in the order of the queries of this class.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="User"/>.</returns>
	private static async Task<User> MapUserAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
	{
		return new User
		{
			Id = reader.GetGuid(0),
			UserId = reader.GetString(1),
			FullName = await reader.IsDBNullAsync(2, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(2),
			Email = reader.GetString(3),
			Phone = await reader.IsDBNullAsync(4, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(4),
			Metadata = await ReadFieldAsync<JsonNode>(reader, 5, cancellationToken).ConfigureAwait(false),
			IsActive = reader.GetBoolean(6),
			CreatedAt = reader.GetDateTime(7),
			UpdatedAt = reader.GetDateTime(8)
		};
	}

	/// <summary>Maps the current row of a <see cref="AssignmentGroup"/> query.</summary>
	/// <param name="reader">The reader, positioned on a row whose columns are in the order of the queries of this class.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="AssignmentGroup"/>.</returns>
	private static async Task<AssignmentGroup> MapAssignmentGroupAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
	{
		return new AssignmentGroup
		{
			Id = reader.GetGuid(0),
			GroupId = reader.GetString(1),
			GroupName = reader.GetString(2),
			Description = await reader.IsDBNullAsync(3, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(3),
			Metadata = await ReadFieldAsync<JsonNode>(reader, 4, cancellationToken).ConfigureAwait(false),
			IsActive = reader.GetBoolean(5),
			LastRrIndex = reader.GetInt32(6),
			CreatedAt = reader.GetDateTime(7),
			UpdatedAt = reader.GetDateTime(8)
		};
	}

	/// <summary>Maps the current row of a <see cref="ShiftRoster"/> query.</summary>
	/// <param name="reader">The reader, positioned on a row whose columns are in the order of the queries of this class.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="ShiftRoster"/>.</returns>
	private static async Task<ShiftRoster> MapShiftRosterAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
	{
		return new ShiftRoster
		{
			Id = reader.GetGuid(0),
			AssignmentGroupId = reader.GetGuid(1),
			UserId = reader.GetGuid(2),
			Priority = reader.GetInt32(3),
			StartTime = reader.GetDateTime(4),
			EndTime = reader.GetDateTime(5),
			IsVirtual = reader.GetBoolean(6),
			Metadata = await ReadFieldAsync<JsonNode>(reader, 7, cancellationToken).ConfigureAwait(false),
			CreatedAt = reader.GetDateTime(8),
			UpdatedAt = reader.GetDateTime(9)
		};
	}

	/// <summary>Maps the current row of a <see cref="EscalationMatrix"/> query.</summary>
	/// <param name="reader">The reader, positioned on a row whose columns are in the order of the queries of this class.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="EscalationMatrix"/>.</returns>
	private static async Task<EscalationMatrix> MapEscalationMatrixAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
	{
		return new EscalationMatrix
		{
			Id = reader.GetGuid(0),
			AssignmentGroupId = reader.GetGuid(1),
			Level = reader.GetInt32(2),
			DelaySeconds = reader.GetInt32(3),
			Action = ParseEscalationAction(reader.GetString(4)),
			TargetUserId = await reader.IsDBNullAsync(5, cancellationToken).ConfigureAwait(false) ? null : reader.GetGuid(5),
			TargetGroupId = await reader.IsDBNullAsync(6, cancellationToken).ConfigureAwait(false) ? null : reader.GetGuid(6),
			NotificationType = await reader.IsDBNullAsync(7, cancellationToken).ConfigureAwait(false) ? null : ParseNotificationType(reader.GetString(7)),
			Conditions = await ReadFieldAsync<JsonNode>(reader, 8, cancellationToken).ConfigureAwait(false),
			IsActive = reader.GetBoolean(9),
			CreatedAt = reader.GetDateTime(10),
			UpdatedAt = reader.GetDateTime(11)
		};
	}

	/// <summary>Maps the current row of a <see cref="AutomationRule"/> query.</summary>
	/// <param name="reader">The reader, positioned on a row whose columns are in the order of the queries of this class.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="AutomationRule"/>.</returns>
	private static async Task<AutomationRule> MapAutomationRuleAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
	{
		return new AutomationRule
		{
			Id = reader.GetGuid(0),
			Description = await reader.IsDBNullAsync(1, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(1),
			Order = reader.GetInt32(2),
			Conditions = await ReadFieldAsync<JsonNode>(reader, 3, cancellationToken).ConfigureAwait(false),
			Tool = ParseAutomationTool(reader.GetString(4)),
			ToolConfig = await ReadFieldAsync<JsonNode>(reader, 5, cancellationToken).ConfigureAwait(false),
			IsActive = reader.GetBoolean(6),
			Metadata = await ReadFieldAsync<JsonNode>(reader, 7, cancellationToken).ConfigureAwait(false),
			CreatedAt = reader.GetDateTime(8),
			UpdatedAt = reader.GetDateTime(9)
		};
	}
	#endregion Mapping helpers

	#region Command helpers
	/// <summary>
	/// Opens a connection, runs one statement on it and closes it. A failure after the connection is open is logged under
	/// <paramref name="failureMessage"/> and rethrown.
	/// </summary>
	/// <typeparam name="TResult">The type <paramref name="run"/> returns.</typeparam>
	/// <param name="sql">The statement.</param>
	/// <param name="bind">Adds the parameters of the statement, or <see langword="null"/> when it has none.</param>
	/// <param name="run">Executes the command and reads its result.</param>
	/// <param name="failureMessage">The message the operation logs when it fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what <paramref name="run"/> returns.</returns>
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "Every caller passes a literal statement of this class; values travel as parameters.")]
	private async Task<TResult> ExecuteCommandAsync<TResult>(
		string sql,
		Action<NpgsqlParameterCollection>? bind,
		Func<NpgsqlCommand, Task<TResult>> run,
		string failureMessage,
		CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			try
			{
				NpgsqlCommand command = connection.CreateCommand();
				await using (command.ConfigureAwait(false))
				{
					command.CommandText = sql;
					command.CommandType = CommandType.Text;
					bind?.Invoke(command.Parameters);

					return await run(command).ConfigureAwait(false);
				}
			}
			catch (Exception ex)
			{
				logger?.LogException(failureMessage, ex);
				throw;
			}
			finally
			{
				await connection.CloseAsync().ConfigureAwait(false);
			}
		}
	}

	/// <summary>Maps every row the command returns.</summary>
	/// <typeparam name="T">The type a row is mapped to.</typeparam>
	/// <param name="command">The command to execute.</param>
	/// <param name="map">Maps the row the reader is positioned on.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the mapped rows.</returns>
	private static async Task<List<T>> ReadRowsAsync<T>(
		NpgsqlCommand command,
		Func<NpgsqlDataReader, CancellationToken, Task<T>> map,
		CancellationToken cancellationToken)
	{
		List<T> rows = [];
		NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
		await using (reader.ConfigureAwait(false))
		{
			while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
			{
				rows.Add(await map(reader, cancellationToken).ConfigureAwait(false));
			}
		}

		return rows;
	}

	/// <summary>Runs a query and maps every row.</summary>
	/// <typeparam name="T">The type a row is mapped to.</typeparam>
	/// <param name="sql">The statement.</param>
	/// <param name="bind">Adds the parameters of the statement, or <see langword="null"/> when it has none.</param>
	/// <param name="map">Maps the row the reader is positioned on.</param>
	/// <param name="failureMessage">The message logged when the operation fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the mapped rows.</returns>
	private Task<IReadOnlyList<T>> QueryListAsync<T>(
		string sql,
		Action<NpgsqlParameterCollection>? bind,
		Func<NpgsqlDataReader, CancellationToken, Task<T>> map,
		string failureMessage,
		CancellationToken cancellationToken)
		=> ExecuteCommandAsync<IReadOnlyList<T>>(
			sql,
			bind,
			async command => await ReadRowsAsync(command, map, cancellationToken).ConfigureAwait(false),
			failureMessage,
			cancellationToken);

	/// <summary>
	/// Runs an active-list query whose <c>@LIMIT</c> parameter is one above <see cref="MaxActiveRows"/>, and fails the calling operation when that
	/// extra row comes back.
	/// </summary>
	/// <typeparam name="T">The type a row is mapped to.</typeparam>
	/// <param name="sql">The statement.</param>
	/// <param name="map">Maps the row the reader is positioned on.</param>
	/// <param name="failureMessage">The message logged when the operation fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <param name="method">The calling operation, which the failure names.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the mapped rows.</returns>
	private Task<IReadOnlyList<T>> QueryActiveListAsync<T>(
		string sql,
		Func<NpgsqlDataReader, CancellationToken, Task<T>> map,
		string failureMessage,
		CancellationToken cancellationToken,
		[CallerMemberName] string method = "")
		=> ExecuteCommandAsync<IReadOnlyList<T>>(
			sql,
			parameters => parameters.AddWithValue("@LIMIT", MaxActiveRows + 1),
			async command =>
			{
				List<T> rows = await ReadRowsAsync(command, map, cancellationToken).ConfigureAwait(false);
				ThrowIfOverRowCap(rows.Count, method);

				return rows;
			},
			failureMessage,
			cancellationToken);

	/// <summary>Runs a query and maps its first row; <see langword="null"/> when there is none.</summary>
	/// <typeparam name="T">The type a row is mapped to.</typeparam>
	/// <param name="sql">The statement.</param>
	/// <param name="bind">Adds the parameters of the statement.</param>
	/// <param name="map">Maps the row the reader is positioned on.</param>
	/// <param name="failureMessage">The message logged when the operation fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the mapped row, or <see langword="null"/>.</returns>
	private Task<T?> QuerySingleAsync<T>(
		string sql,
		Action<NpgsqlParameterCollection> bind,
		Func<NpgsqlDataReader, CancellationToken, Task<T>> map,
		string failureMessage,
		CancellationToken cancellationToken)
		where T : class
		=> ExecuteCommandAsync<T?>(
			sql,
			bind,
			async command =>
			{
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
						? await map(reader, cancellationToken).ConfigureAwait(false)
						: null;
				}
			},
			failureMessage,
			cancellationToken);

	/// <summary>Runs a statement that changes rows; <see langword="true"/> when it changed at least one.</summary>
	/// <param name="sql">The statement.</param>
	/// <param name="bind">Adds the parameters of the statement.</param>
	/// <param name="failureMessage">The message logged when the operation fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <param name="onExecuted">Runs once the statement has executed, before the connection closes.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns whether a row changed.</returns>
	private Task<bool> ExecuteChangeAsync(
		string sql,
		Action<NpgsqlParameterCollection> bind,
		string failureMessage,
		CancellationToken cancellationToken,
		Action? onExecuted = null)
		=> ExecuteCommandAsync(
			sql,
			bind,
			async command =>
			{
				int rowsAffected = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
				onExecuted?.Invoke();

				return rowsAffected > 0;
			},
			failureMessage,
			cancellationToken);

	/// <summary>Runs an insert that returns the identifier of the new row.</summary>
	/// <param name="sql">The statement.</param>
	/// <param name="bind">Adds the parameters of the statement.</param>
	/// <param name="missingIdMessage">The message of the <see cref="DataException"/> thrown when no identifier comes back.</param>
	/// <param name="failureMessage">The message logged when the operation fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <param name="onInserted">Runs once the identifier is known, before the connection closes.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the new identifier.</returns>
	private Task<Guid> InsertAsync(
		string sql,
		Action<NpgsqlParameterCollection> bind,
		string missingIdMessage,
		string failureMessage,
		CancellationToken cancellationToken,
		Action? onInserted = null)
		=> ExecuteCommandAsync(
			sql,
			bind,
			async command =>
			{
				if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not Guid newId)
				{
					throw new DataException(missingIdMessage);
				}

				onInserted?.Invoke();

				return newId;
			},
			failureMessage,
			cancellationToken);
	#endregion Command helpers

	#region User

	/// <summary>
	/// Retrieves a <see cref="User"/> entity from the database by its unique identifier.
	/// Enables lookup of user details using a system-assigned GUID.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the user.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <see cref="Task{User}"/> representing the asynchronous operation that returns the <see cref="User"/> entity if found; otherwise, <c>null</c>.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// The unique identifier is typically a GUID assigned to the user in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var user = await dataOps.GetUserByIdAsync(userId);
	/// </code>
	/// </example>
	/// <seealso cref="User"/>
	/// <seealso cref="Task{TResult}"/>
	public async Task<User?> GetUserByIdAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("User ID cannot be empty.", nameof(id));
		}

		return await QuerySingleAsync(
			"""
			SELECT
				ID,
				USER_ID,
				FULL_NAME,
				EMAIL,
				PHONE,
				METADATA,
				IS_ACTIVE,
				CREATED_AT,
				UPDATED_AT
			FROM
				CORE.USERS
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("ID", id),
			MapUserAsync,
			$"Failed to get user by id: {id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves a <see cref="User"/> entity from the database by its external identifier.
	/// Enables lookup of user details using an external system ID (e.g., Azure AD object ID).
	/// </summary>
	/// <param name="userId">The external identifier (<see cref="string"/>) of the user.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <see cref="Task{User}"/> representing the asynchronous operation that returns the <see cref="User"/> entity if found; otherwise, <c>null</c>.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="userId"/> is null or empty.</exception>
	/// <remarks>
	/// The external identifier is typically the ID used in an external system, such as Azure AD.
	/// It is unique among active users only: the active user is returned when there is one, otherwise the inactive user that was
	/// updated last.
	/// </remarks>
	/// <example>
	/// <code>
	/// var user = await dataOps.GetUserByExternalIdAsync(&quot;aad-1234&quot;);
	/// </code>
	/// </example>
	/// <seealso cref="User"/>
	/// <seealso cref="Task{TResult}"/>
	public async Task<User?> GetUserByExternalIdAsync(string userId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(userId);

		return await QuerySingleAsync(
			"""
			SELECT
				ID,
				USER_ID,
				FULL_NAME,
				EMAIL,
				PHONE,
				METADATA,
				IS_ACTIVE,
				CREATED_AT,
				UPDATED_AT
			FROM
				CORE.USERS
			WHERE
				USER_ID = @USER_ID
			ORDER BY
				IS_ACTIVE DESC,
				UPDATED_AT DESC
			LIMIT 1
			""",
			parameters => parameters.AddWithValue("USER_ID", userId),
			MapUserAsync,
			$"Failed to get user by external id: {userId}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves all active user identifiers from the database.
	/// Enables enumeration of enabled, non-deleted users.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <c>Task&lt;IReadOnlyList&lt;Guid&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of active user IDs.</returns>
	/// <exception cref="InvalidOperationException">Thrown when more than <see cref="MaxActiveRows"/> rows are active; no partial list is returned.</exception>
	/// <remarks>
	/// Active users are those who are currently enabled and not marked as deleted in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var ids = await dataOps.GetActiveUserIdsAsync();
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	public async Task<IReadOnlyList<Guid>> GetActiveUserIdsAsync(CancellationToken cancellationToken = default)
	{
		return await QueryActiveListAsync(
			"""
			SELECT
				ID
			FROM
				CORE.USERS
			WHERE
				IS_ACTIVE = TRUE
			ORDER BY
				ID
			LIMIT
				@LIMIT
			""",
			static (reader, _) => Task.FromResult(reader.GetGuid(0)),
			"Failed to get active user ids",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves all active <see cref="User"/> entities from the database.
	/// Enables enumeration of enabled, non-deleted users with full details.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <c>Task&lt;IReadOnlyList&lt;User&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of active users.</returns>
	/// <exception cref="InvalidOperationException">Thrown when more than <see cref="MaxActiveRows"/> rows are active; no partial list is returned.</exception>
	/// <remarks>
	/// Active users are those who are currently enabled and not marked as deleted in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var users = await dataOps.GetActiveUsersAsync();
	/// </code>
	/// </example>
	/// <seealso cref="User"/>
	/// <seealso cref="Task{TResult}"/>
	public async Task<IReadOnlyList<User>> GetActiveUsersAsync(CancellationToken cancellationToken = default)
	{
		return await QueryActiveListAsync(
			"""
			SELECT
				ID,
				USER_ID,
				FULL_NAME,
				EMAIL,
				PHONE,
				METADATA,
				IS_ACTIVE,
				CREATED_AT,
				UPDATED_AT
			FROM
				CORE.USERS
			WHERE
				IS_ACTIVE = TRUE
			ORDER BY
				ID
			LIMIT
				@LIMIT
			""",
			MapUserAsync,
			"Failed to get active users",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves <see cref="User"/> entities from the database by their unique identifiers.
	/// Enables batch lookup of users by GUIDs.
	/// </summary>
	/// <param name="ids">A collection of unique identifiers (<see cref="IEnumerable{Guid}"/>) for the users.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <c>Task&lt;IReadOnlyList&lt;User&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of users matching the provided IDs.</returns>
	/// <remarks>
	/// The unique identifiers are typically GUIDs assigned to the users in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var users = await dataOps.GetUsersByIdsAsync(new[] { id1, id2 });
	/// </code>
	/// </example>
	/// <seealso cref="User"/>
	/// <seealso cref="Task{TResult}"/>
	[SuppressMessage("Roslynator", "RCS1130:Bitwise operation on enum without Flags attribute", Justification = "Suppression required: enum is intentionally not marked with [Flags] due to business logic constraints.")]
	public async Task<IReadOnlyList<User>> GetUsersByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
	{
		return await QueryListAsync(
			"""
			SELECT
				ID,
				USER_ID,
				FULL_NAME,
				EMAIL,
				PHONE,
				METADATA,
				IS_ACTIVE,
				CREATED_AT,
				UPDATED_AT
			FROM
				CORE.USERS
			WHERE
				ID = ANY(@USER_IDS)
			""",
			parameters => parameters.AddWithValue("USER_IDS", NpgsqlDbType.Array | NpgsqlDbType.Uuid, ids.ToArray()),
			MapUserAsync,
			"Failed to get users by ids",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Creates a new <see cref="User"/> entity in the database.
	/// Enables user registration and returns the assigned GUID.
	/// </summary>
	/// <param name="user">The <see cref="UserCreateRequest"/> entity containing user details.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <see cref="Task{Guid}"/> representing the asynchronous operation that returns the unique identifier (GUID) of the newly created user.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="user"/> is null.</exception>
	/// <exception cref="DataException">Thrown when the insertion fails to return a new user ID.</exception>
	/// <remarks>
	/// The user entity must have all required fields populated before calling this method.
	/// The method returns the GUID assigned to the user upon successful creation.
	/// </remarks>
	/// <example>
	/// <code>
	/// var newId = await dataOps.CreateUserAsync(new UserCreateRequest { ... });
	/// </code>
	/// </example>
	/// <seealso cref="User"/>
	/// <seealso cref="Task{TResult}"/>
	public async Task<Guid> CreateUserAsync(UserCreateRequest user, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(user);

		return await InsertAsync(
			"""
			INSERT INTO
				CORE.USERS (USER_ID, FULL_NAME, EMAIL, PHONE, METADATA, IS_ACTIVE)
			VALUES
				(@USER_ID, @FULL_NAME, @EMAIL, @PHONE, @METADATA, @IS_ACTIVE)
			RETURNING
				ID
			""",
			parameters =>
			{
				parameters.AddWithValue("USER_ID", user.UserId);
				parameters.AddWithValue("FULL_NAME", (object?)user.FullName ?? DBNull.Value);
				parameters.AddWithValue("EMAIL", user.Email);
				parameters.AddWithValue("PHONE", (object?)user.Phone ?? DBNull.Value);
				parameters.AddWithValue("METADATA", NpgsqlDbType.Jsonb, user.Metadata);
				parameters.AddWithValue("IS_ACTIVE", user.IsActive);
			},
			"Failed to retrieve the new user ID after insertion.",
			"Failed to create user",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Updates an existing <see cref="User"/> entity in the database.
	/// Enables modification of user details by GUID.
	/// </summary>
	/// <param name="user">The <see cref="UserUpdateRequest"/> entity with updated information.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the update was successful; otherwise, <c>false</c>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="user"/> is null.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="user"/> holds a value for an optional field and also sets its clear flag.</exception>
	/// <remarks>
	/// The user entity must have a valid unique identifier (GUID) to identify which user to update.
	/// Only the fields that need to be updated should be modified in the user entity.
	/// The method returns true if the update was successful, or false if the user was not found.
	/// A property that is <see langword="null"/> keeps the stored value; a clear flag of the request sets its field to no value.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool updated = await dataOps.UpdateUserAsync(new UserUpdateRequest { ... });
	/// </code>
	/// </example>
	/// <seealso cref="User"/>
	/// <seealso cref="Task{TResult}"/>
	public async Task<bool> UpdateUserAsync(UserUpdateRequest user, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(user);
		ThrowIfSetAndCleared(user.FullName is not null, user.ClearFullName, nameof(user.FullName), nameof(user));
		ThrowIfSetAndCleared(user.Phone is not null, user.ClearPhone, nameof(user.Phone), nameof(user));

		// Update command to modify user details based on user ID and only update provided fields, ignoring nulls
		return await ExecuteChangeAsync(
			"""
			UPDATE
				CORE.USERS
			SET
				USER_ID = COALESCE(@USER_ID, USER_ID),
				FULL_NAME = CASE WHEN @CLEAR_FULL_NAME THEN NULL ELSE COALESCE(@FULL_NAME, FULL_NAME) END,
				EMAIL = COALESCE(@EMAIL, EMAIL),
				PHONE = CASE WHEN @CLEAR_PHONE THEN NULL ELSE COALESCE(@PHONE, PHONE) END,
				METADATA = COALESCE(@METADATA, METADATA),
				IS_ACTIVE = COALESCE(@IS_ACTIVE, IS_ACTIVE)
			WHERE
				ID = @ID
			""",
			parameters =>
			{
				parameters.AddWithValue("ID", user.Id);
				parameters.AddWithValue("USER_ID", (object?)user.UserId ?? DBNull.Value);
				parameters.AddWithValue("CLEAR_FULL_NAME", user.ClearFullName);
				parameters.AddWithValue("CLEAR_PHONE", user.ClearPhone);
				parameters.AddWithValue("FULL_NAME", (object?)user.FullName ?? DBNull.Value);
				parameters.AddWithValue("EMAIL", (object?)user.Email ?? DBNull.Value);
				parameters.AddWithValue("PHONE", (object?)user.Phone ?? DBNull.Value);
				parameters.AddWithValue("METADATA", (object?)user.Metadata ?? DBNull.Value);
#pragma warning disable RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("IS_ACTIVE", user.IsActive.HasValue ? user.IsActive.Value : DBNull.Value);
#pragma warning restore RCS1084 // Use coalesce expression instead of conditional expression
			},
			$"Failed to update user: {user.Id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Deactivates a <see cref="User"/> in the system by its unique identifier.
	/// Marks the user as inactive without deleting the record.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the user to deactivate.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the deactivation was successful; otherwise, <c>false</c>.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// The unique identifier is typically a GUID assigned to the user in the system.
	/// The method returns true if the deactivation was successful, or false if the user was not found.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool deactivated = await dataOps.DeactivateUserAsync(userId);
	/// </code>
	/// </example>
	/// <seealso cref="User"/>
	/// <seealso cref="Task{TResult}"/>
	public async Task<bool> DeactivateUserAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("User ID cannot be empty.", nameof(id));
		}

		return await ExecuteChangeAsync(
			"""
			UPDATE
				CORE.USERS
			SET
				IS_ACTIVE = FALSE
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("ID", id),
			$"Failed to deactivate user: {id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Deletes a <see cref="User"/> from the system by its unique identifier.
	/// Removes the user record from the database.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the user to delete.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the deletion was successful; otherwise, <c>false</c>.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// The unique identifier is typically a GUID assigned to the user in the system.
	/// The method returns true if the deletion was successful, or false if the user was not found.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool deleted = await dataOps.DeleteUserAsync(userId);
	/// </code>
	/// </example>
	/// <seealso cref="User"/>
	/// <seealso cref="Task{TResult}"/>
	public async Task<bool> DeleteUserAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("User ID cannot be empty.", nameof(id));
		}

		return await ExecuteChangeAsync(
			"""
			DELETE
			FROM
				CORE.USERS
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("ID", id),
			$"Failed to delete user: {id}",
			cancellationToken).ConfigureAwait(false);
	}

	#endregion User

	#region Group

	/// <summary>
	/// Retrieves a <see cref="Group"/> entity from the database by its unique identifier.
	/// Enables lookup of group details using a system-assigned GUID.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the group.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <see cref="Task{Group}"/> representing the asynchronous operation that returns the <see cref="Group"/> entity if found; otherwise, <c>null</c>.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// The unique identifier is typically a GUID assigned to the group in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var group = await dataOps.GetGroupByIdAsync(groupId);
	/// </code>
	/// </example>
	/// <seealso cref="Group"/>
	/// <seealso cref="Task{TResult}"/>
	public async Task<Group?> GetGroupByIdAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Group ID cannot be empty.", nameof(id));
		}

		return await QuerySingleAsync(
			"""
			SELECT
				ID,
				NAME,
				DESCRIPTION,
				METADATA,
				IS_ACTIVE,
				CREATED_AT,
				UPDATED_AT
			FROM
				CORE.GROUPS
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("ID", id),
			MapGroupAsync,
			$"Failed to get group by id: {id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves a <see cref="Group"/> entity from the database by its name.
	/// Enables lookup of group details using a unique group name.
	/// </summary>
	/// <param name="name">The name (<see cref="string"/>) of the group.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <see cref="Task{Group}"/> representing the asynchronous operation that returns the <see cref="Group"/> entity if found; otherwise, <c>null</c>.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is null or empty.</exception>
	/// <remarks>
	/// Group names are expected to be unique within the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var group = await dataOps.GetGroupByNameAsync(&quot;OpsTeam&quot;);
	/// </code>
	/// </example>
	/// <seealso cref="Group"/>
	/// <seealso cref="Task{TResult}"/>
	public async Task<Group?> GetGroupByNameAsync(string name, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return await QuerySingleAsync(
			"""
			SELECT
				ID,
				NAME,
				DESCRIPTION,
				METADATA,
				IS_ACTIVE,
				CREATED_AT,
				UPDATED_AT
			FROM
				CORE.GROUPS
			WHERE
				NAME = @NAME
			""",
			parameters => parameters.AddWithValue("NAME", name),
			MapGroupAsync,
			$"Failed to get group by name: {name}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves all active group identifiers from the database.
	/// Enables enumeration of enabled, non-deleted groups.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <c>Task&lt;IReadOnlyList&lt;Guid&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of active group IDs.</returns>
	/// <exception cref="InvalidOperationException">Thrown when more than <see cref="MaxActiveRows"/> rows are active; no partial list is returned.</exception>
	/// <remarks>
	/// Active groups are those that are currently enabled and not marked as deleted in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var ids = await dataOps.GetActiveGroupIdsAsync();
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	public async Task<IReadOnlyList<Guid>> GetActiveGroupIdsAsync(CancellationToken cancellationToken = default)
	{
		return await QueryActiveListAsync(
			"""
			SELECT
				ID
			FROM
				CORE.GROUPS
			WHERE
				IS_ACTIVE = TRUE
			ORDER BY
				ID
			LIMIT
				@LIMIT
			""",
			static (reader, _) => Task.FromResult(reader.GetGuid(0)),
			"Failed to get group ids",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves all active <see cref="Group"/> entities from the database.
	/// Enables enumeration of enabled, non-deleted groups with full details.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <c>Task&lt;IReadOnlyList&lt;Group&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of active groups.</returns>
	/// <exception cref="InvalidOperationException">Thrown when more than <see cref="MaxActiveRows"/> rows are active; no partial list is returned.</exception>
	/// <remarks>
	/// Active groups are those that are currently enabled and not marked as deleted in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var groups = await dataOps.GetActiveGroupsAsync();
	/// </code>
	/// </example>
	/// <seealso cref="Group"/>
	/// <seealso cref="Task{TResult}"/>
	public async Task<IReadOnlyList<Group>> GetActiveGroupsAsync(CancellationToken cancellationToken = default)
	{
		return await QueryActiveListAsync(
			"""
			SELECT
				ID,
				NAME,
				DESCRIPTION,
				METADATA,
				IS_ACTIVE,
				CREATED_AT,
				UPDATED_AT
			FROM
				CORE.GROUPS
			WHERE
				IS_ACTIVE = TRUE
			ORDER BY
				ID
			LIMIT
				@LIMIT
			""",
			MapGroupAsync,
			"Failed to get active groups",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Creates a new <see cref="Group"/> entity in the database.
	/// Enables group registration and returns the assigned GUID.
	/// </summary>
	/// <param name="group">The <see cref="GroupCreateRequest"/> entity containing group details.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <see cref="Task{Guid}"/> representing the asynchronous operation that returns the unique identifier (GUID) of the newly created group.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="group"/> is null.</exception>
	/// <exception cref="DataException">Thrown when the insertion fails to return a new group ID.</exception>
	/// <remarks>
	/// The group entity must have all required fields populated before calling this method.
	/// The method returns the GUID assigned to the group upon successful creation.
	/// </remarks>
	/// <example>
	/// <code>
	/// var newId = await dataOps.CreateGroupAsync(new GroupCreateRequest { ... });
	/// </code>
	/// </example>
	/// <seealso cref="Group"/>
	/// <seealso cref="Task{TResult}"/>
	public async Task<Guid> CreateGroupAsync(GroupCreateRequest group, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(group);

		return await InsertAsync(
			"""
			INSERT INTO
				CORE.GROUPS (NAME, DESCRIPTION, METADATA, IS_ACTIVE)
			VALUES
				(@NAME, @DESCRIPTION, @METADATA, @IS_ACTIVE)
			RETURNING
				ID
			""",
			parameters =>
			{
				parameters.AddWithValue("@NAME", group.Name);
				parameters.AddWithValue("@DESCRIPTION", (object?)group.Description ?? DBNull.Value);
				parameters.AddWithValue("@METADATA", NpgsqlDbType.Jsonb, group.Metadata);
				parameters.AddWithValue("@IS_ACTIVE", group.IsActive);
			},
			"Failed to retrieve the new group ID after insertion.",
			"Failed to create group",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Updates an existing <see cref="Group"/> entity in the database.
	/// Enables modification of group details by GUID.
	/// </summary>
	/// <param name="group">The <see cref="GroupUpdateRequest"/> entity with updated information.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the update was successful; otherwise, <c>false</c>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="group"/> is null.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="group"/> holds a value for an optional field and also sets its clear flag.</exception>
	/// <remarks>
	/// The group entity must have a valid unique identifier (GUID) to identify which group to update.
	/// Only the fields that need to be updated should be modified in the group entity.
	/// The method returns true if the update was successful, or false if the group was not found.
	/// A property that is <see langword="null"/> keeps the stored value; a clear flag of the request sets its field to no value.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool updated = await dataOps.UpdateGroupAsync(new GroupUpdateRequest { ... });
	/// </code>
	/// </example>
	/// <seealso cref="Group"/>
	/// <seealso cref="Task{TResult}"/>
	public async Task<bool> UpdateGroupAsync(GroupUpdateRequest group, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(group);
		ThrowIfSetAndCleared(group.Description is not null, group.ClearDescription, nameof(group.Description), nameof(group));

		// Update command to modify group details based on group ID and only update provided fields, ignoring nulls
		return await ExecuteChangeAsync(
			"""
			UPDATE
				CORE.GROUPS
			SET
				NAME = COALESCE(@NAME, NAME),
				DESCRIPTION = CASE WHEN @CLEAR_DESCRIPTION THEN NULL ELSE COALESCE(@DESCRIPTION, DESCRIPTION) END,
				METADATA = COALESCE(@METADATA, METADATA),
				IS_ACTIVE = COALESCE(@IS_ACTIVE, IS_ACTIVE)
			WHERE
				ID = @ID
			""",
			parameters =>
			{
				parameters.AddWithValue("@ID", group.Id);
				parameters.AddWithValue("@CLEAR_DESCRIPTION", group.ClearDescription);
				parameters.AddWithValue("@NAME", (object?)group.Name ?? DBNull.Value);
				parameters.AddWithValue("@DESCRIPTION", (object?)group.Description ?? DBNull.Value);
				parameters.AddWithValue("@METADATA", (object?)group.Metadata ?? DBNull.Value);
#pragma warning disable RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@IS_ACTIVE", group.IsActive.HasValue ? group.IsActive.Value : DBNull.Value);
#pragma warning restore RCS1084 // Use coalesce expression instead of conditional expression
			},
			$"Failed to update group: {group.Id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Deactivates a <see cref="Group"/> in the system by its unique identifier.
	/// Marks the group as inactive without deleting the record.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the group to deactivate.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the deactivation was successful; otherwise, <c>false</c>.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// The unique identifier is typically a GUID assigned to the group in the system.
	/// The method returns true if the deactivation was successful, or false if the group was not found.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool deactivated = await dataOps.DeactivateGroupAsync(groupId);
	/// </code>
	/// </example>
	/// <seealso cref="Group"/>
	/// <seealso cref="Task{TResult}"/>
	public async Task<bool> DeactivateGroupAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Group ID cannot be empty.", nameof(id));
		}

		return await ExecuteChangeAsync(
			"""
			UPDATE
				CORE.GROUPS
			SET
				IS_ACTIVE = FALSE
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("@ID", id),
			$"Failed to deactivate group: {id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Deletes a <see cref="Group"/> from the system by its unique identifier.
	/// Removes the group record from the database.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the group to delete.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the deletion was successful; otherwise, <c>false</c>.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// The unique identifier is typically a GUID assigned to the group in the system.
	/// The method returns true if the deletion was successful, or false if the group was not found.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool deleted = await dataOps.DeleteGroupAsync(groupId);
	/// </code>
	/// </example>
	/// <seealso cref="Group"/>
	/// <seealso cref="Task{TResult}"/>
	public async Task<bool> DeleteGroupAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Group ID cannot be empty.", nameof(id));
		}

		return await ExecuteChangeAsync(
			"""
			DELETE
			FROM
				CORE.GROUPS
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("@ID", id),
			$"Failed to delete group: {id}",
			cancellationToken).ConfigureAwait(false);
	}

	#endregion Group

	#region User-Group Membership

	/// <summary>
	/// Adds a user to a group, enabling membership management for access control and notifications.
	/// </summary>
	/// <param name="userId">The unique identifier (<see cref="Guid"/>) of the user to add to the group.</param>
	/// <param name="groupId">The unique identifier (<see cref="Guid"/>) of the group to add the user to.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the user was added to the group; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="userId"/> or <paramref name="groupId"/> is <see cref="Guid.Empty"/>.
	/// </exception>
	/// <remarks>
	/// This method inserts a record into the <c>group_members</c> table to associate the user with the group.
	/// If the user is already a member of the group, the operation is ignored.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool added = await dataOps.AddUserToGroupAsync(userId, groupId);
	/// // added will be true if the user was added, false if already a member
	/// </code>
	/// </example>
	/// <seealso cref="User"/>
	/// <seealso cref="Group"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-insert.html">PostgreSQL INSERT Documentation</seealso>
	public async Task<bool> AddUserToGroupAsync(Guid userId, Guid groupId, CancellationToken cancellationToken = default)
	{
		if (userId == Guid.Empty)
		{
			throw new ArgumentException("User ID cannot be empty.", nameof(userId));
		}
		if (groupId == Guid.Empty)
		{
			throw new ArgumentException("Group ID cannot be empty.", nameof(groupId));
		}

		return await ExecuteChangeAsync(
			"""
			INSERT INTO
				CORE.GROUP_MEMBERS (GROUP_ID, USER_ID)
			VALUES
				(@GROUP_ID, @USER_ID)
			ON CONFLICT (GROUP_ID, USER_ID) DO NOTHING
			""",
			parameters =>
			{
				parameters.AddWithValue("@GROUP_ID", groupId);
				parameters.AddWithValue("@USER_ID", userId);
			},
			$"Failed to add user: {userId} to group: {groupId}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Removes a user from a group, enabling membership management for access control and notifications.
	/// </summary>
	/// <param name="userId">The unique identifier (<see cref="Guid"/>) of the user to remove from the group.</param>
	/// <param name="groupId">The unique identifier (<see cref="Guid"/>) of the group to remove the user from.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the user was removed from the group; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="userId"/> or <paramref name="groupId"/> is <see cref="Guid.Empty"/>.
	/// </exception>
	/// <remarks>
	/// This method deletes the record from the <c>group_members</c> table to disassociate the user from the group.
	/// The method returns true if the user was successfully removed, or false if the user or group was not found, or if the user is not a member of the group.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool removed = await dataOps.RemoveUserFromGroupAsync(userId, groupId);
	/// // removed will be true if the user was removed, false if not a member
	/// </code>
	/// </example>
	/// <seealso cref="User"/>
	/// <seealso cref="Group"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-delete.html">PostgreSQL DELETE Documentation</seealso>
	public async Task<bool> RemoveUserFromGroupAsync(Guid userId, Guid groupId, CancellationToken cancellationToken = default)
	{
		if (userId == Guid.Empty)
		{
			throw new ArgumentException("User ID cannot be empty.", nameof(userId));
		}
		if (groupId == Guid.Empty)
		{
			throw new ArgumentException("Group ID cannot be empty.", nameof(groupId));
		}

		return await ExecuteChangeAsync(
			"""
			DELETE
			FROM
				CORE.GROUP_MEMBERS
			WHERE
				GROUP_ID = @GROUP_ID
				AND
				USER_ID = @USER_ID
			""",
			parameters =>
			{
				parameters.AddWithValue("@GROUP_ID", groupId);
				parameters.AddWithValue("@USER_ID", userId);
			},
			$"Failed to remove user: {userId} from group: {groupId}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Checks if a user is a member of a group in the system.
	/// Enables verification of user-group membership for access control and notifications.
	/// </summary>
	/// <param name="userId">The unique identifier (<see cref="Guid"/>) of the user to check.</param>
	/// <param name="groupId">The unique identifier (<see cref="Guid"/>) of the group to check.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the user is a member of the group; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="userId"/> or <paramref name="groupId"/> is <see cref="Guid.Empty"/>.
	/// </exception>
	/// <remarks>
	/// This method queries the <c>group_members</c> table to determine if the specified user is associated with the group.
	/// Returns <c>true</c> if the user is a member, or <c>false</c> if not found.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool isMember = await dataOps.IsUserInGroupAsync(userId, groupId);
	/// // isMember will be true if the user is in the group, false otherwise
	/// </code>
	/// </example>
	/// <seealso cref="User"/>
	/// <seealso cref="Group"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<bool> IsUserInGroupAsync(Guid userId, Guid groupId, CancellationToken cancellationToken = default)
	{
		if (userId == Guid.Empty)
		{
			throw new ArgumentException("User ID cannot be empty.", nameof(userId));
		}
		if (groupId == Guid.Empty)
		{
			throw new ArgumentException("Group ID cannot be empty.", nameof(groupId));
		}

		return await ExecuteCommandAsync(
			"""
			SELECT
				1
			FROM
				CORE.GROUP_MEMBERS
			WHERE
				GROUP_ID = @GROUP_ID
				AND
				USER_ID = @USER_ID
			""",
			parameters =>
			{
				parameters.AddWithValue("@GROUP_ID", groupId);
				parameters.AddWithValue("@USER_ID", userId);
			},
			async command => await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not null,
			$"Failed to check if user: {userId} is in group: {groupId}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves all active <see cref="User"/> entities in a specified group.
	/// Enables enumeration of enabled, non-deleted users who are members of the given group.
	/// </summary>
	/// <param name="groupId">The unique identifier (<see cref="Guid"/>) of the group.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <c>Task&lt;IReadOnlyList&lt;User&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of active users in the specified group.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="groupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the <c>group_members</c> and <c>users</c> tables to retrieve all users who are active and belong to the specified group.
	/// Active users are those who are currently enabled and not marked as deleted in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var users = await dataOps.GetActiveUsersInGroupAsync(groupId);
	/// // users will contain all active users in the group
	/// </code>
	/// </example>
	/// <seealso cref="User"/>
	/// <seealso cref="Group"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<IReadOnlyList<User>> GetActiveUsersInGroupAsync(Guid groupId, CancellationToken cancellationToken = default)
	{
		if (groupId == Guid.Empty)
		{
			throw new ArgumentException("Group ID cannot be empty.", nameof(groupId));
		}

		return await QueryListAsync(
			"""
			SELECT
				u.ID,
				u.USER_ID,
				u.FULL_NAME,
				u.EMAIL,
				u.PHONE,
				u.METADATA,
				u.IS_ACTIVE,
				u.CREATED_AT,
				u.UPDATED_AT
			FROM
				CORE.USERS u
			INNER JOIN
				CORE.GROUP_MEMBERS gm ON u.ID = gm.USER_ID
			WHERE
				gm.GROUP_ID = @GROUP_ID
				AND
				u.IS_ACTIVE = TRUE
			ORDER BY
				u.USER_ID ASC
			""",
			parameters => parameters.AddWithValue("@GROUP_ID", groupId),
			MapUserAsync,
			$"Failed to get active users in group: {groupId}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves all active <see cref="Group"/> entities for a specified user.
	/// Enables enumeration of enabled, non-deleted groups that the user is a member of.
	/// </summary>
	/// <param name="userId">The unique identifier (<see cref="Guid"/>) of the user whose groups are to be retrieved.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <c>Task&lt;IReadOnlyList&lt;Group&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of active groups the specified user belongs to.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="userId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the <c>group_members</c> and <c>groups</c> tables to retrieve all groups that are active and associated with the specified user.
	/// Active groups are those currently enabled and not marked as deleted in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var groups = await dataOps.GetActiveGroupsForUserAsync(userId);
	/// // groups will contain all active groups for the user
	/// </code>
	/// </example>
	/// <seealso cref="Group"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<IReadOnlyList<Group>> GetActiveGroupsForUserAsync(Guid userId, CancellationToken cancellationToken = default)
	{
		if (userId == Guid.Empty)
		{
			throw new ArgumentException("User ID cannot be empty.", nameof(userId));
		}

		return await QueryListAsync(
			"""
			SELECT
				g.ID,
				g.NAME,
				g.DESCRIPTION,
				g.METADATA,
				g.IS_ACTIVE,
				g.CREATED_AT,
				g.UPDATED_AT
			FROM
				CORE.GROUPS g
			INNER JOIN
				CORE.GROUP_MEMBERS gm ON g.ID = gm.GROUP_ID
			WHERE
				gm.USER_ID = @USER_ID
				AND
				g.IS_ACTIVE = TRUE
			ORDER BY
				g.NAME ASC
			""",
			parameters => parameters.AddWithValue("@USER_ID", userId),
			MapGroupAsync,
			$"Failed to get active groups for user: {userId}",
			cancellationToken).ConfigureAwait(false);
	}

	#endregion User-Group Membership

	#region AssignmentGroup

	/// <summary>
	/// Retrieves an <see cref="AssignmentGroup"/> entity from the database by its unique identifier.
	/// Enables lookup of assignment group details using a system-assigned GUID.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the assignment group.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{AssignmentGroup}"/> representing the asynchronous operation that returns the <see cref="AssignmentGroup"/> entity if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the <c>assignment_groups</c> table to retrieve the assignment group entity by its unique identifier.
	/// The unique identifier is typically a GUID assigned to the assignment group in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var group = await dataOps.GetAssignmentGroupByIdAsync(groupId);
	/// // group will contain the assignment group entity if found, or null otherwise
	/// </code>
	/// </example>
	/// <seealso cref="AssignmentGroup"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<AssignmentGroup?> GetAssignmentGroupByIdAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Assignment group ID cannot be empty.", nameof(id));
		}

		return await QuerySingleAsync(
			"""
			SELECT
				ID,
				GROUP_ID,
				GROUP_NAME,
				DESCRIPTION,
				METADATA,
				IS_ACTIVE,
				LAST_RR_INDEX,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.ASSIGNMENT_GROUPS
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("@ID", id),
			MapAssignmentGroupAsync,
			$"Failed to get assignment group by id: {id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves an <see cref="AssignmentGroup"/> entity from the database by its external identifier.
	/// Enables lookup of assignment group details using an external system ID (e.g., Azure AD object ID).
	/// </summary>
	/// <param name="groupId">The external identifier (<see cref="string"/>) of the assignment group.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{AssignmentGroup}"/> representing the asynchronous operation that returns the <see cref="AssignmentGroup"/> entity if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="groupId"/> is null or empty.</exception>
	/// <remarks>
	/// The external identifier is typically the ID used in an external system, such as Azure AD.
	/// This method queries the <c>assignment_groups</c> table to retrieve the assignment group entity by its external identifier.
	/// </remarks>
	/// <example>
	/// <code>
	/// var group = await dataOps.GetAssignmentGroupByExternalIdAsync(&quot;aad-group-1234&quot;);
	/// // group will contain the assignment group entity if found, or null otherwise
	/// </code>
	/// </example>
	/// <seealso cref="AssignmentGroup"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<AssignmentGroup?> GetAssignmentGroupByExternalIdAsync(string groupId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(groupId);

		return await QuerySingleAsync(
			"""
			SELECT
				ID,
				GROUP_ID,
				GROUP_NAME,
				DESCRIPTION,
				METADATA,
				IS_ACTIVE,
				LAST_RR_INDEX,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.ASSIGNMENT_GROUPS
			WHERE
				GROUP_ID = @GROUP_ID
			""",
			parameters => parameters.AddWithValue("@GROUP_ID", groupId),
			MapAssignmentGroupAsync,
			$"Failed to get assignment group by external id: {groupId}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves an <see cref="AssignmentGroup"/> entity from the database by its name.
	/// Enables lookup of assignment group details using a unique group name.
	/// </summary>
	/// <param name="groupName">The name (<see cref="string"/>) of the assignment group.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{AssignmentGroup}"/> representing the asynchronous operation that returns the <see cref="AssignmentGroup"/> entity if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="groupName"/> is null or empty.</exception>
	/// <remarks>
	/// Assignment group names are expected to be unique within the system.
	/// This method queries the <c>assignment_groups</c> table to retrieve the assignment group entity by its name.
	/// </remarks>
	/// <example>
	/// <code>
	/// var group = await dataOps.GetAssignmentGroupByNameAsync(&quot;OpsRotaPlus-Primary&quot;);
	/// // group will contain the assignment group entity if found, or null otherwise
	/// </code>
	/// </example>
	/// <seealso cref="AssignmentGroup"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<AssignmentGroup?> GetAssignmentGroupByNameAsync(string groupName, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(groupName);

		return await QuerySingleAsync(
			"""
			SELECT
				ID,
				GROUP_ID,
				GROUP_NAME,
				DESCRIPTION,
				METADATA,
				IS_ACTIVE,
				LAST_RR_INDEX,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.ASSIGNMENT_GROUPS
			WHERE
				GROUP_NAME = @GROUP_NAME
			""",
			parameters => parameters.AddWithValue("@GROUP_NAME", groupName),
			MapAssignmentGroupAsync,
			$"Failed to get assignment group by name: {groupName}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves all active <see cref="AssignmentGroup"/> entities from the database.
	/// Enables enumeration of enabled, non-deleted assignment groups with full details.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <c>Task&lt;IReadOnlyList&lt;AssignmentGroup&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of active assignment groups.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when more than <see cref="MaxActiveRows"/> rows are active; no partial list is returned.</exception>
	/// <remarks>
	/// Active assignment groups are those that are currently enabled and not marked as deleted in the system.
	/// This method queries the <c>assignment_groups</c> table to retrieve all assignment groups with <c>is_active = TRUE</c>.
	/// </remarks>
	/// <example>
	/// <code>
	/// var groups = await dataOps.GetActiveAssignmentGroupsAsync();
	/// // groups will contain all active assignment groups
	/// </code>
	/// </example>
	/// <seealso cref="AssignmentGroup"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<IReadOnlyList<AssignmentGroup>> GetActiveAssignmentGroupsAsync(CancellationToken cancellationToken = default)
	{
		return await QueryActiveListAsync(
			"""
			SELECT
				ID,
				GROUP_ID,
				GROUP_NAME,
				DESCRIPTION,
				METADATA,
				IS_ACTIVE,
				LAST_RR_INDEX,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.ASSIGNMENT_GROUPS
			WHERE
				IS_ACTIVE = TRUE
			ORDER BY
				ID
			LIMIT
				@LIMIT
			""",
			MapAssignmentGroupAsync,
			"Failed to get active assignment groups",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Creates a new assignment group in the system.
	/// Enables registration of assignment groups for shift management and automation.
	/// </summary>
	/// <param name="assignmentGroup">The <see cref="AssignmentGroupCreateRequest"/> entity containing assignment group details.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Guid}"/> representing the asynchronous operation that returns the unique identifier (GUID) of the newly created assignment group.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="assignmentGroup"/> is null.</exception>
	/// <exception cref="DataException">Thrown when the insertion fails to return a new assignment group ID.</exception>
	/// <remarks>
	/// This method inserts a new record into the <c>assignment_groups</c> table using the provided details.
	/// All required fields must be populated in <paramref name="assignmentGroup"/> before calling this method.
	/// The method returns the GUID assigned to the assignment group upon successful creation.
	/// </remarks>
	/// <example>
	/// <code>
	/// var newId = await dataOps.CreateAssignmentGroupAsync(new AssignmentGroupCreateRequest { ... });
	/// // newId will be the GUID of the newly created assignment group
	/// </code>
	/// </example>
	/// <seealso cref="AssignmentGroup"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-insert.html">PostgreSQL INSERT Documentation</seealso>
	public async Task<Guid> CreateAssignmentGroupAsync(AssignmentGroupCreateRequest assignmentGroup, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(assignmentGroup);

		return await InsertAsync(
			"""
			INSERT INTO
				OPSROTAPLUS.ASSIGNMENT_GROUPS (GROUP_ID, GROUP_NAME, DESCRIPTION, METADATA, IS_ACTIVE, LAST_RR_INDEX)
			VALUES
				(@GROUP_ID, @GROUP_NAME, @DESCRIPTION, @METADATA, @IS_ACTIVE, @LAST_RR_INDEX)
			RETURNING
				ID
			""",
			parameters =>
			{
				parameters.AddWithValue("@GROUP_ID", assignmentGroup.GroupId);
				parameters.AddWithValue("@GROUP_NAME", assignmentGroup.GroupName);
				parameters.AddWithValue("@DESCRIPTION", (object?)assignmentGroup.Description ?? DBNull.Value);
				parameters.AddWithValue("@METADATA", NpgsqlDbType.Jsonb, assignmentGroup.Metadata);
				parameters.AddWithValue("@IS_ACTIVE", assignmentGroup.IsActive);
				parameters.AddWithValue("@LAST_RR_INDEX", assignmentGroup.LastRrIndex);
			},
			"Failed to retrieve the new assignment group ID after insertion.",
			"Failed to create assignment group",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Updates an existing assignment group in the system.
	/// Enables modification of assignment group details by unique identifier.
	/// </summary>
	/// <param name="assignmentGroup">The <see cref="AssignmentGroupUpdateRequest"/> entity with updated information.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the update was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="assignmentGroup"/> is null.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="assignmentGroup"/> holds a value for an optional field and also sets its clear flag.</exception>
	/// <remarks>
	/// The assignment group entity must have a valid unique identifier (GUID) to identify which assignment group to update.
	/// Only the fields that need to be updated should be modified in the assignment group entity.
	/// The method returns <c>true</c> if the update was successful, or <c>false</c> if the assignment group was not found.
	/// A property that is <see langword="null"/> keeps the stored value; a clear flag of the request sets its field to no value.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool updated = await dataOps.UpdateAssignmentGroupAsync(new AssignmentGroupUpdateRequest { ... });
	/// // updated will be true if the assignment group was updated, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="AssignmentGroup"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-update.html">PostgreSQL UPDATE Documentation</seealso>
	public async Task<bool> UpdateAssignmentGroupAsync(AssignmentGroupUpdateRequest assignmentGroup, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(assignmentGroup);
		ThrowIfSetAndCleared(assignmentGroup.Description is not null, assignmentGroup.ClearDescription, nameof(assignmentGroup.Description), nameof(assignmentGroup));

		// Update command to modify assignment group details based on assignment group ID and only update provided fields, ignoring nulls
		return await ExecuteChangeAsync(
			"""
			UPDATE
				OPSROTAPLUS.ASSIGNMENT_GROUPS
			SET
				GROUP_ID = COALESCE(@GROUP_ID, GROUP_ID),
				GROUP_NAME = COALESCE(@GROUP_NAME, GROUP_NAME),
				DESCRIPTION = CASE WHEN @CLEAR_DESCRIPTION THEN NULL ELSE COALESCE(@DESCRIPTION, DESCRIPTION) END,
				METADATA = COALESCE(@METADATA, METADATA),
				IS_ACTIVE = COALESCE(@IS_ACTIVE, IS_ACTIVE),
				LAST_RR_INDEX = COALESCE(@LAST_RR_INDEX, LAST_RR_INDEX)
			WHERE
				ID = @ID
			""",
			parameters =>
			{
				parameters.AddWithValue("@ID", assignmentGroup.Id);
				parameters.AddWithValue("@CLEAR_DESCRIPTION", assignmentGroup.ClearDescription);
				parameters.AddWithValue("@GROUP_ID", (object?)assignmentGroup.GroupId ?? DBNull.Value);
				parameters.AddWithValue("@GROUP_NAME", (object?)assignmentGroup.GroupName ?? DBNull.Value);
				parameters.AddWithValue("@DESCRIPTION", (object?)assignmentGroup.Description ?? DBNull.Value);
				parameters.AddWithValue("@METADATA", (object?)assignmentGroup.Metadata ?? DBNull.Value);
#pragma warning disable RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@IS_ACTIVE", assignmentGroup.IsActive.HasValue ? assignmentGroup.IsActive.Value : DBNull.Value);
				parameters.AddWithValue("@LAST_RR_INDEX", assignmentGroup.LastRrIndex.HasValue ? assignmentGroup.LastRrIndex.Value : DBNull.Value);
#pragma warning restore RCS1084 // Use coalesce expression instead of conditional expression
			},
			$"Failed to update assignment group: {assignmentGroup.Id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Deactivates an assignment group in the system by its unique identifier.
	/// Marks the assignment group as inactive without deleting the record.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the assignment group to deactivate.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the deactivation was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method updates the <c>assignment_groups</c> table, setting <c>is_active</c> to <c>FALSE</c> for the specified assignment group.
	/// The method returns <c>true</c> if the deactivation was successful, or <c>false</c> if the assignment group was not found.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool deactivated = await dataOps.DeactivateAssignmentGroupAsync(groupId);
	/// // deactivated will be true if the assignment group was deactivated, false otherwise
	/// </code>
	/// </example>
	/// <seealso cref="AssignmentGroup"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	public async Task<bool> DeactivateAssignmentGroupAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Assignment group ID cannot be empty.", nameof(id));
		}

		return await ExecuteChangeAsync(
			"""
			UPDATE
				OPSROTAPLUS.ASSIGNMENT_GROUPS
			SET
				IS_ACTIVE = FALSE
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("@ID", id),
			$"Failed to deactivate assignment group: {id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Deletes an assignment group from the system by its unique identifier.
	/// Removes the assignment group record from the database.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the assignment group to delete.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the deletion was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method deletes the record from the <c>assignment_groups</c> table for the specified unique identifier.
	/// The method returns <c>true</c> if the deletion was successful, or <c>false</c> if the assignment group was not found.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool deleted = await dataOps.DeleteAssignmentGroupAsync(groupId);
	/// // deleted will be true if the assignment group was deleted, false otherwise
	/// </code>
	/// </example>
	/// <seealso cref="AssignmentGroup"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-delete.html">PostgreSQL DELETE Documentation</seealso>
	public async Task<bool> DeleteAssignmentGroupAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Assignment group ID cannot be empty.", nameof(id));
		}

		return await ExecuteChangeAsync(
			"""
			DELETE
			FROM
				OPSROTAPLUS.ASSIGNMENT_GROUPS
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("@ID", id),
			$"Failed to delete assignment group: {id}",
			cancellationToken).ConfigureAwait(false);
	}

	#endregion AssignmentGroup

	#region ShiftRoster

	/// <summary>
	/// Retrieves a <see cref="ShiftRoster"/> entity from the database by its unique identifier.
	/// Enables lookup of shift roster details using a system-assigned GUID.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the shift roster.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{ShiftRoster}"/> representing the asynchronous operation that returns the <see cref="ShiftRoster"/> entity if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the <c>shift_roster</c> table to retrieve the shift roster entity by its unique identifier.
	/// The unique identifier is typically a GUID assigned to the shift roster in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var shift = await dataOps.GetShiftRosterByIdAsync(shiftId);
	/// // shift will contain the shift roster entity if found, or null otherwise
	/// </code>
	/// </example>
	/// <seealso cref="ShiftRoster"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<ShiftRoster?> GetShiftRosterByIdAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Shift roster ID cannot be empty.", nameof(id));
		}

		return await QuerySingleAsync(
			"""
			SELECT
				ID,
				ASSIGNMENT_GROUP_ID,
				USER_ID,
				PRIORITY,
				START_TIME,
				END_TIME,
				IS_VIRTUAL,
				METADATA,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.SHIFT_ROSTER
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("@ID", id),
			MapShiftRosterAsync,
			$"Failed to get shift roster by id: {id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves all shift rosters for a specified assignment group within a date range.
	/// Enables querying of scheduled shifts for an assignment group, filtered by start and end dates.
	/// </summary>
	/// <param name="assignmentGroupId">The unique identifier (<see cref="Guid"/>) of the assignment group to retrieve shift rosters for.</param>
	/// <param name="startDate">The start of the window (<see cref="DateTime"/>). A shift that ends at or before it is not returned.</param>
	/// <param name="endDate">The end of the window (<see cref="DateTime"/>). A shift that starts at or after it is not returned.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <c>Task&lt;IReadOnlyList&lt;ShiftRoster&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of shift rosters associated with the specified assignment group and date range.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="assignmentGroupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the <c>shift_roster</c> table to retrieve all shifts for the given assignment group that overlap the window,
	/// including a shift that starts before it or ends after it. The window and each shift are half-open: <c>start_time &lt; endDate</c>
	/// and <c>end_time &gt; startDate</c>. A window whose end is before its start returns nothing. A bound of kind <see cref="DateTimeKind.Local"/> is converted to UTC and one of kind
	/// <see cref="DateTimeKind.Unspecified"/> is taken to be UTC.
	/// </remarks>
	/// <example>
	/// <code>
	/// var shifts = await dataOps.GetShiftRostersByAssignmentGroupAsync(groupId, DateTime.Today, DateTime.Today.AddDays(7));
	/// // shifts will contain all shift rosters for the group within the date range
	/// </code>
	/// </example>
	/// <seealso cref="ShiftRoster"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<IReadOnlyList<ShiftRoster>> GetShiftRostersByAssignmentGroupAsync(Guid assignmentGroupId, DateTime startDate, DateTime endDate, CancellationToken cancellationToken = default)
	{
		if (assignmentGroupId == Guid.Empty)
		{
			throw new ArgumentException("Assignment group ID cannot be empty.", nameof(assignmentGroupId));
		}

		return await QueryListAsync(
			"""
			SELECT
				ID,
				ASSIGNMENT_GROUP_ID,
				USER_ID,
				PRIORITY,
				START_TIME,
				END_TIME,
				IS_VIRTUAL,
				METADATA,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.SHIFT_ROSTER
			WHERE
				ASSIGNMENT_GROUP_ID = @ASSIGNMENT_GROUP_ID
				AND
				START_TIME < @END_DATE
				AND
				END_TIME > @START_DATE
				AND
				@END_DATE >= @START_DATE
			ORDER BY
				START_TIME ASC, PRIORITY DESC
			""",
			parameters =>
			{
				parameters.AddWithValue("@ASSIGNMENT_GROUP_ID", assignmentGroupId);
				parameters.AddWithValue("@START_DATE", NpgsqlDbType.TimestampTz, AsUtc(startDate));
				parameters.AddWithValue("@END_DATE", NpgsqlDbType.TimestampTz, AsUtc(endDate));
			},
			MapShiftRosterAsync,
			$"Failed to get shift rosters for assignment group: {assignmentGroupId}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves all shift rosters for a specified user within a date range.
	/// Enables querying of scheduled shifts for a user, filtered by start and end dates.
	/// </summary>
	/// <param name="userId">The unique identifier (<see cref="Guid"/>) of the user.</param>
	/// <param name="startDate">The start of the window (<see cref="DateTime"/>). A shift that ends at or before it is not returned.</param>
	/// <param name="endDate">The end of the window (<see cref="DateTime"/>). A shift that starts at or after it is not returned.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <c>Task&lt;IReadOnlyList&lt;ShiftRoster&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of shift rosters associated with the specified user and date range.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="userId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the <c>shift_roster</c> table to retrieve all shifts for the given user that overlap the window,
	/// including a shift that starts before it or ends after it. The window and each shift are half-open: <c>start_time &lt; endDate</c>
	/// and <c>end_time &gt; startDate</c>. A window whose end is before its start returns nothing. A bound of kind <see cref="DateTimeKind.Local"/> is converted to UTC and one of kind
	/// <see cref="DateTimeKind.Unspecified"/> is taken to be UTC.
	/// </remarks>
	/// <example>
	/// <code>
	/// var shifts = await dataOps.GetShiftRostersByUserAsync(userId, DateTime.Today, DateTime.Today.AddDays(7));
	/// // shifts will contain all shift rosters for the user within the date range
	/// </code>
	/// </example>
	/// <seealso cref="ShiftRoster"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<IReadOnlyList<ShiftRoster>> GetShiftRostersByUserAsync(Guid userId, DateTime startDate, DateTime endDate, CancellationToken cancellationToken = default)
	{
		if (userId == Guid.Empty)
		{
			throw new ArgumentException("User ID cannot be empty.", nameof(userId));
		}

		return await QueryListAsync(
			"""
			SELECT
				ID,
				ASSIGNMENT_GROUP_ID,
				USER_ID,
				PRIORITY,
				START_TIME,
				END_TIME,
				IS_VIRTUAL,
				METADATA,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.SHIFT_ROSTER
			WHERE
				USER_ID = @USER_ID
				AND
				START_TIME < @END_DATE
				AND
				END_TIME > @START_DATE
				AND
				@END_DATE >= @START_DATE
			ORDER BY
				START_TIME ASC
			""",
			parameters =>
			{
				parameters.AddWithValue("@USER_ID", userId);
				parameters.AddWithValue("@START_DATE", NpgsqlDbType.TimestampTz, AsUtc(startDate));
				parameters.AddWithValue("@END_DATE", NpgsqlDbType.TimestampTz, AsUtc(endDate));
			},
			MapShiftRosterAsync,
			$"Failed to get shift rosters for user: {userId}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves all current shift rosters for a specified assignment group.
	/// Enables querying of active shifts for an assignment group where the current time falls within the shift's start and end times.
	/// </summary>
	/// <param name="assignmentGroupId">The unique identifier (<see cref="Guid"/>) of the assignment group to retrieve current shifts for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <c>Task&lt;IReadOnlyList&lt;ShiftRoster&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of current shift rosters associated with the specified assignment group.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="assignmentGroupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the <c>shift_roster</c> table to retrieve all shifts for the given assignment group where <c>start_time &lt;= CURRENT_TIMESTAMP</c> and <c>end_time &gt; CURRENT_TIMESTAMP</c>: a shift covers its start and not its end, so at a handover only the incoming shift is current.
	/// The unique identifier is typically a GUID assigned to the assignment group in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var shifts = await dataOps.GetCurrentShiftsForGroupAsync(groupId);
	/// // shifts will contain all current shift rosters for the group
	/// </code>
	/// </example>
	/// <seealso cref="ShiftRoster"/>
	/// <seealso href="https://www.postgresql.org/docs/current/functions-datetime.html">PostgreSQL Date/Time Functions</seealso>
	public async Task<IReadOnlyList<ShiftRoster>> GetCurrentShiftsForGroupAsync(Guid assignmentGroupId, CancellationToken cancellationToken = default)
	{
		if (assignmentGroupId == Guid.Empty)
		{
			throw new ArgumentException("Assignment group ID cannot be empty.", nameof(assignmentGroupId));
		}

		return await QueryListAsync(
			"""
			SELECT
				ID,
				ASSIGNMENT_GROUP_ID,
				USER_ID,
				PRIORITY,
				START_TIME,
				END_TIME,
				IS_VIRTUAL,
				METADATA,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.SHIFT_ROSTER
			WHERE
				ASSIGNMENT_GROUP_ID = @ASSIGNMENT_GROUP_ID
				AND
				START_TIME <= CURRENT_TIMESTAMP
				AND
				END_TIME > CURRENT_TIMESTAMP
			ORDER BY
				START_TIME ASC,
				PRIORITY DESC
			""",
			parameters => parameters.AddWithValue("@ASSIGNMENT_GROUP_ID", assignmentGroupId),
			MapShiftRosterAsync,
			$"Failed to get current shifts for assignment group: {assignmentGroupId}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves all future <see cref="ShiftRoster"/> entities for a given assignment group up to a specified date.
	/// Enables querying of scheduled future shifts for an assignment group, filtered by the current time and an upper date bound.
	/// </summary>
	/// <param name="assignmentGroupId">The unique identifier (<see cref="Guid"/>) of the assignment group to retrieve future shifts for.</param>
	/// <param name="toDate">The upper bound (<see cref="DateTime"/>). A shift that starts at or after it is not returned.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <c>Task&lt;IReadOnlyList&lt;ShiftRoster&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of future shift rosters associated with the specified assignment group.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="assignmentGroupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the <c>shift_roster</c> table to retrieve the shifts of the assignment group that have not started yet and
	/// start before the bound: <c>start_time &gt;= CURRENT_TIMESTAMP</c> and <c>start_time &lt; toDate</c>. A shift may end after the
	/// bound. A bound of kind <see cref="DateTimeKind.Local"/> is converted to UTC and one of kind
	/// <see cref="DateTimeKind.Unspecified"/> is taken to be UTC.
	/// The unique identifier is typically a GUID assigned to the assignment group in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var futureShifts = await dataOps.GetFutureShiftsForGroupAsync(groupId, DateTime.Today.AddDays(7));
	/// // futureShifts will contain all future shift rosters for the group up to the specified date
	/// </code>
	/// </example>
	/// <seealso cref="ShiftRoster"/>
	/// <seealso href="https://www.postgresql.org/docs/current/functions-datetime.html">PostgreSQL Date/Time Functions</seealso>
	public async Task<IReadOnlyList<ShiftRoster>> GetFutureShiftsForGroupAsync(Guid assignmentGroupId, DateTime toDate, CancellationToken cancellationToken = default)
	{
		if (assignmentGroupId == Guid.Empty)
		{
			throw new ArgumentException("Assignment group ID cannot be empty.", nameof(assignmentGroupId));
		}

		return await QueryListAsync(
			"""
			SELECT
				ID,
				ASSIGNMENT_GROUP_ID,
				USER_ID,
				PRIORITY,
				START_TIME,
				END_TIME,
				IS_VIRTUAL,
				METADATA,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.SHIFT_ROSTER
			WHERE
				ASSIGNMENT_GROUP_ID = @ASSIGNMENT_GROUP_ID
				AND
				START_TIME >= CURRENT_TIMESTAMP
				AND
				START_TIME < @TO_DATE
			ORDER BY
				START_TIME ASC,
				PRIORITY DESC
			""",
			parameters =>
			{
				parameters.AddWithValue("@ASSIGNMENT_GROUP_ID", assignmentGroupId);
				parameters.AddWithValue("@TO_DATE", NpgsqlDbType.TimestampTz, AsUtc(toDate));
			},
			MapShiftRosterAsync,
			$"Failed to get future shifts for assignment group: {assignmentGroupId}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Creates a new shift roster in the system.
	/// Enables registration of shift rosters for scheduling and automation.
	/// </summary>
	/// <param name="shiftRoster">The <see cref="ShiftRosterCreateRequest"/> entity containing shift roster details.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Guid}"/> representing the asynchronous operation that returns the unique identifier (GUID) of the newly created shift roster.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="shiftRoster"/> is null.</exception>
	/// <exception cref="DataException">Thrown when the insertion fails to return a new shift roster ID.</exception>
	/// <remarks>
	/// The shift roster entity must have all required fields populated before calling this method.
	/// This method inserts a new record into the <c>shift_roster</c> table using the provided details.
	/// The method returns the GUID assigned to the shift roster upon successful creation.
	/// </remarks>
	/// <example>
	/// <code>
	/// var newId = await dataOps.CreateShiftRosterAsync(new ShiftRosterCreateRequest { ... });
	/// // newId will be the GUID of the newly created shift roster
	/// </code>
	/// </example>
	/// <seealso cref="ShiftRoster"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-insert.html">PostgreSQL INSERT Documentation</seealso>
	public async Task<Guid> CreateShiftRosterAsync(ShiftRosterCreateRequest shiftRoster, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(shiftRoster);

		return await InsertAsync(
			"""
			INSERT INTO
				OPSROTAPLUS.SHIFT_ROSTER (ASSIGNMENT_GROUP_ID, USER_ID, PRIORITY, START_TIME, END_TIME, IS_VIRTUAL, METADATA)
			VALUES
				(@ASSIGNMENT_GROUP_ID, @USER_ID, @PRIORITY, @START_TIME, @END_TIME, @IS_VIRTUAL, @METADATA)
			RETURNING
				ID
			""",
			parameters =>
			{
				parameters.AddWithValue("@ASSIGNMENT_GROUP_ID", shiftRoster.AssignmentGroupId);
				parameters.AddWithValue("@USER_ID", shiftRoster.UserId);
				parameters.AddWithValue("@PRIORITY", shiftRoster.Priority);
				parameters.AddWithValue("@START_TIME", NpgsqlDbType.TimestampTz, AsUtc(shiftRoster.StartTime));
				parameters.AddWithValue("@END_TIME", NpgsqlDbType.TimestampTz, AsUtc(shiftRoster.EndTime));
				parameters.AddWithValue("@IS_VIRTUAL", shiftRoster.IsVirtual);
				parameters.AddWithValue("@METADATA", NpgsqlDbType.Jsonb, shiftRoster.Metadata);
			},
			"Failed to retrieve the new shift roster ID after insertion.",
			"Failed to create shift roster",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Updates an existing shift roster in the system.
	/// Enables modification of shift roster details by unique identifier.
	/// </summary>
	/// <param name="shiftRoster">The <see cref="ShiftRosterUpdateRequest"/> entity with updated information.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the update was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="shiftRoster"/> is null.</exception>
	/// <remarks>
	/// The shift roster entity must have a valid unique identifier (GUID) to identify which shift roster to update.
	/// Only the fields that need to be updated should be modified in the shift roster entity.
	/// The method returns <c>true</c> if the update was successful, or <c>false</c> if the shift roster was not found.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool updated = await dataOps.UpdateShiftRosterAsync(new ShiftRosterUpdateRequest { ... });
	/// // updated will be true if the shift roster was updated, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="ShiftRoster"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-update.html">PostgreSQL UPDATE Documentation</seealso>
	public async Task<bool> UpdateShiftRosterAsync(ShiftRosterUpdateRequest shiftRoster, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(shiftRoster);

		// Update command to modify shift roster details based on shift roster ID and only update provided fields, ignoring nulls
		return await ExecuteChangeAsync(
			"""
			UPDATE
				OPSROTAPLUS.SHIFT_ROSTER
			SET
				ASSIGNMENT_GROUP_ID = COALESCE(@ASSIGNMENT_GROUP_ID, ASSIGNMENT_GROUP_ID),
				USER_ID = COALESCE(@USER_ID, USER_ID),
				PRIORITY = COALESCE(@PRIORITY, PRIORITY),
				START_TIME = COALESCE(@START_TIME, START_TIME),
				END_TIME = COALESCE(@END_TIME, END_TIME),
				IS_VIRTUAL = COALESCE(@IS_VIRTUAL, IS_VIRTUAL),
				METADATA = COALESCE(@METADATA, METADATA)
			WHERE
				ID = @ID
			""",
			parameters =>
			{
				parameters.AddWithValue("@ID", shiftRoster.Id);
				parameters.AddWithValue("@ASSIGNMENT_GROUP_ID", shiftRoster.AssignmentGroupId.HasValue ? shiftRoster.AssignmentGroupId.Value : DBNull.Value);
#pragma warning disable RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@USER_ID", shiftRoster.UserId.HasValue ? shiftRoster.UserId.Value : DBNull.Value);
				parameters.AddWithValue("@PRIORITY", shiftRoster.Priority.HasValue ? shiftRoster.Priority.Value : DBNull.Value);
				parameters.AddWithValue("@START_TIME", NpgsqlDbType.TimestampTz, shiftRoster.StartTime.HasValue ? AsUtc(shiftRoster.StartTime.Value) : DBNull.Value);
				parameters.AddWithValue("@END_TIME", NpgsqlDbType.TimestampTz, shiftRoster.EndTime.HasValue ? AsUtc(shiftRoster.EndTime.Value) : DBNull.Value);
				parameters.AddWithValue("@IS_VIRTUAL", shiftRoster.IsVirtual.HasValue ? shiftRoster.IsVirtual.Value : DBNull.Value);
#pragma warning restore RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@METADATA", (object?)shiftRoster.Metadata ?? DBNull.Value);
			},
			$"Failed to update shift roster: {shiftRoster.Id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Deletes a <see cref="ShiftRoster"/> entity from the system by its unique identifier.
	/// Removes the shift roster record from the database.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the shift roster to delete.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the deletion was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method deletes the record from the <c>shift_roster</c> table for the specified unique identifier.
	/// The method returns <c>true</c> if the deletion was successful, or <c>false</c> if the shift roster was not found.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool deleted = await dataOps.DeleteShiftRosterAsync(shiftId);
	/// // deleted will be true if the shift roster was deleted, false otherwise
	/// </code>
	/// </example>
	/// <seealso cref="ShiftRoster"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-delete.html">PostgreSQL DELETE Documentation</seealso>
	public async Task<bool> DeleteShiftRosterAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Shift roster ID cannot be empty.", nameof(id));
		}

		return await ExecuteChangeAsync(
			"""
			DELETE
			FROM
				OPSROTAPLUS.SHIFT_ROSTER
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("@ID", id),
			$"Failed to delete shift roster: {id}",
			cancellationToken).ConfigureAwait(false);
	}

	#endregion ShiftRoster

	#region EscalationMatrix

	/// <summary>
	/// Retrieves an <see cref="EscalationMatrix"/> entity from the database by its unique identifier.
	/// Enables lookup of escalation matrix details using a system-assigned GUID.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the escalation matrix.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{EscalationMatrix}"/> representing the asynchronous operation that returns the <see cref="EscalationMatrix"/> entity if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the <c>escalation_matrix</c> table to retrieve the escalation matrix entity by its unique identifier.
	/// The unique identifier is typically a GUID assigned to the escalation matrix in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var matrix = await dataOps.GetEscalationMatrixByIdAsync(matrixId);
	/// // matrix will contain the escalation matrix entity if found, or null otherwise
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<EscalationMatrix?> GetEscalationMatrixByIdAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Escalation matrix ID cannot be empty.", nameof(id));
		}

		return await QuerySingleAsync(
			"""
			SELECT
				ID,
				ASSIGNMENT_GROUP_ID,
				LEVEL,
				DELAY_SECONDS,
				ACTION,
				TARGET_USER_ID,
				TARGET_GROUP_ID,
				NOTIFICATION_TYPE,
				CONDITIONS,
				IS_ACTIVE,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.ESCALATION_MATRIX
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("@ID", id),
			MapEscalationMatrixAsync,
			$"Failed to get escalation matrix by id: {id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves all active <see cref="EscalationMatrix"/> entities from the database.
	/// Enables enumeration of enabled, non-deleted escalation matrices for all assignment groups.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <c>Task&lt;IReadOnlyList&lt;EscalationMatrix&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of active escalation matrices.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when more than <see cref="MaxActiveRows"/> rows are active; no partial list is returned.</exception>
	/// <remarks>
	/// Active escalation matrices are those that are currently enabled and not marked as deleted in the system.
	/// This method queries the <c>escalation_matrix</c> table for all records with <c>is_active = TRUE</c>.
	/// </remarks>
	/// <example>
	/// <code>
	/// var matrices = await dataOps.GetActiveEscalationMatricesAsync();
	/// // matrices will contain all active escalation matrices for all assignment groups
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<IReadOnlyList<EscalationMatrix>> GetActiveEscalationMatricesAsync(CancellationToken cancellationToken = default)
	{
		return await QueryActiveListAsync(
			"""
			SELECT
				ID,
				ASSIGNMENT_GROUP_ID,
				LEVEL,
				DELAY_SECONDS,
				ACTION,
				TARGET_USER_ID,
				TARGET_GROUP_ID,
				NOTIFICATION_TYPE,
				CONDITIONS,
				IS_ACTIVE,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.ESCALATION_MATRIX
			WHERE
				IS_ACTIVE = TRUE
			ORDER BY
				ASSIGNMENT_GROUP_ID,
				LEVEL ASC, ID
			LIMIT
				@LIMIT
			""",
			MapEscalationMatrixAsync,
			"Failed to get active escalation matrices",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves all <see cref="EscalationMatrix"/> entities for a specified assignment group.
	/// Enables enumeration of escalation matrices associated with the given assignment group.
	/// </summary>
	/// <param name="assignmentGroupId">The unique identifier (<see cref="Guid"/>) of the assignment group.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <c>Task&lt;IReadOnlyList&lt;EscalationMatrix&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of escalation matrices for the specified assignment group.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="assignmentGroupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// Returns the active rows only, by level; <see cref="GetEscalationMatrixByIdAsync"/> also reads a deactivated one.
	/// This method queries the <c>escalation_matrix</c> table to retrieve all escalation matrices associated with the provided assignment group identifier.
	/// </remarks>
	/// <example>
	/// <code>
	/// var matrices = await dataOps.GetEscalationMatricesByAssignmentGroupIdAsync(groupId);
	/// // matrices will contain all escalation matrices for the assignment group
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<IReadOnlyList<EscalationMatrix>> GetEscalationMatricesByAssignmentGroupIdAsync(Guid assignmentGroupId, CancellationToken cancellationToken = default)
	{
		if (assignmentGroupId == Guid.Empty)
		{
			throw new ArgumentException("Assignment group ID cannot be empty.", nameof(assignmentGroupId));
		}

		return await QueryListAsync(
			"""
			SELECT
				ID,
				ASSIGNMENT_GROUP_ID,
				LEVEL,
				DELAY_SECONDS,
				ACTION,
				TARGET_USER_ID,
				TARGET_GROUP_ID,
				NOTIFICATION_TYPE,
				CONDITIONS,
				IS_ACTIVE,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.ESCALATION_MATRIX
			WHERE
				ASSIGNMENT_GROUP_ID = @ASSIGNMENT_GROUP_ID
				AND
				IS_ACTIVE = TRUE
			ORDER BY
				LEVEL ASC
			""",
			parameters => parameters.AddWithValue("@ASSIGNMENT_GROUP_ID", assignmentGroupId),
			MapEscalationMatrixAsync,
			$"Failed to get escalation matrices for assignment group: {assignmentGroupId}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves the first level <see cref="EscalationMatrix"/> for a given assignment group.
	/// Enables lookup of the initial escalation step for incident or alert routing.
	/// </summary>
	/// <param name="assignmentGroupId">The unique identifier (<see cref="Guid"/>) of the assignment group.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{EscalationMatrix}"/> representing the asynchronous operation that returns the first level <see cref="EscalationMatrix"/> entity if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="assignmentGroupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the <c>escalation_matrix</c> table for the specified assignment group and returns the active escalation matrix with the lowest level.
	/// The unique identifier is typically a GUID assigned to the assignment group in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var firstLevel = await dataOps.GetFirstLevelEscalationMatrixAsync(groupId);
	/// // firstLevel will contain the escalation matrix for level 1, or null if not found
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<EscalationMatrix?> GetFirstLevelEscalationMatrixAsync(Guid assignmentGroupId, CancellationToken cancellationToken = default)
	{
		if (assignmentGroupId == Guid.Empty)
		{
			throw new ArgumentException("Assignment group ID cannot be empty.", nameof(assignmentGroupId));
		}

		return await QuerySingleAsync(
			"""
			SELECT
				ID,
				ASSIGNMENT_GROUP_ID,
				LEVEL,
				DELAY_SECONDS,
				ACTION,
				TARGET_USER_ID,
				TARGET_GROUP_ID,
				NOTIFICATION_TYPE,
				CONDITIONS,
				IS_ACTIVE,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.ESCALATION_MATRIX
			WHERE
				ASSIGNMENT_GROUP_ID = @ASSIGNMENT_GROUP_ID
				AND
				IS_ACTIVE = TRUE
			ORDER BY
				LEVEL ASC
			LIMIT
				1
			""",
			parameters => parameters.AddWithValue("@ASSIGNMENT_GROUP_ID", assignmentGroupId),
			MapEscalationMatrixAsync,
			$"Failed to get first level escalation matrix for assignment group: {assignmentGroupId}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves the next level <see cref="EscalationMatrix"/> for a given assignment group and current escalation level.
	/// Enables escalation step progression for incident or alert routing.
	/// </summary>
	/// <param name="assignmentGroupId">The unique identifier (<see cref="Guid"/>) of the assignment group.</param>
	/// <param name="currentLevel">The current escalation level (<see cref="int"/>).</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{EscalationMatrix}"/> representing the asynchronous operation that returns the next level <see cref="EscalationMatrix"/> entity if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="assignmentGroupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the <c>escalation_matrix</c> table for the specified assignment group and returns the active escalation matrix with the lowest level greater than <paramref name="currentLevel"/>.
	/// If there is no next level, the method returns <c>null</c>.
	/// </remarks>
	/// <example>
	/// <code>
	/// var nextLevel = await dataOps.GetNextEscalationMatrixAsync(groupId, currentLevel);
	/// // nextLevel will contain the escalation matrix for the next escalation step, or null if not found
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<EscalationMatrix?> GetNextEscalationMatrixAsync(Guid assignmentGroupId, int currentLevel, CancellationToken cancellationToken = default)
	{
		if (assignmentGroupId == Guid.Empty)
		{
			throw new ArgumentException("Assignment group ID cannot be empty.", nameof(assignmentGroupId));
		}

		return await QuerySingleAsync(
			"""
			SELECT
				ID,
				ASSIGNMENT_GROUP_ID,
				LEVEL,
				DELAY_SECONDS,
				ACTION,
				TARGET_USER_ID,
				TARGET_GROUP_ID,
				NOTIFICATION_TYPE,
				CONDITIONS,
				IS_ACTIVE,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.ESCALATION_MATRIX
			WHERE
				ASSIGNMENT_GROUP_ID = @ASSIGNMENT_GROUP_ID
				AND
				LEVEL > @CURRENT_LEVEL
				AND
				IS_ACTIVE = TRUE
			ORDER BY
				LEVEL ASC
			LIMIT
				1
			""",
			parameters =>
			{
				parameters.AddWithValue("@ASSIGNMENT_GROUP_ID", assignmentGroupId);
				parameters.AddWithValue("@CURRENT_LEVEL", currentLevel);
			},
			MapEscalationMatrixAsync,
			$"Failed to get next escalation matrix for assignment group: {assignmentGroupId} at current level: {currentLevel}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Creates a new escalation matrix in the system.
	/// Enables registration of escalation matrices for incident or alert routing.
	/// </summary>
	/// <param name="escalationMatrix">The <see cref="EscalationMatrixCreateRequest"/> entity containing escalation matrix details.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Guid}"/> representing the asynchronous operation that returns the unique identifier (GUID) of the newly created escalation matrix.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="escalationMatrix"/> is null.</exception>
	/// <exception cref="DataException">Thrown when the insertion fails to return a new escalation matrix ID.</exception>
	/// <remarks>
	/// The escalation matrix entity must have all required fields populated before calling this method.
	/// This method inserts a new record into the <c>escalation_matrix</c> table using the provided details.
	/// The method returns the GUID assigned to the escalation matrix upon successful creation.
	/// </remarks>
	/// <example>
	/// <code>
	/// var newId = await dataOps.CreateEscalationMatrixAsync(new EscalationMatrixCreateRequest { ... });
	/// // newId will be the GUID of the newly created escalation matrix
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-insert.html">PostgreSQL INSERT Documentation</seealso>
	public async Task<Guid> CreateEscalationMatrixAsync(EscalationMatrixCreateRequest escalationMatrix, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(escalationMatrix);

		return await InsertAsync(
			"""
			INSERT INTO
				OPSROTAPLUS.ESCALATION_MATRIX (ASSIGNMENT_GROUP_ID, LEVEL, DELAY_SECONDS, ACTION, TARGET_USER_ID, TARGET_GROUP_ID, NOTIFICATION_TYPE, CONDITIONS, IS_ACTIVE)
			VALUES
				(@ASSIGNMENT_GROUP_ID, @LEVEL, @DELAY_SECONDS, @ACTION, @TARGET_USER_ID, @TARGET_GROUP_ID, @NOTIFICATION_TYPE, @CONDITIONS, @IS_ACTIVE)
			RETURNING
				ID
			""",
			parameters =>
			{
				parameters.AddWithValue("@ASSIGNMENT_GROUP_ID", escalationMatrix.AssignmentGroupId);
				parameters.AddWithValue("@LEVEL", escalationMatrix.Level);
				parameters.AddWithValue("@DELAY_SECONDS", escalationMatrix.DelaySeconds);
				parameters.AddWithValue("@ACTION", NpgsqlDbType.Text, ToPostgresLabel(escalationMatrix.Action));
#pragma warning disable RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@TARGET_USER_ID", escalationMatrix.TargetUserId.HasValue ? escalationMatrix.TargetUserId.Value : DBNull.Value);
				parameters.AddWithValue("@TARGET_GROUP_ID", escalationMatrix.TargetGroupId.HasValue ? escalationMatrix.TargetGroupId.Value : DBNull.Value);
				parameters.AddWithValue("@NOTIFICATION_TYPE", NpgsqlDbType.Text, escalationMatrix.NotificationType.HasValue ? ToPostgresLabel(escalationMatrix.NotificationType.Value) : DBNull.Value);
#pragma warning restore RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@CONDITIONS", NpgsqlDbType.Jsonb, escalationMatrix.Conditions);
				parameters.AddWithValue("@IS_ACTIVE", escalationMatrix.IsActive);
			},
			"Failed to retrieve the new escalation matrix ID after insertion.",
			"Failed to create escalation matrix",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Updates an existing escalation matrix in the system.
	/// Enables modification of escalation matrix details by unique identifier.
	/// </summary>
	/// <param name="escalationMatrix">The <see cref="EscalationMatrixUpdateRequest"/> entity with updated information.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the update was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="escalationMatrix"/> is null.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="escalationMatrix"/> holds a value for an optional field and also sets its clear flag.</exception>
	/// <remarks>
	/// The escalation matrix entity must have a valid unique identifier (GUID) to identify which escalation matrix to update.
	/// Only the fields that need to be updated should be modified in the escalation matrix entity.
	/// The method returns <c>true</c> if the update was successful, or <c>false</c> if the escalation matrix was not found.
	/// A property that is <see langword="null"/> keeps the stored value; a clear flag of the request sets its field to no value.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool updated = await dataOps.UpdateEscalationMatrixAsync(new EscalationMatrixUpdateRequest { ... });
	/// // updated will be true if the escalation matrix was updated, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-update.html">PostgreSQL UPDATE Documentation</seealso>
	public async Task<bool> UpdateEscalationMatrixAsync(EscalationMatrixUpdateRequest escalationMatrix, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(escalationMatrix);
		ThrowIfSetAndCleared(escalationMatrix.TargetUserId is not null, escalationMatrix.ClearTargetUserId, nameof(escalationMatrix.TargetUserId), nameof(escalationMatrix));
		ThrowIfSetAndCleared(escalationMatrix.TargetGroupId is not null, escalationMatrix.ClearTargetGroupId, nameof(escalationMatrix.TargetGroupId), nameof(escalationMatrix));
		ThrowIfSetAndCleared(escalationMatrix.NotificationType is not null, escalationMatrix.ClearNotificationType, nameof(escalationMatrix.NotificationType), nameof(escalationMatrix));

		// Update command to modify escalation matrix details based on escalation matrix ID and only update provided fields, ignoring nulls
		return await ExecuteChangeAsync(
			"""
			UPDATE
				OPSROTAPLUS.ESCALATION_MATRIX
			SET
				ASSIGNMENT_GROUP_ID = COALESCE(@ASSIGNMENT_GROUP_ID, ASSIGNMENT_GROUP_ID),
				LEVEL = COALESCE(@LEVEL, LEVEL),
				DELAY_SECONDS = COALESCE(@DELAY_SECONDS, DELAY_SECONDS),
				ACTION = COALESCE(@ACTION, ACTION),
				TARGET_USER_ID = CASE WHEN @CLEAR_TARGET_USER_ID THEN NULL ELSE COALESCE(@TARGET_USER_ID, TARGET_USER_ID) END,
				TARGET_GROUP_ID = CASE WHEN @CLEAR_TARGET_GROUP_ID THEN NULL ELSE COALESCE(@TARGET_GROUP_ID, TARGET_GROUP_ID) END,
				NOTIFICATION_TYPE = CASE WHEN @CLEAR_NOTIFICATION_TYPE THEN NULL ELSE COALESCE(@NOTIFICATION_TYPE, NOTIFICATION_TYPE) END,
				CONDITIONS = COALESCE(@CONDITIONS, CONDITIONS),
				IS_ACTIVE = COALESCE(@IS_ACTIVE, IS_ACTIVE)
			WHERE
				ID = @ID
			""",
			parameters =>
			{
				parameters.AddWithValue("@ID", escalationMatrix.Id);
				parameters.AddWithValue("@CLEAR_TARGET_USER_ID", escalationMatrix.ClearTargetUserId);
				parameters.AddWithValue("@CLEAR_TARGET_GROUP_ID", escalationMatrix.ClearTargetGroupId);
				parameters.AddWithValue("@CLEAR_NOTIFICATION_TYPE", escalationMatrix.ClearNotificationType);
#pragma warning disable RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@ASSIGNMENT_GROUP_ID", escalationMatrix.AssignmentGroupId.HasValue ? escalationMatrix.AssignmentGroupId.Value : DBNull.Value);
				parameters.AddWithValue("@LEVEL", escalationMatrix.Level.HasValue ? escalationMatrix.Level.Value : DBNull.Value);
				parameters.AddWithValue("@DELAY_SECONDS", escalationMatrix.DelaySeconds.HasValue ? escalationMatrix.DelaySeconds.Value : DBNull.Value);
				parameters.AddWithValue("@ACTION", NpgsqlDbType.Text, escalationMatrix.Action.HasValue ? ToPostgresLabel(escalationMatrix.Action.Value) : DBNull.Value);
				parameters.AddWithValue("@TARGET_USER_ID", escalationMatrix.TargetUserId.HasValue ? escalationMatrix.TargetUserId.Value : DBNull.Value);
				parameters.AddWithValue("@TARGET_GROUP_ID", escalationMatrix.TargetGroupId.HasValue ? escalationMatrix.TargetGroupId.Value : DBNull.Value);
				parameters.AddWithValue("@NOTIFICATION_TYPE", NpgsqlDbType.Text, escalationMatrix.NotificationType.HasValue ? ToPostgresLabel(escalationMatrix.NotificationType.Value) : DBNull.Value);
				parameters.AddWithValue("@IS_ACTIVE", escalationMatrix.IsActive.HasValue ? escalationMatrix.IsActive.Value : DBNull.Value);
#pragma warning restore RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@CONDITIONS", NpgsqlDbType.Jsonb, escalationMatrix.Conditions ?? (object)DBNull.Value);
			},
			$"Failed to update escalation matrix: {escalationMatrix.Id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Deactivates an escalation matrix in the system by its unique identifier.
	/// Marks the escalation matrix as inactive without deleting the record.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the escalation matrix to deactivate.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the deactivation was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method updates the <c>escalation_matrix</c> table, setting <c>is_active</c> to <c>FALSE</c> for the specified escalation matrix.
	/// The method returns <c>true</c> if the deactivation was successful, or <c>false</c> if the escalation matrix was not found.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool deactivated = await dataOps.DeactivateEscalationMatrixAsync(matrixId);
	/// // deactivated will be true if the escalation matrix was deactivated, false otherwise
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-update.html">PostgreSQL UPDATE Documentation</seealso>
	public async Task<bool> DeactivateEscalationMatrixAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Escalation matrix ID cannot be empty.", nameof(id));
		}

		return await ExecuteChangeAsync(
			"""
			UPDATE
				OPSROTAPLUS.ESCALATION_MATRIX
			SET
				IS_ACTIVE = FALSE
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("@ID", id),
			$"Failed to deactivate escalation matrix: {id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Deletes an <see cref="EscalationMatrix"/> entity from the system by its unique identifier.
	/// Removes the escalation matrix record from the database.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the escalation matrix to delete.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the deletion was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method deletes the record from the <c>escalation_matrix</c> table for the specified unique identifier.
	/// The method returns <c>true</c> if the deletion was successful, or <c>false</c> if the escalation matrix was not found.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool deleted = await dataOps.DeleteEscalationMatrixAsync(matrixId);
	/// // deleted will be true if the escalation matrix was deleted, false otherwise
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-delete.html">PostgreSQL DELETE Documentation</seealso>
	public async Task<bool> DeleteEscalationMatrixAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Escalation matrix ID cannot be empty.", nameof(id));
		}

		return await ExecuteChangeAsync(
			"""
			DELETE
			FROM
				OPSROTAPLUS.ESCALATION_MATRIX
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("@ID", id),
			$"Failed to delete escalation matrix: {id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Maps an <see cref="EscalationAction"/> to the label <c>opsrotaplus.escalation_matrix.action</c> stores.
	/// </summary>
	/// <remarks>
	/// Not <see cref="Enum.ToString()"/>: the labels are lowercase (<c>'notify'</c>, <c>'reassign'</c>) and a check
	/// constraint rejects any other spelling.
	/// </remarks>
	private static string ToPostgresLabel(EscalationAction action) => action switch
	{
		EscalationAction.Notify => "notify",
		EscalationAction.Reassign => "reassign",
		_ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unrecognized escalation action."),
	};

	/// <summary>Maps a label read from <c>opsrotaplus.escalation_matrix.action</c> back to its <see cref="EscalationAction"/> member.</summary>
	/// <param name="label">The stored label.</param>
	/// <returns>The <see cref="EscalationAction"/> member the label names.</returns>
	/// <exception cref="InvalidDataException">Thrown when <paramref name="label"/> names no member.</exception>
	private static EscalationAction ParseEscalationAction(string label) => label switch
	{
		"notify" => EscalationAction.Notify,
		"reassign" => EscalationAction.Reassign,
		_ => throw new InvalidDataException($"Column opsrotaplus.escalation_matrix.action holds the unrecognized label '{label}'."),
	};

	/// <summary>
	/// Maps a <see cref="NotificationType"/> to the label <c>opsrotaplus.escalation_matrix.notification_type</c> stores.
	/// </summary>
	/// <remarks>
	/// The labels are the lowercase snake_case spellings of the members (see the opsrotaplus schema scripts).
	/// </remarks>
	private static string ToPostgresLabel(NotificationType notificationType) => notificationType switch
	{
		NotificationType.Email => "email",
		NotificationType.Sms => "sms",
		NotificationType.PhoneCall => "phone_call",
		NotificationType.PushNotification => "push_notification",
		NotificationType.Webhook => "webhook",
		NotificationType.Slack => "slack",
		NotificationType.MicrosoftTeams => "microsoft_teams",
		_ => throw new ArgumentOutOfRangeException(nameof(notificationType), notificationType, "Unrecognized notification type."),
	};

	/// <summary>Maps a label read from <c>opsrotaplus.escalation_matrix.notification_type</c> back to its <see cref="NotificationType"/> member.</summary>
	/// <param name="label">The stored label.</param>
	/// <returns>The <see cref="NotificationType"/> member the label names.</returns>
	/// <exception cref="InvalidDataException">Thrown when <paramref name="label"/> names no member.</exception>
	private static NotificationType ParseNotificationType(string label) => label switch
	{
		"email" => NotificationType.Email,
		"sms" => NotificationType.Sms,
		"phone_call" => NotificationType.PhoneCall,
		"push_notification" => NotificationType.PushNotification,
		"webhook" => NotificationType.Webhook,
		"slack" => NotificationType.Slack,
		"microsoft_teams" => NotificationType.MicrosoftTeams,
		_ => throw new InvalidDataException($"Column opsrotaplus.escalation_matrix.notification_type holds the unrecognized label '{label}'."),
	};

	#endregion EscalationMatrix

	#region AutomationRule

	/// <summary>
	/// Maps an <see cref="AutomationTool"/> to the label <c>opsrotaplus.automation_rules.tool</c> stores.
	/// </summary>
	/// <remarks>
	/// Not <see cref="Enum.ToString()"/>: the labels are lowercase (<c>'workflow'</c>, <c>'ansible'</c>) and a check
	/// constraint rejects any other spelling.
	/// </remarks>
	private static string ToPostgresLabel(AutomationTool tool) => tool switch
	{
		AutomationTool.Workflow => "workflow",
		AutomationTool.Ansible => "ansible",
		_ => throw new ArgumentOutOfRangeException(nameof(tool), tool, "Unrecognized automation tool."),
	};

	/// <summary>Maps a label read from <c>opsrotaplus.automation_rules.tool</c> back to its <see cref="AutomationTool"/> member.</summary>
	/// <param name="label">The stored label.</param>
	/// <returns>The <see cref="AutomationTool"/> member the label names.</returns>
	/// <exception cref="InvalidDataException">Thrown when <paramref name="label"/> names no member.</exception>
	private static AutomationTool ParseAutomationTool(string label) => label switch
	{
		"workflow" => AutomationTool.Workflow,
		"ansible" => AutomationTool.Ansible,
		_ => throw new InvalidDataException($"Column opsrotaplus.automation_rules.tool holds the unrecognized label '{label}'."),
	};

	/// <summary>
	/// Retrieves an <see cref="AutomationRule"/> entity from the database by its unique identifier.
	/// Enables lookup of automation rule details using a system-assigned GUID.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the automation rule.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{AutomationRule}"/> representing the asynchronous operation that returns the <see cref="AutomationRule"/> entity if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the <c>automation_rules</c> table to retrieve the automation rule entity by its unique identifier.
	/// The unique identifier is typically a GUID assigned to the automation rule in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var rule = await dataOps.GetAutomationRuleByIdAsync(ruleId);
	/// // rule will contain the automation rule entity if found, or null otherwise
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<AutomationRule?> GetAutomationRuleByIdAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Automation rule ID cannot be empty.", nameof(id));
		}

		return await QuerySingleAsync(
			"""
			SELECT
				ID,
				DESCRIPTION,
				SORT_ORDER,
				CONDITIONS,
				TOOL,
				TOOL_CONFIG,
				IS_ACTIVE,
				METADATA,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.AUTOMATION_RULES
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("@ID", id),
			MapAutomationRuleAsync,
			$"Failed to get automation rule by id: {id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves all active <see cref="AutomationRule"/> entities from the database.
	/// Enables enumeration of enabled, non-deleted automation rules for workflow automation.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <c>Task&lt;IReadOnlyList&lt;AutomationRule&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of active automation rules.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when more than <see cref="MaxActiveRows"/> rows are active; no partial list is returned.</exception>
	/// <remarks>
	/// This method queries the <c>automation_rules</c> table for all records with <c>is_active = TRUE</c>.
	/// Active automation rules are those currently enabled and not marked as deleted in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var rules = await dataOps.GetActiveAutomationRulesAsync();
	/// // rules will contain all active automation rules
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<IReadOnlyList<AutomationRule>> GetActiveAutomationRulesAsync(CancellationToken cancellationToken = default)
	{
		return await QueryActiveListAsync(
			"""
			SELECT
				ID,
				DESCRIPTION,
				SORT_ORDER,
				CONDITIONS,
				TOOL,
				TOOL_CONFIG,
				IS_ACTIVE,
				METADATA,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.AUTOMATION_RULES
			WHERE
				IS_ACTIVE = TRUE
			ORDER BY
				SORT_ORDER ASC, ID
			LIMIT
				@LIMIT
			""",
			MapAutomationRuleAsync,
			"Failed to get active automation rules",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves all active <see cref="AutomationRule"/> entities from cache for improved performance.
	/// Enables fast enumeration of enabled, non-deleted automation rules for workflow automation.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <c>Task&lt;IReadOnlyList&lt;AutomationRule&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of active automation rules from cache.
	/// </returns>
	/// <remarks>
	/// This method checks the in-memory cache for active automation rules. If not present, it loads them from the database and populates the cache.
	/// The cache is per instance and holds a list for 30 minutes (measured on a UTC clock), so another node or process that changes
	/// the rules is not seen by this instance until its cached list expires. A load that was already running when one of the
	/// mutators below invalidated the cache does not store its result.
	/// Active automation rules are those currently enabled and not marked as deleted in the system.
	/// The cached list is invalidated by <see cref="CreateAutomationRuleAsync"/>, <see cref="UpdateAutomationRuleAsync"/>,
	/// <see cref="DeactivateAutomationRuleAsync"/>, and <see cref="DeleteAutomationRuleAsync"/>, so the very next
	/// call after any of those re-fetches from the database instead of serving a stale, pre-mutation list.
	/// </remarks>
	/// <example>
	/// <code>
	/// var rules = await dataOps.GetActiveAutomationRulesCachedAsync();
	/// // rules will contain all active automation rules from cache
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<IReadOnlyList<AutomationRule>> GetActiveAutomationRulesCachedAsync(CancellationToken cancellationToken = default)
	{
		return await _cache.GetOrLoadAsync(GetActiveAutomationRulesAsync, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Creates a new <see cref="AutomationRule"/> entity in the system.
	/// Enables registration of automation rules for workflow automation and incident response.
	/// </summary>
	/// <param name="automationRule">The <see cref="AutomationRuleCreateRequest"/> entity containing automation rule details.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Guid}"/> representing the asynchronous operation that returns the unique identifier (GUID) of the newly created automation rule.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="automationRule"/> is null.</exception>
	/// <exception cref="DataException">Thrown when the insertion fails to return a new automation rule ID.</exception>
	/// <remarks>
	/// The automation rule entity must have all required fields populated before calling this method.
	/// This method inserts a new record into the <c>automation_rules</c> table using the provided details.
	/// The method returns the GUID assigned to the automation rule upon successful creation.
	/// On success, invalidates <see cref="GetActiveAutomationRulesCachedAsync"/>'s cached list.
	/// </remarks>
	/// <example>
	/// <code>
	/// var newId = await dataOps.CreateAutomationRuleAsync(new AutomationRuleCreateRequest { ... });
	/// // newId will be the GUID of the newly created automation rule
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso cref="Task{Guid}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-insert.html">PostgreSQL INSERT Documentation</seealso>
	public async Task<Guid> CreateAutomationRuleAsync(AutomationRuleCreateRequest automationRule, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(automationRule);

		return await InsertAsync(
			"""
			INSERT INTO
				OPSROTAPLUS.AUTOMATION_RULES (DESCRIPTION, SORT_ORDER, CONDITIONS, TOOL, TOOL_CONFIG, IS_ACTIVE, METADATA)
			VALUES
				(@DESCRIPTION, @SORT_ORDER, @CONDITIONS, @TOOL, @TOOL_CONFIG, @IS_ACTIVE, @METADATA)
			RETURNING
				ID
			""",
			parameters =>
			{
				parameters.AddWithValue("@DESCRIPTION", automationRule.Description ?? (object)DBNull.Value);
				parameters.AddWithValue("@SORT_ORDER", automationRule.Order);
				parameters.AddWithValue("@CONDITIONS", NpgsqlDbType.Jsonb, automationRule.Conditions);
				parameters.AddWithValue("@TOOL", NpgsqlDbType.Text, ToPostgresLabel(automationRule.Tool));
				parameters.AddWithValue("@TOOL_CONFIG", NpgsqlDbType.Jsonb, automationRule.ToolConfig);
				parameters.AddWithValue("@IS_ACTIVE", automationRule.IsActive);
				parameters.AddWithValue("@METADATA", NpgsqlDbType.Jsonb, automationRule.Metadata);
			},
			"Failed to retrieve the new automation rule ID after insertion.",
			"Failed to create automation rule",
			cancellationToken,
			onInserted: _cache.Invalidate).ConfigureAwait(false);
	}

	/// <summary>
	/// Updates an existing <see cref="AutomationRule"/> entity in the system.
	/// Enables modification of automation rule details by unique identifier.
	/// </summary>
	/// <param name="automationRule">The <see cref="AutomationRuleUpdateRequest"/> entity with updated information.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the update was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="automationRule"/> is null.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="automationRule"/> holds a value for an optional field and also sets its clear flag.</exception>
	/// <remarks>
	/// The automation rule entity must have a valid unique identifier (GUID) to identify which automation rule to update.
	/// Only the fields that need to be updated should be modified in the automation rule entity.
	/// The method returns <c>true</c> if the update was successful, or <c>false</c> if the automation rule was not found.
	/// Either way, invalidates <see cref="GetActiveAutomationRulesCachedAsync"/>'s cached list.
	/// A property that is <see langword="null"/> keeps the stored value; a clear flag of the request sets its field to no value.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool updated = await dataOps.UpdateAutomationRuleAsync(new AutomationRuleUpdateRequest { ... });
	/// // updated will be true if the automation rule was updated, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-update.html">PostgreSQL UPDATE Documentation</seealso>
	public async Task<bool> UpdateAutomationRuleAsync(AutomationRuleUpdateRequest automationRule, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(automationRule);
		ThrowIfSetAndCleared(automationRule.Description is not null, automationRule.ClearDescription, nameof(automationRule.Description), nameof(automationRule));

		// Update command to modify automation rule details based on automation rule ID and only update provided fields, ignoring nulls
		return await ExecuteChangeAsync(
			"""
			UPDATE
				OPSROTAPLUS.AUTOMATION_RULES
			SET
				DESCRIPTION = CASE WHEN @CLEAR_DESCRIPTION THEN NULL ELSE COALESCE(@DESCRIPTION, DESCRIPTION) END,
				SORT_ORDER = COALESCE(@SORT_ORDER, SORT_ORDER),
				CONDITIONS = COALESCE(@CONDITIONS, CONDITIONS),
				TOOL = COALESCE(@TOOL, TOOL),
				TOOL_CONFIG = COALESCE(@TOOL_CONFIG, TOOL_CONFIG),
				IS_ACTIVE = COALESCE(@IS_ACTIVE, IS_ACTIVE),
				METADATA = COALESCE(@METADATA, METADATA)
			WHERE
				ID = @ID
			""",
			parameters =>
			{
				parameters.AddWithValue("@ID", automationRule.Id);
				parameters.AddWithValue("@CLEAR_DESCRIPTION", automationRule.ClearDescription);
				parameters.AddWithValue("@DESCRIPTION", automationRule.Description ?? (object)DBNull.Value);
#pragma warning disable RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@SORT_ORDER", automationRule.Order.HasValue ? automationRule.Order.Value : DBNull.Value);
#pragma warning restore RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@CONDITIONS", automationRule.Conditions ?? (object)DBNull.Value);
				parameters.AddWithValue("@TOOL", NpgsqlDbType.Text, automationRule.Tool.HasValue ? ToPostgresLabel(automationRule.Tool.Value) : DBNull.Value);
				parameters.AddWithValue("@TOOL_CONFIG", automationRule.ToolConfig ?? (object)DBNull.Value);
#pragma warning disable RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@IS_ACTIVE", automationRule.IsActive.HasValue ? automationRule.IsActive.Value : DBNull.Value);
#pragma warning restore RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@METADATA", automationRule.Metadata ?? (object)DBNull.Value);
			},
			$"Failed to update automation rule: {automationRule.Id}",
			cancellationToken,
			onExecuted: _cache.Invalidate).ConfigureAwait(false);
	}

	/// <summary>
	/// Deactivates an automation rule in the system by its unique identifier.
	/// Marks the automation rule as inactive without deleting the record.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the automation rule to deactivate.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the deactivation was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method updates the <c>automation_rules</c> table, setting <c>is_active</c> to <c>FALSE</c> for the specified automation rule.
	/// The method returns <c>true</c> if the deactivation was successful, or <c>false</c> if the automation rule was not found.
	/// Either way, invalidates <see cref="GetActiveAutomationRulesCachedAsync"/>'s cached list.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool deactivated = await dataOps.DeactivateAutomationRuleAsync(ruleId);
	/// // deactivated will be true if the automation rule was deactivated, false otherwise
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-update.html">PostgreSQL UPDATE Documentation</seealso>
	public async Task<bool> DeactivateAutomationRuleAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Automation rule ID cannot be empty.", nameof(id));
		}

		return await ExecuteChangeAsync(
			"""
			UPDATE
				OPSROTAPLUS.AUTOMATION_RULES
			SET
				IS_ACTIVE = FALSE
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("@ID", id),
			$"Failed to deactivate automation rule: {id}",
			cancellationToken,
			onExecuted: _cache.Invalidate).ConfigureAwait(false);
	}

	/// <summary>
	/// Deletes an <see cref="AutomationRule"/> entity from the system by its unique identifier.
	/// Removes the automation rule record from the database.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the automation rule to delete.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the deletion was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method deletes the record from the <c>automation_rules</c> table for the specified unique identifier.
	/// The method returns <c>true</c> if the deletion was successful, or <c>false</c> if the automation rule was not found.
	/// Either way, invalidates <see cref="GetActiveAutomationRulesCachedAsync"/>'s cached list.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool deleted = await dataOps.DeleteAutomationRuleAsync(ruleId);
	/// // deleted will be true if the automation rule was deleted, false otherwise
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-delete.html">PostgreSQL DELETE Documentation</seealso>
	public async Task<bool> DeleteAutomationRuleAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Automation rule ID cannot be empty.", nameof(id));
		}

		return await ExecuteChangeAsync(
			"""
			DELETE
			FROM
				OPSROTAPLUS.AUTOMATION_RULES
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("@ID", id),
			$"Failed to delete automation rule: {id}",
			cancellationToken,
			onExecuted: _cache.Invalidate).ConfigureAwait(false);
	}

	#endregion AutomationRule
}
