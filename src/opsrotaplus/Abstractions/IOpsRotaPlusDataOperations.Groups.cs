// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

public partial interface IOpsRotaPlusDataOperations
{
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
}
