// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

internal sealed partial class OpsRotaPlusDataOperations
{
	#region ShiftRoster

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
}
