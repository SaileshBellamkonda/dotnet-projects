// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

public partial interface IOpsRotaPlusDataOperations
{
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
}
