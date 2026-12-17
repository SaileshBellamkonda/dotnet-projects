// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

internal sealed partial class OpsRotaPlusDataOperations
{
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
}
