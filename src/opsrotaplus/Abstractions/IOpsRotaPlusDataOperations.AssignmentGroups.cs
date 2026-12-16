// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

public partial interface IOpsRotaPlusDataOperations
{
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
}
