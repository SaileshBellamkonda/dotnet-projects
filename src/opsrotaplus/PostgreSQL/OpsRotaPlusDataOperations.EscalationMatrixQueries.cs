// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

internal sealed partial class OpsRotaPlusDataOperations
{
	#region EscalationMatrix

	/// <summary>
	/// Retrieves an <see cref="EscalationMatrix"/> entity from the database by its unique identifier.
	/// Enables lookup of escalation matrix details using a system-assigned GUID.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the escalation matrix.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{EscalationMatrix}"/> representing the asynchronous operation that returns the <see cref="EscalationMatrix"/> entity if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the <c>escalation_matrix</c> table to retrieve the escalation matrix entity by its unique identifier.
	/// The unique identifier is typically a GUID assigned to the escalation matrix in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var matrix = await dataOps.GetEscalationMatrixByIdAsync(matrixId);
	/// // matrix will contain the escalation matrix entity if found, or null otherwise
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<EscalationMatrix?> GetEscalationMatrixByIdAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Escalation matrix ID cannot be empty.", nameof(id));
		}

		return await QuerySingleAsync(
			"""
			SELECT
				ID,
				ASSIGNMENT_GROUP_ID,
				LEVEL,
				DELAY_SECONDS,
				ACTION,
				TARGET_USER_ID,
				TARGET_GROUP_ID,
				NOTIFICATION_TYPE,
				CONDITIONS,
				IS_ACTIVE,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.ESCALATION_MATRIX
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("@ID", id),
			MapEscalationMatrixAsync,
			$"Failed to get escalation matrix by id: {id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves all active <see cref="EscalationMatrix"/> entities from the database.
	/// Enables enumeration of enabled, non-deleted escalation matrices for all assignment groups.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <c>Task&lt;IReadOnlyList&lt;EscalationMatrix&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of active escalation matrices.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when more than <see cref="MaxActiveRows"/> rows are active; no partial list is returned.</exception>
	/// <remarks>
	/// Active escalation matrices are those that are currently enabled and not marked as deleted in the system.
	/// This method queries the <c>escalation_matrix</c> table for all records with <c>is_active = TRUE</c>.
	/// </remarks>
	/// <example>
	/// <code>
	/// var matrices = await dataOps.GetActiveEscalationMatricesAsync();
	/// // matrices will contain all active escalation matrices for all assignment groups
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<IReadOnlyList<EscalationMatrix>> GetActiveEscalationMatricesAsync(CancellationToken cancellationToken = default)
	{
		return await QueryActiveListAsync(
			"""
			SELECT
				ID,
				ASSIGNMENT_GROUP_ID,
				LEVEL,
				DELAY_SECONDS,
				ACTION,
				TARGET_USER_ID,
				TARGET_GROUP_ID,
				NOTIFICATION_TYPE,
				CONDITIONS,
				IS_ACTIVE,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.ESCALATION_MATRIX
			WHERE
				IS_ACTIVE = TRUE
			ORDER BY
				ASSIGNMENT_GROUP_ID,
				LEVEL ASC, ID
			LIMIT
				@LIMIT
			""",
			MapEscalationMatrixAsync,
			"Failed to get active escalation matrices",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves all <see cref="EscalationMatrix"/> entities for a specified assignment group.
	/// Enables enumeration of escalation matrices associated with the given assignment group.
	/// </summary>
	/// <param name="assignmentGroupId">The unique identifier (<see cref="Guid"/>) of the assignment group.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <c>Task&lt;IReadOnlyList&lt;EscalationMatrix&gt;&gt;</c> representing the asynchronous operation that returns a read-only list of escalation matrices for the specified assignment group.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="assignmentGroupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// Returns the active rows only, by level; <see cref="GetEscalationMatrixByIdAsync"/> also reads a deactivated one.
	/// This method queries the <c>escalation_matrix</c> table to retrieve all escalation matrices associated with the provided assignment group identifier.
	/// </remarks>
	/// <example>
	/// <code>
	/// var matrices = await dataOps.GetEscalationMatricesByAssignmentGroupIdAsync(groupId);
	/// // matrices will contain all escalation matrices for the assignment group
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<IReadOnlyList<EscalationMatrix>> GetEscalationMatricesByAssignmentGroupIdAsync(Guid assignmentGroupId, CancellationToken cancellationToken = default)
	{
		if (assignmentGroupId == Guid.Empty)
		{
			throw new ArgumentException("Assignment group ID cannot be empty.", nameof(assignmentGroupId));
		}

		return await QueryListAsync(
			"""
			SELECT
				ID,
				ASSIGNMENT_GROUP_ID,
				LEVEL,
				DELAY_SECONDS,
				ACTION,
				TARGET_USER_ID,
				TARGET_GROUP_ID,
				NOTIFICATION_TYPE,
				CONDITIONS,
				IS_ACTIVE,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.ESCALATION_MATRIX
			WHERE
				ASSIGNMENT_GROUP_ID = @ASSIGNMENT_GROUP_ID
				AND
				IS_ACTIVE = TRUE
			ORDER BY
				LEVEL ASC
			""",
			parameters => parameters.AddWithValue("@ASSIGNMENT_GROUP_ID", assignmentGroupId),
			MapEscalationMatrixAsync,
			$"Failed to get escalation matrices for assignment group: {assignmentGroupId}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves the first level <see cref="EscalationMatrix"/> for a given assignment group.
	/// Enables lookup of the initial escalation step for incident or alert routing.
	/// </summary>
	/// <param name="assignmentGroupId">The unique identifier (<see cref="Guid"/>) of the assignment group.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{EscalationMatrix}"/> representing the asynchronous operation that returns the first level <see cref="EscalationMatrix"/> entity if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="assignmentGroupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the <c>escalation_matrix</c> table for the specified assignment group and returns the active escalation matrix with the lowest level.
	/// The unique identifier is typically a GUID assigned to the assignment group in the system.
	/// </remarks>
	/// <example>
	/// <code>
	/// var firstLevel = await dataOps.GetFirstLevelEscalationMatrixAsync(groupId);
	/// // firstLevel will contain the escalation matrix for level 1, or null if not found
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<EscalationMatrix?> GetFirstLevelEscalationMatrixAsync(Guid assignmentGroupId, CancellationToken cancellationToken = default)
	{
		if (assignmentGroupId == Guid.Empty)
		{
			throw new ArgumentException("Assignment group ID cannot be empty.", nameof(assignmentGroupId));
		}

		return await QuerySingleAsync(
			"""
			SELECT
				ID,
				ASSIGNMENT_GROUP_ID,
				LEVEL,
				DELAY_SECONDS,
				ACTION,
				TARGET_USER_ID,
				TARGET_GROUP_ID,
				NOTIFICATION_TYPE,
				CONDITIONS,
				IS_ACTIVE,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.ESCALATION_MATRIX
			WHERE
				ASSIGNMENT_GROUP_ID = @ASSIGNMENT_GROUP_ID
				AND
				IS_ACTIVE = TRUE
			ORDER BY
				LEVEL ASC
			LIMIT
				1
			""",
			parameters => parameters.AddWithValue("@ASSIGNMENT_GROUP_ID", assignmentGroupId),
			MapEscalationMatrixAsync,
			$"Failed to get first level escalation matrix for assignment group: {assignmentGroupId}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Retrieves the next level <see cref="EscalationMatrix"/> for a given assignment group and current escalation level.
	/// Enables escalation step progression for incident or alert routing.
	/// </summary>
	/// <param name="assignmentGroupId">The unique identifier (<see cref="Guid"/>) of the assignment group.</param>
	/// <param name="currentLevel">The current escalation level (<see cref="int"/>).</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{EscalationMatrix}"/> representing the asynchronous operation that returns the next level <see cref="EscalationMatrix"/> entity if found; otherwise, <c>null</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="assignmentGroupId"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method queries the <c>escalation_matrix</c> table for the specified assignment group and returns the active escalation matrix with the lowest level greater than <paramref name="currentLevel"/>.
	/// If there is no next level, the method returns <c>null</c>.
	/// </remarks>
	/// <example>
	/// <code>
	/// var nextLevel = await dataOps.GetNextEscalationMatrixAsync(groupId, currentLevel);
	/// // nextLevel will contain the escalation matrix for the next escalation step, or null if not found
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-select.html">PostgreSQL SELECT Documentation</seealso>
	public async Task<EscalationMatrix?> GetNextEscalationMatrixAsync(Guid assignmentGroupId, int currentLevel, CancellationToken cancellationToken = default)
	{
		if (assignmentGroupId == Guid.Empty)
		{
			throw new ArgumentException("Assignment group ID cannot be empty.", nameof(assignmentGroupId));
		}

		return await QuerySingleAsync(
			"""
			SELECT
				ID,
				ASSIGNMENT_GROUP_ID,
				LEVEL,
				DELAY_SECONDS,
				ACTION,
				TARGET_USER_ID,
				TARGET_GROUP_ID,
				NOTIFICATION_TYPE,
				CONDITIONS,
				IS_ACTIVE,
				CREATED_AT,
				UPDATED_AT
			FROM
				OPSROTAPLUS.ESCALATION_MATRIX
			WHERE
				ASSIGNMENT_GROUP_ID = @ASSIGNMENT_GROUP_ID
				AND
				LEVEL > @CURRENT_LEVEL
				AND
				IS_ACTIVE = TRUE
			ORDER BY
				LEVEL ASC
			LIMIT
				1
			""",
			parameters =>
			{
				parameters.AddWithValue("@ASSIGNMENT_GROUP_ID", assignmentGroupId);
				parameters.AddWithValue("@CURRENT_LEVEL", currentLevel);
			},
			MapEscalationMatrixAsync,
			$"Failed to get next escalation matrix for assignment group: {assignmentGroupId} at current level: {currentLevel}",
			cancellationToken).ConfigureAwait(false);
	}

	#endregion EscalationMatrix
}
