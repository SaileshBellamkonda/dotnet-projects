// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

internal sealed partial class OpsRotaPlusDataOperations
{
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

	#endregion ShiftRoster
}
