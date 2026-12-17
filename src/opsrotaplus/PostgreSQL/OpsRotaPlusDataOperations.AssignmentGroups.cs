// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

internal sealed partial class OpsRotaPlusDataOperations
{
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
}
