// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Defines a contract for asynchronous data operations on OpsRotaPlus domain entities.
/// </summary>
/// <remarks>
/// <para>
/// Supports querying, creation, update, and lifecycle management for Users, Groups, AssignmentGroups, ShiftRoster, AutomationRules, and EscalationMatrix entities.
/// </para>
/// <para>
/// Key features:
/// <list type="bullet">
///   <item>Asynchronous methods with cancellation support</item>
///   <item>Strict validation for all entity operations</item>
///   <item>Cross-system integration using GUIDs and external identifiers</item>
/// </list>
/// </para>
/// </remarks>
public partial interface IOpsRotaPlusDataOperations
{
	#region User

	/// <summary>
	/// Retrieves a user entity by its unique identifier.
	/// Enables precise user lookup using system-assigned GUIDs for robust identity management.
	/// </summary>
	/// <param name="id">The user’s unique <see cref="Guid"/> identifier for lookup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the <see cref="User"/> if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for a user entity matching the provided unique identifier.
	/// If no user is found, <c>null</c> is returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var user = await dataOps.GetUserByIdAsync(userId);
	/// // user will be null if not found
	/// </code>
	/// </example>
	/// <seealso cref="User"/>
	/// <seealso cref="Task{TResult}"/>
	Task<User?> GetUserByIdAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves a user entity by their external identifier for cross-system identity resolution.
	/// Enables robust user lookup using external system IDs such as Azure AD object IDs.
	/// </summary>
	/// <param name="userId">The external identifier <see cref="string"/> of the user for lookup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the <see cref="User"/> if found; otherwise, <c>null</c>.
	/// </returns>
	/// <remarks>
	/// This method queries the underlying data store for a user entity matching the provided external identifier.
	/// The external identifier is typically the ID used in an external system, such as Azure AD.
	/// It is unique among active users only: the active user is returned when there is one, otherwise the inactive user that was
	/// updated last.
	/// If no user is found, <c>null</c> is returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var user = await dataOps.GetUserByExternalIdAsync(&quot;aad-object-id&quot;);
	/// // user will be null if not found
	/// </code>
	/// </example>
	/// <seealso cref="User"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/azure/active-directory/">Azure AD Documentation</seealso>
	Task<User?> GetUserByExternalIdAsync(string userId, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves all active user identifiers for robust identity management and efficient querying.
	/// Enables bulk operations and cross-system lookups using system-assigned GUIDs.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a read-only list of active user <see cref="Guid"/> identifiers.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when more rows are active than the store returns in one list; no partial list is returned.</exception>
	/// <remarks>
	/// This method queries the underlying data store for all user entities that are currently enabled and not marked as deleted.
	/// The returned GUIDs can be used for further user-specific operations or cross-system integrations.
	/// </remarks>
	/// <example>
	/// <code>
	/// var activeUserIds = await dataOps.GetActiveUserIdsAsync();
	/// // activeUserIds contains all enabled user GUIDs
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	Task<IReadOnlyList<Guid>> GetActiveUserIdsAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves all active user entities for robust identity management and efficient querying.
	/// Enables bulk operations and cross-system lookups using system-assigned GUIDs.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a read-only list of active <see cref="User"/> entities.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when more rows are active than the store returns in one list; no partial list is returned.</exception>
	/// <remarks>
	/// This method queries the underlying data store for all user entities that are currently enabled and not marked as deleted.
	/// The returned users can be used for further user-specific operations or cross-system integrations.
	/// </remarks>
	/// <example>
	/// <code>
	/// var activeUsers = await dataOps.GetActiveUsersAsync();
	/// // activeUsers contains all enabled user entities
	/// </code>
	/// </example>
	/// <seealso cref="User"/>
	/// <seealso cref="Task{TResult}"/>
	Task<IReadOnlyList<User>> GetActiveUsersAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves user entities by their unique identifiers for bulk lookup and cross-system operations.
	/// Enables efficient querying of multiple users using system-assigned GUIDs.
	/// </summary>
	/// <param name="ids">The collection of user unique <see cref="Guid"/> identifiers for lookup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a read-only list of <see cref="User"/> entities matching the provided identifiers.
	/// </returns>
	/// <remarks>
	/// This method queries the underlying data store for user entities matching the provided unique identifiers.
	/// Only users that exist and are enabled will be returned; missing or deleted users are excluded.
	/// </remarks>
	/// <example>
	/// <code>
	/// var users = await dataOps.GetUsersByIdsAsync(new[] { userId1, userId2 });
	/// // users contains all found and enabled user entities
	/// </code>
	/// </example>
	/// <seealso cref="User"/>
	/// <seealso cref="Task{TResult}"/>
	Task<IReadOnlyList<User>> GetUsersByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);

	/// <summary>
	/// Creates a new user entity in the system and returns the assigned unique identifier.
	/// Enables robust user onboarding with strict validation of required fields.
	/// </summary>
	/// <param name="user">The <see cref="UserCreateRequest"/> containing user details for creation.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the unique <see cref="Guid"/> assigned to the newly created user.
	/// </returns>
	/// <remarks>
	/// This method validates the <see cref="UserCreateRequest"/> and persists the user entity to the underlying data store.
	/// Upon successful creation, the system-assigned GUID is returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var newUserId = await dataOps.CreateUserAsync(newUserRequest);
	/// // newUserId will be the GUID of the created user
	/// </code>
	/// </example>
	/// <seealso cref="UserCreateRequest"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<Guid> CreateUserAsync(UserCreateRequest user, CancellationToken cancellationToken = default);

	/// <summary>
	/// Updates an existing user entity in the system with new information.
	/// Enables robust user profile management and ensures strict validation of updated fields.
	/// </summary>
	/// <param name="user">The <see cref="UserUpdateRequest"/> containing updated user details.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the update was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="user"/> holds a value for an optional field and also sets its clear flag.</exception>
	/// <remarks>
	/// A new external identifier that another active user holds is refused by the data store, as when a user is created.
	/// This method validates the <see cref="UserUpdateRequest"/> and applies the changes to the underlying data store.
	/// Only the fields present in the update request are modified; other fields remain unchanged.
	/// Returns <c>true</c> if the user was found and updated, or <c>false</c> if the user does not exist.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.UpdateUserAsync(updateRequest);
	/// // success will be true if the user was updated, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="UserUpdateRequest"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> UpdateUserAsync(UserUpdateRequest user, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deactivates a user in the system by their unique identifier.
	/// Enables robust user lifecycle management by marking the user as inactive without permanent deletion.
	/// </summary>
	/// <param name="id">The user’s unique <see cref="Guid"/> identifier for deactivation.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the deactivation was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method updates the user entity in the underlying data store to mark it as inactive.
	/// The unique identifier is typically a system-assigned GUID.
	/// Returns <c>true</c> if the user was found and deactivated, or <c>false</c> if the user does not exist.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.DeactivateUserAsync(userId);
	/// // success will be true if the user was deactivated, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> DeactivateUserAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deletes a user entity from the system by their unique identifier.
	/// Enables robust user lifecycle management by permanently removing the user record.
	/// </summary>
	/// <param name="id">The user’s unique <see cref="Guid"/> identifier for deletion.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the deletion was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for a user entity matching the provided unique identifier and removes it permanently.
	/// Returns <c>true</c> if the user was found and deleted, or <c>false</c> if the user does not exist.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.DeleteUserAsync(userId);
	/// // success will be true if the user was deleted, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> DeleteUserAsync(Guid id, CancellationToken cancellationToken = default);

	#endregion User
}
