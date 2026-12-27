// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

internal sealed partial class OpsRotaPlusDataOperations
{
	#region Mapping helpers
	/// <summary>
	/// Reads the column at <paramref name="ordinal"/> of the current row as <typeparamref name="T"/>, observing
	/// <paramref name="cancellationToken"/>.
	/// </summary>
	/// <typeparam name="T">The type to read the column as.</typeparam>
	/// <param name="reader">The <see cref="NpgsqlDataReader"/> positioned on a row.</param>
	/// <param name="ordinal">The zero-based ordinal of the column to read.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the value of the column.</returns>
	private static Task<T> ReadFieldAsync<T>(NpgsqlDataReader reader, int ordinal, CancellationToken cancellationToken)
		=> reader.GetFieldValueAsync<T>(ordinal, cancellationToken);

	/// <summary>
	/// Maps the current row of the specified <paramref name="reader"/> to a <see cref="Group"/> entity.
	/// </summary>
	/// <param name="reader">
	/// The <see cref="NpgsqlDataReader"/> positioned on a group row whose columns are, in order:
	/// ID, NAME, DESCRIPTION, METADATA, IS_ACTIVE, CREATED_AT, UPDATED_AT.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <see cref="Task{Group}"/> representing the asynchronous operation that returns the mapped <see cref="Group"/> entity.</returns>
	/// <remarks>
	/// Centralizes the group column-ordinal mapping so every group query shares a single, consistent projection.
	/// Callers must issue a SELECT whose columns match the documented order.
	/// </remarks>
	/// <seealso cref="Group"/>
	private static async Task<Group> MapGroupAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
	{
		return new Group
		{
			Id = reader.GetGuid(0),
			Name = reader.GetString(1),
			Description = await reader.IsDBNullAsync(2, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(2),
			Metadata = await ReadFieldAsync<JsonNode>(reader, 3, cancellationToken).ConfigureAwait(false),
			IsActive = reader.GetBoolean(4),
			CreatedAt = reader.GetDateTime(5),
			UpdatedAt = reader.GetDateTime(6)
		};
	}

	/// <summary>
	/// Expresses <paramref name="value"/> in UTC, as a <c>timestamptz</c> parameter requires.
	/// </summary>
	/// <param name="value">
	/// The time to bind. A <see cref="DateTimeKind.Local"/> value is converted, and a
	/// <see cref="DateTimeKind.Unspecified"/> value is taken to be UTC already.
	/// </param>
	/// <returns>A <see cref="DateTime"/> of kind <see cref="DateTimeKind.Utc"/>.</returns>
	private static DateTime AsUtc(DateTime value) => value.Kind switch
	{
		DateTimeKind.Utc => value,
		DateTimeKind.Local => value.ToUniversalTime(),
		_ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
	};

	/// <summary>
	/// Fails an active-list query that found more rows than <see cref="MaxActiveRows"/>, rather than returning part of the list.
	/// </summary>
	/// <param name="count">The number of rows read, at most one more than the cap.</param>
	/// <param name="method">The query that read them, filled in by the compiler.</param>
	/// <exception cref="InvalidOperationException">Thrown when <paramref name="count"/> exceeds the cap.</exception>
	private void ThrowIfOverRowCap(int count, [CallerMemberName] string method = "")
	{
		if (count > MaxActiveRows)
		{
			throw new InvalidOperationException($"{method} found more than {MaxActiveRows} active rows and returns no partial list.");
		}
	}

	/// <summary>
	/// Rejects an update request that both gives a field a value and asks to remove it.
	/// </summary>
	/// <param name="hasValue">Whether the request holds a value for the field.</param>
	/// <param name="clear">Whether the request sets the field's clear flag.</param>
	/// <param name="property">The name of the property that holds the value.</param>
	/// <param name="paramName">The name of the request parameter.</param>
	/// <exception cref="ArgumentException">Thrown when both <paramref name="hasValue"/> and <paramref name="clear"/> are <see langword="true"/>.</exception>
	private static void ThrowIfSetAndCleared(bool hasValue, bool clear, string property, string paramName)
	{
		if (hasValue && clear)
		{
			throw new ArgumentException($"{property} has a value and its clear flag is set; give one of the two.", paramName);
		}
	}

	/// <summary>Maps the current row of a <see cref="User"/> query.</summary>
	/// <param name="reader">The reader, positioned on a row whose columns are in the order of the queries of this class.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="User"/>.</returns>
	private static async Task<User> MapUserAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
	{
		return new User
		{
			Id = reader.GetGuid(0),
			UserId = reader.GetString(1),
			FullName = await reader.IsDBNullAsync(2, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(2),
			Email = reader.GetString(3),
			Phone = await reader.IsDBNullAsync(4, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(4),
			Metadata = await ReadFieldAsync<JsonNode>(reader, 5, cancellationToken).ConfigureAwait(false),
			IsActive = reader.GetBoolean(6),
			CreatedAt = reader.GetDateTime(7),
			UpdatedAt = reader.GetDateTime(8)
		};
	}

	/// <summary>Maps the current row of a <see cref="AssignmentGroup"/> query.</summary>
	/// <param name="reader">The reader, positioned on a row whose columns are in the order of the queries of this class.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="AssignmentGroup"/>.</returns>
	private static async Task<AssignmentGroup> MapAssignmentGroupAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
	{
		return new AssignmentGroup
		{
			Id = reader.GetGuid(0),
			GroupId = reader.GetString(1),
			GroupName = reader.GetString(2),
			Description = await reader.IsDBNullAsync(3, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(3),
			Metadata = await ReadFieldAsync<JsonNode>(reader, 4, cancellationToken).ConfigureAwait(false),
			IsActive = reader.GetBoolean(5),
			LastRrIndex = reader.GetInt32(6),
			CreatedAt = reader.GetDateTime(7),
			UpdatedAt = reader.GetDateTime(8)
		};
	}

	/// <summary>Maps the current row of a <see cref="ShiftRoster"/> query.</summary>
	/// <param name="reader">The reader, positioned on a row whose columns are in the order of the queries of this class.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="ShiftRoster"/>.</returns>
	private static async Task<ShiftRoster> MapShiftRosterAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
	{
		return new ShiftRoster
		{
			Id = reader.GetGuid(0),
			AssignmentGroupId = reader.GetGuid(1),
			UserId = reader.GetGuid(2),
			Priority = reader.GetInt32(3),
			StartTime = reader.GetDateTime(4),
			EndTime = reader.GetDateTime(5),
			IsVirtual = reader.GetBoolean(6),
			Metadata = await ReadFieldAsync<JsonNode>(reader, 7, cancellationToken).ConfigureAwait(false),
			CreatedAt = reader.GetDateTime(8),
			UpdatedAt = reader.GetDateTime(9)
		};
	}

	/// <summary>Maps the current row of a <see cref="EscalationMatrix"/> query.</summary>
	/// <param name="reader">The reader, positioned on a row whose columns are in the order of the queries of this class.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="EscalationMatrix"/>.</returns>
	private static async Task<EscalationMatrix> MapEscalationMatrixAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
	{
		return new EscalationMatrix
		{
			Id = reader.GetGuid(0),
			AssignmentGroupId = reader.GetGuid(1),
			Level = reader.GetInt32(2),
			DelaySeconds = reader.GetInt32(3),
			Action = ParseEscalationAction(reader.GetString(4)),
			TargetUserId = await reader.IsDBNullAsync(5, cancellationToken).ConfigureAwait(false) ? null : reader.GetGuid(5),
			TargetGroupId = await reader.IsDBNullAsync(6, cancellationToken).ConfigureAwait(false) ? null : reader.GetGuid(6),
			NotificationType = await reader.IsDBNullAsync(7, cancellationToken).ConfigureAwait(false) ? null : ParseNotificationType(reader.GetString(7)),
			Conditions = await ReadFieldAsync<JsonNode>(reader, 8, cancellationToken).ConfigureAwait(false),
			IsActive = reader.GetBoolean(9),
			CreatedAt = reader.GetDateTime(10),
			UpdatedAt = reader.GetDateTime(11),
			TargetOnCall = reader.GetBoolean(12)
		};
	}

	/// <summary>Maps the current row of a <see cref="AutomationRule"/> query.</summary>
	/// <param name="reader">The reader, positioned on a row whose columns are in the order of the queries of this class.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the <see cref="AutomationRule"/>.</returns>
	private static async Task<AutomationRule> MapAutomationRuleAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
	{
		return new AutomationRule
		{
			Id = reader.GetGuid(0),
			Description = await reader.IsDBNullAsync(1, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(1),
			Order = reader.GetInt32(2),
			Conditions = await ReadFieldAsync<JsonNode>(reader, 3, cancellationToken).ConfigureAwait(false),
			Tool = ParseAutomationTool(reader.GetString(4)),
			ToolConfig = await ReadFieldAsync<JsonNode>(reader, 5, cancellationToken).ConfigureAwait(false),
			IsActive = reader.GetBoolean(6),
			Metadata = await ReadFieldAsync<JsonNode>(reader, 7, cancellationToken).ConfigureAwait(false),
			CreatedAt = reader.GetDateTime(8),
			UpdatedAt = reader.GetDateTime(9)
		};
	}
	#endregion Mapping helpers
}
