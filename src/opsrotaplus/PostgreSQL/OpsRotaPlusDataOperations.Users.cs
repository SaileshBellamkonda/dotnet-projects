// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

internal sealed partial class OpsRotaPlusDataOperations
{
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
}
