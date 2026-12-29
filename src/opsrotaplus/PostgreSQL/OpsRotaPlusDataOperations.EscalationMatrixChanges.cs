// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

internal sealed partial class OpsRotaPlusDataOperations
{
	#region EscalationMatrix

	/// <summary>
	/// Creates a new escalation matrix in the system.
	/// </summary>
	/// <param name="escalationMatrix">The <see cref="EscalationMatrixCreateRequest"/> entity containing escalation matrix details.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Guid}"/> representing the asynchronous operation that returns the unique identifier (GUID) of the newly created escalation matrix.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="escalationMatrix"/> is null.</exception>
	/// <exception cref="DataException">Thrown when the insertion fails to return a new escalation matrix ID.</exception>
	/// <remarks>
	/// The escalation matrix entity must have all required fields populated before calling this method.
	/// This method inserts a new record into the <c>escalation_matrix</c> table using the provided details.
	/// The method returns the GUID assigned to the escalation matrix upon successful creation.
	/// </remarks>
	/// <example>
	/// <code>
	/// var newId = await dataOps.CreateEscalationMatrixAsync(new EscalationMatrixCreateRequest { ... });
	/// // newId will be the GUID of the newly created escalation matrix
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso cref="Task{TResult}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-insert.html">PostgreSQL INSERT Documentation</seealso>
	public async Task<Guid> CreateEscalationMatrixAsync(EscalationMatrixCreateRequest escalationMatrix, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(escalationMatrix);
		ThrowIfOnCallWithATarget(escalationMatrix.TargetOnCall, escalationMatrix.TargetUserId, escalationMatrix.TargetGroupId, nameof(escalationMatrix));

		return await InsertAsync(
			"""
			INSERT INTO
				OPSROTAPLUS.ESCALATION_MATRIX (ASSIGNMENT_GROUP_ID, LEVEL, DELAY_SECONDS, ACTION, TARGET_USER_ID, TARGET_GROUP_ID, NOTIFICATION_TYPE, CONDITIONS, IS_ACTIVE, TARGET_ON_CALL)
			VALUES
				(@ASSIGNMENT_GROUP_ID, @LEVEL, @DELAY_SECONDS, @ACTION, @TARGET_USER_ID, @TARGET_GROUP_ID, @NOTIFICATION_TYPE, @CONDITIONS, @IS_ACTIVE, @TARGET_ON_CALL)
			RETURNING
				ID
			""",
			parameters =>
			{
				parameters.AddWithValue("@ASSIGNMENT_GROUP_ID", escalationMatrix.AssignmentGroupId);
				parameters.AddWithValue("@LEVEL", escalationMatrix.Level);
				parameters.AddWithValue("@DELAY_SECONDS", escalationMatrix.DelaySeconds);
				parameters.AddWithValue("@ACTION", NpgsqlDbType.Text, ToPostgresLabel(escalationMatrix.Action));
#pragma warning disable RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@TARGET_USER_ID", escalationMatrix.TargetUserId.HasValue ? escalationMatrix.TargetUserId.Value : DBNull.Value);
				parameters.AddWithValue("@TARGET_GROUP_ID", escalationMatrix.TargetGroupId.HasValue ? escalationMatrix.TargetGroupId.Value : DBNull.Value);
				parameters.AddWithValue("@NOTIFICATION_TYPE", NpgsqlDbType.Text, escalationMatrix.NotificationType.HasValue ? ToPostgresLabel(escalationMatrix.NotificationType.Value) : DBNull.Value);
#pragma warning restore RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@CONDITIONS", NpgsqlDbType.Jsonb, escalationMatrix.Conditions);
				parameters.AddWithValue("@IS_ACTIVE", escalationMatrix.IsActive);
				parameters.AddWithValue("@TARGET_ON_CALL", escalationMatrix.TargetOnCall);
			},
			"Failed to retrieve the new escalation matrix ID after insertion.",
			"Failed to create escalation matrix",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Updates an existing escalation matrix in the system.
	/// </summary>
	/// <param name="escalationMatrix">The <see cref="EscalationMatrixUpdateRequest"/> entity with updated information.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the update was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="escalationMatrix"/> is null.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="escalationMatrix"/> holds a value for an optional field and also sets its clear flag.</exception>
	/// <remarks>
	/// The escalation matrix entity must have a valid unique identifier (GUID) to identify which escalation matrix to update.
	/// Only the fields that need to be updated should be modified in the escalation matrix entity.
	/// The method returns <c>true</c> if the update was successful, or <c>false</c> if the escalation matrix was not found.
	/// A property that is <see langword="null"/> keeps the stored value; a clear flag of the request sets its field to no value.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool updated = await dataOps.UpdateEscalationMatrixAsync(new EscalationMatrixUpdateRequest { ... });
	/// // updated will be true if the escalation matrix was updated, false if not found
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-update.html">PostgreSQL UPDATE Documentation</seealso>
	public async Task<bool> UpdateEscalationMatrixAsync(EscalationMatrixUpdateRequest escalationMatrix, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(escalationMatrix);
		ThrowIfSetAndCleared(escalationMatrix.TargetUserId is not null, escalationMatrix.ClearTargetUserId, nameof(escalationMatrix.TargetUserId), nameof(escalationMatrix));
		ThrowIfSetAndCleared(escalationMatrix.TargetGroupId is not null, escalationMatrix.ClearTargetGroupId, nameof(escalationMatrix.TargetGroupId), nameof(escalationMatrix));
		ThrowIfSetAndCleared(escalationMatrix.NotificationType is not null, escalationMatrix.ClearNotificationType, nameof(escalationMatrix.NotificationType), nameof(escalationMatrix));
		ThrowIfOnCallWithATarget(escalationMatrix.TargetOnCall == true, escalationMatrix.TargetUserId, escalationMatrix.TargetGroupId, nameof(escalationMatrix));

		// Update command to modify escalation matrix details based on escalation matrix ID and only update provided fields, ignoring nulls
		return await ExecuteChangeAsync(
			"""
			UPDATE
				OPSROTAPLUS.ESCALATION_MATRIX
			SET
				ASSIGNMENT_GROUP_ID = COALESCE(@ASSIGNMENT_GROUP_ID, ASSIGNMENT_GROUP_ID),
				LEVEL = COALESCE(@LEVEL, LEVEL),
				DELAY_SECONDS = COALESCE(@DELAY_SECONDS, DELAY_SECONDS),
				ACTION = COALESCE(@ACTION, ACTION),
				TARGET_USER_ID = CASE WHEN @CLEAR_TARGET_USER_ID THEN NULL ELSE COALESCE(@TARGET_USER_ID, TARGET_USER_ID) END,
				TARGET_GROUP_ID = CASE WHEN @CLEAR_TARGET_GROUP_ID THEN NULL ELSE COALESCE(@TARGET_GROUP_ID, TARGET_GROUP_ID) END,
				NOTIFICATION_TYPE = CASE WHEN @CLEAR_NOTIFICATION_TYPE THEN NULL ELSE COALESCE(@NOTIFICATION_TYPE, NOTIFICATION_TYPE) END,
				CONDITIONS = COALESCE(@CONDITIONS, CONDITIONS),
				IS_ACTIVE = COALESCE(@IS_ACTIVE, IS_ACTIVE),
				TARGET_ON_CALL = COALESCE(@TARGET_ON_CALL, CASE WHEN @TARGET_USER_ID IS NOT NULL OR @TARGET_GROUP_ID IS NOT NULL THEN FALSE ELSE TARGET_ON_CALL END)
			WHERE
				ID = @ID
			""",
			parameters =>
			{
				parameters.AddWithValue("@ID", escalationMatrix.Id);
				parameters.AddWithValue("@CLEAR_TARGET_USER_ID", escalationMatrix.ClearTargetUserId);
				parameters.AddWithValue("@CLEAR_TARGET_GROUP_ID", escalationMatrix.ClearTargetGroupId);
				parameters.AddWithValue("@CLEAR_NOTIFICATION_TYPE", escalationMatrix.ClearNotificationType);
#pragma warning disable RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@ASSIGNMENT_GROUP_ID", escalationMatrix.AssignmentGroupId.HasValue ? escalationMatrix.AssignmentGroupId.Value : DBNull.Value);
				parameters.AddWithValue("@LEVEL", escalationMatrix.Level.HasValue ? escalationMatrix.Level.Value : DBNull.Value);
				parameters.AddWithValue("@DELAY_SECONDS", escalationMatrix.DelaySeconds.HasValue ? escalationMatrix.DelaySeconds.Value : DBNull.Value);
				parameters.AddWithValue("@ACTION", NpgsqlDbType.Text, escalationMatrix.Action.HasValue ? ToPostgresLabel(escalationMatrix.Action.Value) : DBNull.Value);
				parameters.AddWithValue("@TARGET_USER_ID", escalationMatrix.TargetUserId.HasValue ? escalationMatrix.TargetUserId.Value : DBNull.Value);
				parameters.AddWithValue("@TARGET_GROUP_ID", escalationMatrix.TargetGroupId.HasValue ? escalationMatrix.TargetGroupId.Value : DBNull.Value);
				parameters.AddWithValue("@NOTIFICATION_TYPE", NpgsqlDbType.Text, escalationMatrix.NotificationType.HasValue ? ToPostgresLabel(escalationMatrix.NotificationType.Value) : DBNull.Value);
				parameters.AddWithValue("@IS_ACTIVE", escalationMatrix.IsActive.HasValue ? escalationMatrix.IsActive.Value : DBNull.Value);
#pragma warning restore RCS1084 // Use coalesce expression instead of conditional expression
				parameters.AddWithValue("@CONDITIONS", NpgsqlDbType.Jsonb, escalationMatrix.Conditions ?? (object)DBNull.Value);
				parameters.AddWithValue("@TARGET_ON_CALL", NpgsqlDbType.Boolean, escalationMatrix.TargetOnCall is bool onCall ? onCall : DBNull.Value);
			},
			$"Failed to update escalation matrix: {escalationMatrix.Id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Deactivates an escalation matrix in the system by its unique identifier.
	/// Marks the escalation matrix as inactive without deleting the record.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the escalation matrix to deactivate.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the deactivation was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method updates the <c>escalation_matrix</c> table, setting <c>is_active</c> to <c>FALSE</c> for the specified escalation matrix.
	/// The method returns <c>true</c> if the deactivation was successful, or <c>false</c> if the escalation matrix was not found.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool deactivated = await dataOps.DeactivateEscalationMatrixAsync(matrixId);
	/// // deactivated will be true if the escalation matrix was deactivated, false otherwise
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-update.html">PostgreSQL UPDATE Documentation</seealso>
	public async Task<bool> DeactivateEscalationMatrixAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Escalation matrix ID cannot be empty.", nameof(id));
		}

		return await ExecuteChangeAsync(
			"""
			UPDATE
				OPSROTAPLUS.ESCALATION_MATRIX
			SET
				IS_ACTIVE = FALSE
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("@ID", id),
			$"Failed to deactivate escalation matrix: {id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Deletes an <see cref="EscalationMatrix"/> entity from the system by its unique identifier.
	/// Removes the escalation matrix record from the database.
	/// </summary>
	/// <param name="id">The unique identifier (<see cref="Guid"/>) of the escalation matrix to delete.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>
	/// A <see cref="Task{Boolean}"/> representing the asynchronous operation that returns <c>true</c> if the deletion was successful; otherwise, <c>false</c>.
	/// </returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
	/// <remarks>
	/// This method deletes the record from the <c>escalation_matrix</c> table for the specified unique identifier.
	/// The method returns <c>true</c> if the deletion was successful, or <c>false</c> if the escalation matrix was not found.
	/// </remarks>
	/// <example>
	/// <code>
	/// bool deleted = await dataOps.DeleteEscalationMatrixAsync(matrixId);
	/// // deleted will be true if the escalation matrix was deleted, false otherwise
	/// </code>
	/// </example>
	/// <seealso cref="EscalationMatrix"/>
	/// <seealso cref="Task{Boolean}"/>
	/// <seealso href="https://www.postgresql.org/docs/current/sql-delete.html">PostgreSQL DELETE Documentation</seealso>
	public async Task<bool> DeleteEscalationMatrixAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (id == Guid.Empty)
		{
			throw new ArgumentException("Escalation matrix ID cannot be empty.", nameof(id));
		}

		return await ExecuteChangeAsync(
			"""
			DELETE
			FROM
				OPSROTAPLUS.ESCALATION_MATRIX
			WHERE
				ID = @ID
			""",
			parameters => parameters.AddWithValue("@ID", id),
			$"Failed to delete escalation matrix: {id}",
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Maps an <see cref="EscalationAction"/> to the label <c>opsrotaplus.escalation_matrix.action</c> stores.
	/// </summary>
	/// <remarks>
	/// Not <see cref="Enum.ToString()"/>: the labels are lowercase (<c>'notify'</c>, <c>'reassign'</c>) and a check
	/// constraint rejects any other spelling.
	/// </remarks>
	private static string ToPostgresLabel(EscalationAction action) => action switch
	{
		EscalationAction.Notify => "notify",
		EscalationAction.Reassign => "reassign",
		_ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unrecognized escalation action."),
	};

	/// <summary>Maps a label read from <c>opsrotaplus.escalation_matrix.action</c> back to its <see cref="EscalationAction"/> member.</summary>
	/// <param name="label">The stored label.</param>
	/// <returns>The <see cref="EscalationAction"/> member the label names.</returns>
	/// <exception cref="InvalidDataException">Thrown when <paramref name="label"/> names no member.</exception>
	private static EscalationAction ParseEscalationAction(string label) => label switch
	{
		"notify" => EscalationAction.Notify,
		"reassign" => EscalationAction.Reassign,
		_ => throw new InvalidDataException($"Column opsrotaplus.escalation_matrix.action holds the unrecognized label '{label}'."),
	};

	/// <summary>
	/// Maps a <see cref="NotificationType"/> to the label <c>opsrotaplus.escalation_matrix.notification_type</c> stores.
	/// </summary>
	/// <remarks>
	/// The labels are the lowercase snake_case spellings of the members (see the opsrotaplus schema scripts).
	/// </remarks>
	internal static string ToPostgresLabel(NotificationType notificationType) => notificationType switch
	{
		NotificationType.Email => "email",
		NotificationType.Sms => "sms",
		NotificationType.PhoneCall => "phone_call",
		NotificationType.PushNotification => "push_notification",
		NotificationType.Webhook => "webhook",
		NotificationType.Slack => "slack",
		NotificationType.MicrosoftTeams => "microsoft_teams",
		_ => throw new ArgumentOutOfRangeException(nameof(notificationType), notificationType, "Unrecognized notification type."),
	};

	/// <summary>Maps a label read from <c>opsrotaplus.escalation_matrix.notification_type</c> back to its <see cref="NotificationType"/> member.</summary>
	/// <param name="label">The stored label.</param>
	/// <returns>The <see cref="NotificationType"/> member the label names.</returns>
	/// <exception cref="InvalidDataException">Thrown when <paramref name="label"/> names no member.</exception>
	internal static NotificationType ParseNotificationType(string label) => label switch
	{
		"email" => NotificationType.Email,
		"sms" => NotificationType.Sms,
		"phone_call" => NotificationType.PhoneCall,
		"push_notification" => NotificationType.PushNotification,
		"webhook" => NotificationType.Webhook,
		"slack" => NotificationType.Slack,
		"microsoft_teams" => NotificationType.MicrosoftTeams,
		_ => throw new InvalidDataException($"Column opsrotaplus.escalation_matrix.notification_type holds the unrecognized label '{label}'."),
	};


	private static void ThrowIfOnCallWithATarget(bool onCall, Guid? targetUserId, Guid? targetGroupId, string paramName)
	{
		if (onCall && (targetUserId is not null || targetGroupId is not null))
		{
			throw new ArgumentException("An on-call level has no target user or target group.", paramName);
		}
	}

	#endregion EscalationMatrix
}
