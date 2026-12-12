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
public interface IOpsRotaPlusDataOperations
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

	#region Group

	/// <summary>
	/// Retrieves a group entity by its unique identifier.
	/// Enables precise group lookup using system-assigned GUIDs for robust group management.
	/// </summary>
	/// <param name="id">The group’s unique <see cref="Guid"/> identifier for lookup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the <see cref="Group"/> if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for a group entity matching the provided unique identifier.
	/// If no group is found, <c>null</c> is returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var group = await dataOps.GetGroupByIdAsync(groupId);
	/// // group will be null if not found
	/// </code>
	/// </example>
	/// <seealso cref="Group"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<Group?> GetGroupByIdAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves a group entity by its name for cross-system group resolution.
	/// Enables robust group lookup using unique group names.
	/// </summary>
	/// <param name="name">The group name <see cref="string"/> for lookup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the <see cref="Group"/> if found; otherwise, <c>null</c>.
	/// </returns>
	/// <remarks>
	/// This method queries the underlying data store for a group entity matching the provided name.
	/// Group names are expected to be unique within the system.
	/// If no group is found, <c>null</c> is returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var group = await dataOps.GetGroupByNameAsync(&quot;OpsTeam&quot;);
	/// // group will be null if not found
	/// </code>
	/// </example>
	/// <seealso cref="Group"/>
	/// <seealso cref="Task{TResult}"/>
	Task<Group?> GetGroupByNameAsync(string name, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves all active group identifiers for robust group management and efficient querying.
	/// Enables bulk operations and cross-system lookups using system-assigned GUIDs.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a read-only list of active group <see cref="Guid"/> identifiers.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when more rows are active than the store returns in one list; no partial list is returned.</exception>
	/// <remarks>
	/// This method queries the underlying data store for all group entities that are currently enabled and not marked as deleted.
	/// The identifiers are in ascending order.
	/// The returned GUIDs can be used for further group-specific operations or cross-system integrations.
	/// </remarks>
	/// <example>
	/// <code>
	/// var activeGroupIds = await dataOps.GetActiveGroupIdsAsync();
	/// // activeGroupIds contains all enabled group GUIDs
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	Task<IReadOnlyList<Guid>> GetActiveGroupIdsAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves all active group entities for robust group management and efficient querying.
	/// Enables bulk operations and cross-system lookups using system-assigned GUIDs.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a read-only list of active <see cref="Group"/> entities.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when more rows are active than the store returns in one list; no partial list is returned.</exception>
	/// <remarks>
	/// This method queries the underlying data store for all group entities that are currently enabled and not marked as deleted.
	/// The returned groups can be used for further group-specific operations or cross-system integrations.
	/// </remarks>
	/// <example>
	/// <code>
	/// var activeGroups = await dataOps.GetActiveGroupsAsync();
	/// // activeGroups contains all enabled group entities
	/// </code>
	/// </example>
	/// <seealso cref="Group"/>
	/// <seealso cref="Task{TResult}"/>
	Task<IReadOnlyList<Group>> GetActiveGroupsAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Creates a new group entity in the system and returns the assigned unique identifier.
	/// Enables robust group onboarding with strict validation of required fields.
	/// </summary>
	/// <param name="group">The <see cref="GroupCreateRequest"/> containing group details for creation.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the unique <see cref="Guid"/> assigned to the newly created group.
	/// </returns>
	/// <remarks>
	/// This method validates the <see cref="GroupCreateRequest"/> and persists the group entity to the underlying data store.
	/// Upon successful creation, the system-assigned GUID is returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var newGroupId = await dataOps.CreateGroupAsync(newGroupRequest);
	/// // newGroupId will be the GUID of the created group
	/// </code>
	/// </example>
	/// <seealso cref="GroupCreateRequest"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<Guid> CreateGroupAsync(GroupCreateRequest group, CancellationToken cancellationToken = default);

	/// <summary>
	/// Updates an existing group entity in the system with new information.
	/// Enables robust group profile management and ensures strict validation of updated fields.
	/// </summary>
	/// <param name="group">The <see cref="GroupUpdateRequest"/> containing updated group details.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the update was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="group"/> holds a value for an optional field and also sets its clear flag.</exception>
	/// <remarks>
	/// This method validates the <see cref="GroupUpdateRequest"/> and applies the changes to the underlying data store.
	/// Only the fields present in the update request are modified; other fields remain unchanged.
	/// Returns <c>true</c> if the group was found and updated, or <c>false</c> if the group does not exist.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.UpdateGroupAsync(updateRequest);
	/// // success will be true if the group was updated, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="GroupUpdateRequest"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> UpdateGroupAsync(GroupUpdateRequest group, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deactivates a group in the system by its unique identifier.
	/// Enables robust group lifecycle management by marking the group as inactive without permanent deletion.
	/// </summary>
	/// <param name="id">The group’s unique <see cref="Guid"/> identifier for deactivation.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the deactivation was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method updates the group entity in the underlying data store to mark it as inactive.
	/// The unique identifier is typically a system-assigned GUID.
	/// Returns <c>true</c> if the group was found and deactivated, or <c>false</c> if the group does not exist.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.DeactivateGroupAsync(groupId);
	/// // success will be true if the group was deactivated, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> DeactivateGroupAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deletes a group entity from the system by its unique identifier.
	/// Enables robust group lifecycle management by permanently removing the group record.
	/// </summary>
	/// <param name="id">The group’s unique <see cref="Guid"/> identifier for deletion.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the deletion was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for a group entity matching the provided unique identifier and removes it permanently.
	/// Returns <c>true</c> if the group was found and deleted, or <c>false</c> if the group does not exist.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.DeleteGroupAsync(groupId);
	/// // success will be true if the group was deleted, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> DeleteGroupAsync(Guid id, CancellationToken cancellationToken = default);

	#endregion Group

	#region User-Group Membership

	/// <summary>
	/// Adds a user to a group for robust membership management and access control.
	/// Enables dynamic user-group associations using system-assigned GUIDs.
	/// </summary>
	/// <param name="userId">The user’s unique <see cref="Guid"/> identifier for membership assignment.</param>
	/// <param name="groupId">The group’s unique <see cref="Guid"/> identifier for membership assignment.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the user was added to the group; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="userId"/> or <paramref name="groupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method validates the provided identifiers and associates the user with the specified group in the underlying data store.
	/// Returns <c>true</c> if the user was successfully added, or <c>false</c> if the user or group does not exist, or if the user is already a member.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.AddUserToGroupAsync(userId, groupId);
	/// // success will be true if the user was added, false otherwise
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	Task<bool> AddUserToGroupAsync(Guid userId, Guid groupId, CancellationToken cancellationToken = default);

	/// <summary>
	/// Removes a user from a group for robust membership management and access control.
	/// Enables dynamic user-group dissociation using system-assigned GUIDs.
	/// </summary>
	/// <param name="userId">The user’s unique <see cref="Guid"/> identifier for membership removal.</param>
	/// <param name="groupId">The group’s unique <see cref="Guid"/> identifier for membership removal.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the user was removed from the group; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="userId"/> or <paramref name="groupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method validates the provided identifiers and dissociates the user from the specified group in the underlying data store.
	/// Returns <c>true</c> if the user was successfully removed, or <c>false</c> if the user or group does not exist, or if the user is not a member.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.RemoveUserFromGroupAsync(userId, groupId);
	/// // success will be true if the user was removed, false otherwise
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	Task<bool> RemoveUserFromGroupAsync(Guid userId, Guid groupId, CancellationToken cancellationToken = default);

	/// <summary>
	/// Checks if a user is a member of a group for robust access control and auditing.
	/// Enables precise membership queries using system-assigned GUIDs.
	/// </summary>
	/// <param name="userId">The user’s unique <see cref="Guid"/> identifier for membership check.</param>
	/// <param name="groupId">The group’s unique <see cref="Guid"/> identifier for membership check.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the user is a member of the group; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="userId"/> or <paramref name="groupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method validates the provided identifiers and queries the underlying data store for membership status.
	/// Returns <c>true</c> if the user is a member, or <c>false</c> if the user or group does not exist, or if the user is not a member.
	/// </remarks>
	/// <example>
	/// <code>
	/// var isMember = await dataOps.IsUserInGroupAsync(userId, groupId);
	/// // isMember will be true if the user is a member, false otherwise
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	Task<bool> IsUserInGroupAsync(Guid userId, Guid groupId, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves all active users in a given group for robust membership management and efficient querying.
	/// Enables bulk user retrieval using system-assigned GUIDs.
	/// </summary>
	/// <param name="groupId">The group’s unique <see cref="Guid"/> identifier for user lookup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a read-only list of active <see cref="User"/> entities in the specified group.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="groupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for all active users associated with the specified group.
	/// Active users are those currently enabled and not marked as deleted.
	/// </remarks>
	/// <example>
	/// <code>
	/// var users = await dataOps.GetActiveUsersInGroupAsync(groupId);
	/// // users contains all enabled user entities in the group
	/// </code>
	/// </example>
	/// <seealso cref="User"/>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	Task<IReadOnlyList<User>> GetActiveUsersInGroupAsync(Guid groupId, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves all active groups for a given user for robust membership management and efficient querying.
	/// Enables bulk group retrieval using system-assigned GUIDs.
	/// </summary>
	/// <param name="userId">The user’s unique <see cref="Guid"/> identifier for group lookup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a read-only list of active <see cref="Group"/> entities the user belongs to.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="userId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for all active groups associated with the specified user.
	/// Active groups are those currently enabled and not marked as deleted.
	/// </remarks>
	/// <example>
	/// <code>
	/// var groups = await dataOps.GetActiveGroupsForUserAsync(userId);
	/// // groups contains all enabled group entities for the user
	/// </code>
	/// </example>
	/// <seealso cref="Group"/>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	Task<IReadOnlyList<Group>> GetActiveGroupsForUserAsync(Guid userId, CancellationToken cancellationToken = default);

	#endregion User-Group Membership

	#region AssignmentGroup

	/// <summary>
	/// Retrieves an assignment group entity by its unique identifier for robust group management and cross-system operations.
	/// Enables precise assignment group lookup using system-assigned GUIDs.
	/// </summary>
	/// <param name="id">The assignment group’s unique <see cref="Guid"/> identifier for lookup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the <see cref="AssignmentGroup"/> if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for an assignment group entity matching the provided unique identifier.
	/// If no assignment group is found, <c>null</c> is returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var group = await dataOps.GetAssignmentGroupByIdAsync(groupId);
	/// // group will be null if not found
	/// </code>
	/// </example>
	/// <seealso cref="AssignmentGroup"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<AssignmentGroup?> GetAssignmentGroupByIdAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves an assignment group entity by its external identifier for cross-system group resolution.
	/// Enables robust assignment group lookup using external system IDs such as Azure AD object IDs.
	/// </summary>
	/// <param name="groupId">The external identifier <see cref="string"/> of the assignment group for lookup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the <see cref="AssignmentGroup"/> if found; otherwise, <c>null</c>.
	/// </returns>
	/// <remarks>
	/// This method queries the underlying data store for an assignment group entity matching the provided external identifier.
	/// The external identifier is typically the ID used in an external system, such as Azure AD.
	/// If no assignment group is found, <c>null</c> is returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var group = await dataOps.GetAssignmentGroupByExternalIdAsync(&quot;aad-group-id&quot;);
	/// // group will be null if not found
	/// </code>
	/// </example>
	/// <seealso cref="AssignmentGroup"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/azure/active-directory/">Azure AD Documentation</seealso>
	Task<AssignmentGroup?> GetAssignmentGroupByExternalIdAsync(string groupId, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves an assignment group entity by its name for robust group management and cross-system operations.
	/// Enables precise assignment group lookup using unique group names.
	/// </summary>
	/// <param name="groupName">The assignment group name <see cref="string"/> for lookup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the <see cref="AssignmentGroup"/> if found; otherwise, <c>null</c>.
	/// </returns>
	/// <remarks>
	/// This method queries the underlying data store for an assignment group entity matching the provided name.
	/// Assignment group names are expected to be unique within the system.
	/// If no assignment group is found, <c>null</c> is returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var group = await dataOps.GetAssignmentGroupByNameAsync(&quot;OpsAssignmentGroup&quot;);
	/// // group will be null if not found
	/// </code>
	/// </example>
	/// <seealso cref="AssignmentGroup"/>
	/// <seealso cref="Task{TResult}"/>
	Task<AssignmentGroup?> GetAssignmentGroupByNameAsync(string groupName, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves all active assignment group entities for robust group management and efficient querying.
	/// Enables bulk operations and cross-system lookups using system-assigned GUIDs.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a read-only list of active <see cref="AssignmentGroup"/> entities.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when more rows are active than the store returns in one list; no partial list is returned.</exception>
	/// <remarks>
	/// This method queries the underlying data store for all assignment group entities that are currently enabled and not marked as deleted.
	/// The returned assignment groups can be used for further group-specific operations or cross-system integrations.
	/// </remarks>
	/// <example>
	/// <code>
	/// var groups = await dataOps.GetActiveAssignmentGroupsAsync();
	/// // groups contains all enabled assignment group entities
	/// </code>
	/// </example>
	/// <seealso cref="AssignmentGroup"/>
	/// <seealso cref="Task{TResult}"/>
	Task<IReadOnlyList<AssignmentGroup>> GetActiveAssignmentGroupsAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Creates a new assignment group entity in the system and returns the assigned unique identifier.
	/// Enables robust assignment group onboarding with strict validation of required fields.
	/// </summary>
	/// <param name="assignmentGroup">The <see cref="AssignmentGroupCreateRequest"/> containing assignment group details for creation.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the unique <see cref="Guid"/> assigned to the newly created assignment group.
	/// </returns>
	/// <remarks>
	/// This method validates the <see cref="AssignmentGroupCreateRequest"/> and persists the assignment group entity to the underlying data store.
	/// Upon successful creation, the system-assigned GUID is returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var newGroupId = await dataOps.CreateAssignmentGroupAsync(newAssignmentGroupRequest);
	/// // newGroupId will be the GUID of the created assignment group
	/// </code>
	/// </example>
	/// <seealso cref="AssignmentGroupCreateRequest"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<Guid> CreateAssignmentGroupAsync(AssignmentGroupCreateRequest assignmentGroup, CancellationToken cancellationToken = default);

	/// <summary>
	/// Updates an existing assignment group entity in the system with new information.
	/// Enables robust assignment group management and ensures strict validation of updated fields.
	/// </summary>
	/// <param name="assignmentGroup">The <see cref="AssignmentGroupUpdateRequest"/> containing updated assignment group details.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the update was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="assignmentGroup"/> holds a value for an optional field and also sets its clear flag.</exception>
	/// <remarks>
	/// This method validates the <see cref="AssignmentGroupUpdateRequest"/> and applies the changes to the underlying data store.
	/// Only the fields present in the update request are modified; other fields remain unchanged.
	/// Returns <c>true</c> if the assignment group was found and updated, or <c>false</c> if the assignment group does not exist.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.UpdateAssignmentGroupAsync(updateRequest);
	/// // success will be true if the assignment group was updated, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="AssignmentGroupUpdateRequest"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> UpdateAssignmentGroupAsync(AssignmentGroupUpdateRequest assignmentGroup, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deactivates an assignment group in the system by its unique identifier.
	/// Enables robust assignment group lifecycle management by marking the group as inactive without permanent deletion.
	/// </summary>
	/// <param name="id">The assignment group’s unique <see cref="Guid"/> identifier for deactivation.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the deactivation was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method updates the assignment group entity in the underlying data store to mark it as inactive.
	/// The unique identifier is typically a system-assigned GUID.
	/// Returns <c>true</c> if the assignment group was found and deactivated, or <c>false</c> if the assignment group does not exist.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.DeactivateAssignmentGroupAsync(groupId);
	/// // success will be true if the assignment group was deactivated, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> DeactivateAssignmentGroupAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deletes an assignment group entity from the system by its unique identifier.
	/// Enables robust assignment group lifecycle management by permanently removing the assignment group record.
	/// </summary>
	/// <param name="id">The assignment group’s unique <see cref="Guid"/> identifier for deletion.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the deletion was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for an assignment group entity matching the provided unique identifier and removes it permanently.
	/// Returns <c>true</c> if the assignment group was found and deleted, or <c>false</c> if the assignment group does not exist.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.DeleteAssignmentGroupAsync(groupId);
	/// // success will be true if the assignment group was deleted, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> DeleteAssignmentGroupAsync(Guid id, CancellationToken cancellationToken = default);

	#endregion AssignmentGroup

	#region ShiftRoster

	/// <summary>
	/// Retrieves a shift roster entity by its unique identifier for robust shift management and cross-system operations.
	/// Enables precise shift roster lookup using system-assigned GUIDs.
	/// </summary>
	/// <param name="id">The shift roster’s unique <see cref="Guid"/> identifier for lookup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the <see cref="ShiftRoster"/> if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for a shift roster entity matching the provided unique identifier.
	/// If no shift roster is found, <c>null</c> is returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var roster = await dataOps.GetShiftRosterByIdAsync(rosterId);
	/// // roster will be null if not found
	/// </code>
	/// </example>
	/// <seealso cref="ShiftRoster"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<ShiftRoster?> GetShiftRosterByIdAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves all shift rosters for a given assignment group within a specified date range for robust scheduling and reporting.
	/// Enables bulk shift roster retrieval using system-assigned GUIDs and date filters.
	/// </summary>
	/// <param name="assignmentGroupId">The assignment group’s unique <see cref="Guid"/> identifier for roster lookup.</param>
	/// <param name="startDate">The <see cref="DateTime"/> start of the window. A shift that ends at or before it is not returned.</param>
	/// <param name="endDate">The <see cref="DateTime"/> end of the window. A shift that starts at or after it is not returned.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a read-only list of <see cref="ShiftRoster"/> entities associated with the specified assignment group and date range.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="assignmentGroupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for all shift rosters linked to the specified assignment group that overlap the provided window,
	/// including a shift that starts before it or ends after it. A window whose end is before its start returns nothing.
	/// A <see cref="DateTime"/> of kind <see cref="DateTimeKind.Local"/> is converted to UTC, and one of kind <see cref="DateTimeKind.Unspecified"/> is taken to be UTC.
	/// </remarks>
	/// <example>
	/// <code>
	/// var rosters = await dataOps.GetShiftRostersByAssignmentGroupAsync(groupId, start, end);
	/// // rosters contains all shift rosters for the group in the date range
	/// </code>
	/// </example>
	/// <seealso cref="ShiftRoster"/>
	/// <seealso cref="Guid"/>
	/// <seealso cref="DateTime"/>
	/// <seealso cref="Task{TResult}"/>
	Task<IReadOnlyList<ShiftRoster>> GetShiftRostersByAssignmentGroupAsync(Guid assignmentGroupId, DateTime startDate, DateTime endDate, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves all shift rosters for a given user within a specified date range for robust scheduling and reporting.
	/// Enables bulk shift roster retrieval using system-assigned GUIDs and date filters.
	/// </summary>
	/// <param name="userId">The user’s unique <see cref="Guid"/> identifier for roster lookup.</param>
	/// <param name="startDate">The <see cref="DateTime"/> start of the window. A shift that ends at or before it is not returned.</param>
	/// <param name="endDate">The <see cref="DateTime"/> end of the window. A shift that starts at or after it is not returned.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a read-only list of <see cref="ShiftRoster"/> entities associated with the specified user and date range.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="userId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for all shift rosters linked to the specified user that overlap the provided window,
	/// including a shift that starts before it or ends after it. A window whose end is before its start returns nothing.
	/// A <see cref="DateTime"/> of kind <see cref="DateTimeKind.Local"/> is converted to UTC, and one of kind <see cref="DateTimeKind.Unspecified"/> is taken to be UTC.
	/// </remarks>
	/// <example>
	/// <code>
	/// var rosters = await dataOps.GetShiftRostersByUserAsync(userId, start, end);
	/// // rosters contains all shift rosters for the user in the date range
	/// </code>
	/// </example>
	/// <seealso cref="ShiftRoster"/>
	/// <seealso cref="Guid"/>
	/// <seealso cref="DateTime"/>
	/// <seealso cref="Task{TResult}"/>
	Task<IReadOnlyList<ShiftRoster>> GetShiftRostersByUserAsync(Guid userId, DateTime startDate, DateTime endDate, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves all current shift rosters for a given assignment group for real-time scheduling and monitoring.
	/// Enables efficient querying of active shifts using system-assigned GUIDs.
	/// </summary>
	/// <param name="assignmentGroupId">The assignment group’s unique <see cref="Guid"/> identifier for current shift lookup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a read-only list of current <see cref="ShiftRoster"/> entities for the specified assignment group.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="assignmentGroupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for all shift rosters that are currently active for the specified assignment group.
	/// A shift covers its start and not its end, so at a handover only the incoming shift is current.
	/// </remarks>
	/// <example>
	/// <code>
	/// var currentShifts = await dataOps.GetCurrentShiftsForGroupAsync(groupId);
	/// // currentShifts contains all active shift rosters for the group
	/// </code>
	/// </example>
	/// <seealso cref="ShiftRoster"/>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	Task<IReadOnlyList<ShiftRoster>> GetCurrentShiftsForGroupAsync(Guid assignmentGroupId, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves all future shift rosters for a given assignment group up to a specified date.
	/// Enables proactive scheduling and reporting by filtering future shifts using system-assigned GUIDs and date boundaries.
	/// </summary>
	/// <param name="assignmentGroupId">The assignment group’s unique <see cref="Guid"/> identifier for future shift lookup.</param>
	/// <param name="toDate">The <see cref="DateTime"/> upper bound. A shift that starts at or after it is not returned.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a read-only list of future <see cref="ShiftRoster"/> entities associated with the specified assignment group.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="assignmentGroupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for all shift rosters linked to the specified assignment group that have not started yet and start before <paramref name="toDate"/>. Such a shift may end after it.
	/// A <see cref="DateTime"/> of kind <see cref="DateTimeKind.Local"/> is converted to UTC, and one of kind <see cref="DateTimeKind.Unspecified"/> is taken to be UTC.
	/// </remarks>
	/// <example>
	/// <code>
	/// var futureShifts = await dataOps.GetFutureShiftsForGroupAsync(groupId, DateTime.UtcNow.AddDays(30));
	/// // futureShifts contains all upcoming shift rosters for the group
	/// </code>
	/// </example>
	/// <seealso cref="ShiftRoster"/>
	/// <seealso cref="Guid"/>
	/// <seealso cref="DateTime"/>
	/// <seealso cref="Task{TResult}"/>
	Task<IReadOnlyList<ShiftRoster>> GetFutureShiftsForGroupAsync(Guid assignmentGroupId, DateTime toDate, CancellationToken cancellationToken = default);

	/// <summary>
	/// Creates a new shift roster entity in the system and returns the assigned unique identifier.
	/// Enables robust shift scheduling with strict validation of required fields.
	/// </summary>
	/// <param name="shiftRoster">The <see cref="ShiftRosterCreateRequest"/> containing shift roster details for creation.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the unique <see cref="Guid"/> assigned to the newly created shift roster.
	/// </returns>
	/// <remarks>
	/// This method validates the <see cref="ShiftRosterCreateRequest"/> and persists the shift roster entity to the underlying data store.
	/// Upon successful creation, the system-assigned GUID is returned.
	/// A <see cref="DateTime"/> of kind <see cref="DateTimeKind.Local"/> is converted to UTC, and one of kind <see cref="DateTimeKind.Unspecified"/> is taken to be UTC.
	/// </remarks>
	/// <example>
	/// <code>
	/// var newRosterId = await dataOps.CreateShiftRosterAsync(newRosterRequest);
	/// // newRosterId will be the GUID of the created shift roster
	/// </code>
	/// </example>
	/// <seealso cref="ShiftRosterCreateRequest"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<Guid> CreateShiftRosterAsync(ShiftRosterCreateRequest shiftRoster, CancellationToken cancellationToken = default);

	/// <summary>
	/// Updates an existing shift roster entity in the system with new information.
	/// Enables robust shift management and ensures strict validation of updated fields.
	/// </summary>
	/// <param name="shiftRoster">The <see cref="ShiftRosterUpdateRequest"/> containing updated shift roster details.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the update was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <remarks>
	/// This method validates the <see cref="ShiftRosterUpdateRequest"/> and applies the changes to the underlying data store.
	/// Only the fields present in the update request are modified; other fields remain unchanged.
	/// Returns <c>true</c> if the shift roster was found and updated, or <c>false</c> if the shift roster does not exist.
	/// A <see cref="DateTime"/> of kind <see cref="DateTimeKind.Local"/> is converted to UTC, and one of kind <see cref="DateTimeKind.Unspecified"/> is taken to be UTC.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.UpdateShiftRosterAsync(updateRequest);
	/// // success will be true if the shift roster was updated, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="ShiftRosterUpdateRequest"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> UpdateShiftRosterAsync(ShiftRosterUpdateRequest shiftRoster, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deletes a shift roster entity from the system by its unique identifier.
	/// Enables robust shift lifecycle management by permanently removing the shift roster record.
	/// </summary>
	/// <param name="id">The shift roster’s unique <see cref="Guid"/> identifier for deletion.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the deletion was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for a shift roster entity matching the provided unique identifier and removes it permanently.
	/// Returns <c>true</c> if the shift roster was found and deleted, or <c>false</c> if the shift roster does not exist.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.DeleteShiftRosterAsync(rosterId);
	/// // success will be true if the shift roster was deleted, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> DeleteShiftRosterAsync(Guid id, CancellationToken cancellationToken = default);

	#endregion ShiftRoster

	#region EscalationMatrix

	/// <summary>
	/// Retrieves an escalation matrix entity by its unique identifier for robust escalation management and cross-system operations.
	/// Enables precise escalation matrix lookup using system-assigned GUIDs.
	/// </summary>
	/// <param name="id">The escalation matrix’s unique <see cref="Guid"/> identifier for lookup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the <see cref="EscalationMatrix"/> if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for an escalation matrix entity matching the provided unique identifier.
	/// If no escalation matrix is found, <c>null</c> is returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var matrix = await dataOps.GetEscalationMatrixByIdAsync(matrixId);
	/// // matrix will be null if not found
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<EscalationMatrix?> GetEscalationMatrixByIdAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves all active escalation matrix entities for robust escalation management and efficient querying.
	/// Enables bulk operations and cross-system lookups using system-assigned GUIDs.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a read-only list of active <see cref="EscalationMatrix"/> entities.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when more rows are active than the store returns in one list; no partial list is returned.</exception>
	/// <remarks>
	/// This method queries the underlying data store for all escalation matrix entities that are currently enabled and not marked as deleted.
	/// The returned matrices can be used for further escalation-specific operations or cross-system integrations.
	/// </remarks>
	/// <example>
	/// <code>
	/// var activeMatrices = await dataOps.GetActiveEscalationMatricesAsync();
	/// // activeMatrices contains all enabled escalation matrix entities
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso cref="Task{TResult}"/>
	Task<IReadOnlyList<EscalationMatrix>> GetActiveEscalationMatricesAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves all escalation matrix entities for a given assignment group for robust escalation management and efficient querying.
	/// Enables bulk matrix retrieval using system-assigned GUIDs.
	/// </summary>
	/// <param name="assignmentGroupId">The assignment group’s unique <see cref="Guid"/> identifier for matrix lookup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a read-only list of <see cref="EscalationMatrix"/> entities associated with the specified assignment group.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="assignmentGroupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for the active escalation matrices linked to the specified assignment group, by level.
	/// A deactivated matrix is read only by <see cref="GetEscalationMatrixByIdAsync"/>.
	/// </remarks>
	/// <example>
	/// <code>
	/// var matrices = await dataOps.GetEscalationMatricesByAssignmentGroupIdAsync(groupId);
	/// // matrices contains the active escalation matrices of the group
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	Task<IReadOnlyList<EscalationMatrix>> GetEscalationMatricesByAssignmentGroupIdAsync(Guid assignmentGroupId, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves the first level escalation matrix for a given assignment group for robust escalation management and efficient querying.
	/// Enables precise retrieval of the initial escalation step using system-assigned GUIDs.
	/// </summary>
	/// <param name="assignmentGroupId">The assignment group’s unique <see cref="Guid"/> identifier for matrix lookup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the first level <see cref="EscalationMatrix"/> if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="assignmentGroupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for the active escalation matrix with the lowest level of the specified assignment group.
	/// </remarks>
	/// <example>
	/// <code>
	/// var firstLevel = await dataOps.GetFirstLevelEscalationMatrixAsync(groupId);
	/// // firstLevel will be null if not found
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	Task<EscalationMatrix?> GetFirstLevelEscalationMatrixAsync(Guid assignmentGroupId, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves the next level escalation matrix for a given assignment group and current escalation level.
	/// Enables stepwise escalation management by querying the next escalation step using system-assigned GUIDs and escalation levels.
	/// </summary>
	/// <param name="assignmentGroupId">The assignment group’s unique <see cref="Guid"/> identifier for escalation lookup.</param>
	/// <param name="currentLevel">The current escalation <see cref="int"/> level for determining the next step.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the next level <see cref="EscalationMatrix"/> if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="assignmentGroupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for the active escalation matrix at the next level for the specified assignment group.
	/// If there is no next level, <c>null</c> is returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var nextMatrix = await dataOps.GetNextEscalationMatrixAsync(groupId, currentLevel);
	/// // nextMatrix will be null if there is no next escalation level
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso cref="Task{TResult}"/>
	Task<EscalationMatrix?> GetNextEscalationMatrixAsync(Guid assignmentGroupId, int currentLevel, CancellationToken cancellationToken = default);

	/// <summary>
	/// Creates a new escalation matrix entity in the system and returns the assigned unique identifier.
	/// Enables robust escalation onboarding with strict validation of required fields.
	/// </summary>
	/// <param name="escalationMatrix">The <see cref="EscalationMatrixCreateRequest"/> containing escalation matrix details for creation.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the unique <see cref="Guid"/> assigned to the newly created escalation matrix.
	/// </returns>
	/// <remarks>
	/// This method validates the <see cref="EscalationMatrixCreateRequest"/> and persists the escalation matrix entity to the underlying data store.
	/// Upon successful creation, the system-assigned GUID is returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var newMatrixId = await dataOps.CreateEscalationMatrixAsync(newMatrixRequest);
	/// // newMatrixId will be the GUID of the created escalation matrix
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrixCreateRequest"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<Guid> CreateEscalationMatrixAsync(EscalationMatrixCreateRequest escalationMatrix, CancellationToken cancellationToken = default);

	/// <summary>
	/// Updates an existing escalation matrix entity in the system with new information.
	/// Enables robust escalation management and ensures strict validation of updated fields.
	/// </summary>
	/// <param name="escalationMatrix">The <see cref="EscalationMatrixUpdateRequest"/> containing updated escalation matrix details.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the update was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="escalationMatrix"/> holds a value for an optional field and also sets its clear flag.</exception>
	/// <remarks>
	/// This method validates the <see cref="EscalationMatrixUpdateRequest"/> and applies the changes to the underlying data store.
	/// Only the fields present in the update request are modified; other fields remain unchanged.
	/// Returns <c>true</c> if the escalation matrix was found and updated, or <c>false</c> if the escalation matrix does not exist.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.UpdateEscalationMatrixAsync(updateRequest);
	/// // success will be true if the escalation matrix was updated, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrixUpdateRequest"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> UpdateEscalationMatrixAsync(EscalationMatrixUpdateRequest escalationMatrix, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deactivates an escalation matrix entity in the system by its unique identifier.
	/// Enables robust escalation lifecycle management by marking the matrix as inactive without permanent deletion.
	/// </summary>
	/// <param name="id">The escalation matrix’s unique <see cref="Guid"/> identifier for deactivation.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the deactivation was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method updates the escalation matrix entity in the underlying data store to mark it as inactive.
	/// Returns <c>true</c> if the escalation matrix was found and deactivated, or <c>false</c> if the matrix does not exist.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.DeactivateEscalationMatrixAsync(matrixId);
	/// // success will be true if the matrix was deactivated, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> DeactivateEscalationMatrixAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deletes an escalation matrix entity from the system by its unique identifier.
	/// Enables robust escalation lifecycle management by permanently removing the escalation matrix record.
	/// </summary>
	/// <param name="id">The escalation matrix’s unique <see cref="Guid"/> identifier for deletion.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the deletion was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for an escalation matrix entity matching the provided unique identifier and removes it permanently.
	/// Returns <c>true</c> if the escalation matrix was found and deleted, or <c>false</c> if the matrix does not exist.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.DeleteEscalationMatrixAsync(matrixId);
	/// // success will be true if the matrix was deleted, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> DeleteEscalationMatrixAsync(Guid id, CancellationToken cancellationToken = default);

	#endregion EscalationMatrix

	#region AutomationRule

	/// <summary>
	/// Retrieves an automation rule entity by its unique identifier for robust automation management and cross-system operations.
	/// Enables precise automation rule lookup using system-assigned GUIDs.
	/// </summary>
	/// <param name="id">The automation rule’s unique <see cref="Guid"/> identifier for lookup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the <see cref="AutomationRule"/> if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for an automation rule entity matching the provided unique identifier.
	/// If no automation rule is found, <c>null</c> is returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var rule = await dataOps.GetAutomationRuleByIdAsync(ruleId);
	/// // rule will be null if not found
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<AutomationRule?> GetAutomationRuleByIdAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves all active automation rule entities for robust automation management and efficient querying.
	/// Enables bulk operations and cross-system lookups using system-assigned GUIDs.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a read-only list of active <see cref="AutomationRule"/> entities.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when more rows are active than the store returns in one list; no partial list is returned.</exception>
	/// <remarks>
	/// This method queries the underlying data store for all automation rule entities that are currently enabled and not marked as deleted.
	/// The returned rules can be used for further automation-specific operations or cross-system integrations.
	/// </remarks>
	/// <example>
	/// <code>
	/// var activeRules = await dataOps.GetActiveAutomationRulesAsync();
	/// // activeRules contains all enabled automation rule entities
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso cref="Task{TResult}"/>
	Task<IReadOnlyList<AutomationRule>> GetActiveAutomationRulesAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Retrieves all active automation rule entities from cache for robust automation management and efficient querying.
	/// Enables high-performance bulk operations and cross-system lookups using system-assigned GUIDs.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a read-only list of active <see cref="AutomationRule"/> entities from cache.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when more rows are active than the store returns in one list; no partial list is returned.</exception>
	/// <remarks>
	/// This method retrieves automation rule entities from a cache for improved performance.
	/// Only rules that are currently enabled and not marked as deleted are returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var cachedRules = await dataOps.GetActiveAutomationRulesCachedAsync();
	/// // cachedRules contains all enabled automation rule entities from cache
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRule"/>
	/// <seealso cref="Task{TResult}"/>
	Task<IReadOnlyList<AutomationRule>> GetActiveAutomationRulesCachedAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Creates a new automation rule entity in the system and returns the assigned unique identifier.
	/// Enables robust automation onboarding with strict validation of required fields.
	/// </summary>
	/// <param name="automationRule">The <see cref="AutomationRuleCreateRequest"/> containing automation rule details for creation.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns the unique <see cref="Guid"/> assigned to the newly created automation rule.
	/// </returns>
	/// <remarks>
	/// This method validates the <see cref="AutomationRuleCreateRequest"/> and persists the automation rule entity to the underlying data store.
	/// Upon successful creation, the system-assigned GUID is returned.
	/// </remarks>
	/// <example>
	/// <code>
	/// var newRuleId = await dataOps.CreateAutomationRuleAsync(newAutomationRuleRequest);
	/// // newRuleId will be the GUID of the created automation rule
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRuleCreateRequest"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<Guid> CreateAutomationRuleAsync(AutomationRuleCreateRequest automationRule, CancellationToken cancellationToken = default);

	/// <summary>
	/// Updates an existing automation rule entity in the system with new information.
	/// Enables robust automation rule management and ensures strict validation of updated fields.
	/// </summary>
	/// <param name="automationRule">The <see cref="AutomationRuleUpdateRequest"/> containing updated automation rule details.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the update was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="automationRule"/> holds a value for an optional field and also sets its clear flag.</exception>
	/// <remarks>
	/// This method validates the <see cref="AutomationRuleUpdateRequest"/> and applies the changes to the underlying data store.
	/// Only the fields present in the update request are modified; other fields remain unchanged.
	/// Returns <c>true</c> if the automation rule was found and updated, or <c>false</c> if the automation rule does not exist.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.UpdateAutomationRuleAsync(updateRequest);
	/// // success will be true if the automation rule was updated, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="AutomationRuleUpdateRequest"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> UpdateAutomationRuleAsync(AutomationRuleUpdateRequest automationRule, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deactivates an automation rule entity in the system by its unique identifier.
	/// Enables robust automation rule lifecycle management by marking the rule as inactive without permanent deletion.
	/// </summary>
	/// <param name="id">The automation rule’s unique <see cref="Guid"/> identifier for deactivation.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the deactivation was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method updates the automation rule entity in the underlying data store to mark it as inactive.
	/// Returns <c>true</c> if the automation rule was found and deactivated, or <c>false</c> if the rule does not exist.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.DeactivateAutomationRuleAsync(ruleId);
	/// // success will be true if the automation rule was deactivated, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> DeactivateAutomationRuleAsync(Guid id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deletes an automation rule entity from the system by its unique identifier.
	/// Enables robust automation rule lifecycle management by permanently removing the automation rule record.
	/// </summary>
	/// <param name="id">The automation rule’s unique <see cref="Guid"/> identifier for deletion.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns <c>true</c> if the deletion was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the underlying data store for an automation rule entity matching the provided unique identifier and removes it permanently.
	/// Returns <c>true</c> if the automation rule was found and deleted, or <c>false</c> if the rule does not exist.
	/// </remarks>
	/// <example>
	/// <code>
	/// var success = await dataOps.DeleteAutomationRuleAsync(ruleId);
	/// // success will be true if the automation rule was deleted, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="Guid"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
	Task<bool> DeleteAutomationRuleAsync(Guid id, CancellationToken cancellationToken = default);

	#endregion AutomationRule
}
