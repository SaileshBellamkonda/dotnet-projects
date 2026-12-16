// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

public partial interface IOpsRotaPlusDataOperations
{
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
}
