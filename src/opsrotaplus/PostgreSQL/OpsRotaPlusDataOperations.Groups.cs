// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

internal sealed partial class OpsRotaPlusDataOperations
{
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
}
