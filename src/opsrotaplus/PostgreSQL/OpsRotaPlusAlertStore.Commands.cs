// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <content>Labels, parameters, row mapping and command execution.</content>
internal sealed partial class OpsRotaPlusAlertStore
{
	private static void ThrowIfEmptyOrTooLong(string value, int maxLength, string paramName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(value, paramName);
		if (value.Length > maxLength)
		{
			throw new ArgumentException($"The value is longer than {maxLength} characters.", paramName);
		}
	}

	internal static string ToLabel(AlertSeverity severity) => severity switch
	{
		AlertSeverity.Low => "low",
		AlertSeverity.Medium => "medium",
		AlertSeverity.High => "high",
		AlertSeverity.Critical => "critical",
		_ => throw new ArgumentOutOfRangeException(nameof(severity), severity, "Unrecognized alert severity."),
	};

	internal static AlertSeverity ParseSeverity(string label) => label switch
	{
		"low" => AlertSeverity.Low,
		"medium" => AlertSeverity.Medium,
		"high" => AlertSeverity.High,
		"critical" => AlertSeverity.Critical,
		_ => throw new InvalidDataException($"A severity column of schema opsrotaplus holds the unrecognized label '{label}'."),
	};

	private static string ToLabel(AlertStatus status) => status switch
	{
		AlertStatus.Open => "open",
		AlertStatus.Acknowledged => "acknowledged",
		AlertStatus.Unacknowledged => "unacknowledged",
		AlertStatus.Resolved => "resolved",
		_ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unrecognized alert status."),
	};

	internal static AlertStatus ParseStatus(string label) => label switch
	{
		"open" => AlertStatus.Open,
		"acknowledged" => AlertStatus.Acknowledged,
		"unacknowledged" => AlertStatus.Unacknowledged,
		"resolved" => AlertStatus.Resolved,
		_ => throw new InvalidDataException($"Column opsrotaplus.alerts.status holds the unrecognized label '{label}'."),
	};

	private static void ThrowIfNotOneRecipient(AlertNotificationKey key)
	{
		ArgumentNullException.ThrowIfNull(key);
		if (key.UserId is null == key.GroupId is null || key.UserId == Guid.Empty || key.GroupId == Guid.Empty)
		{
			throw new ArgumentException("A notification has exactly one recipient, a user or a group, with a non-empty identifier.", nameof(key));
		}
	}

	private static string ToLabel(AlertNotificationPurpose purpose) => purpose switch
	{
		AlertNotificationPurpose.Page => "page",
		AlertNotificationPurpose.Reminder => "reminder",
		AlertNotificationPurpose.Fallback => "fallback",
		AlertNotificationPurpose.Notice => "notice",
		_ => throw new ArgumentOutOfRangeException(nameof(purpose), purpose, "Unrecognized notification purpose."),
	};

	private static AlertDeadlineOrigin? ParseOrigin(string? label) => label switch
	{
		null => null,
		"ticket" => AlertDeadlineOrigin.Ticket,
		"sla_target" => AlertDeadlineOrigin.SlaTarget,
		_ => throw new InvalidDataException($"Column opsrotaplus.alerts.resolve_by_source holds the unrecognized label '{label}'."),
	};

	private static void AddNullable<T>(NpgsqlParameterCollection parameters, string name, NpgsqlDbType type, T? value)
		=> parameters.AddWithValue(name, type, (object?)value ?? DBNull.Value);

	// timestamptz takes UTC only; a value without a kind is meant as UTC, as in the other stores.
	private static void AddTime(NpgsqlParameterCollection parameters, string name, DateTime? value)
		=> parameters.AddWithValue(name, NpgsqlDbType.TimestampTz, value is DateTime time
			? time.Kind == DateTimeKind.Local ? time.ToUniversalTime() : DateTime.SpecifyKind(time, DateTimeKind.Utc)
			: DBNull.Value);

	private static void AddAlertRun(NpgsqlParameterCollection parameters, Guid alertId, int runNumber)
	{
		parameters.AddWithValue("@id", alertId);
		parameters.AddWithValue("@run_number", runNumber);
	}

	private static void AddNotificationKey(NpgsqlParameterCollection parameters, AlertNotificationKey key)
	{
		NotificationOccurrence occurrence = key.Occurrence;
		parameters.AddWithValue("@alert_id", key.AlertId);
		parameters.AddWithValue("@run_number", occurrence.RunNumber);
		parameters.AddWithValue("@plan_number", occurrence.PlanNumber);
		parameters.AddWithValue("@repeat_number", occurrence.Repeat);
		parameters.AddWithValue("@level_number", occurrence.Level);
		parameters.AddWithValue("@purpose", ToLabel(occurrence.Purpose));
		AddTime(parameters, "@deadline", occurrence.Deadline);
		AddNullable(parameters, "@user_id", NpgsqlDbType.Uuid, key.UserId);
		AddNullable(parameters, "@group_id", NpgsqlDbType.Uuid, key.GroupId);
		parameters.AddWithValue("@channel", OpsRotaPlusDataOperations.ToPostgresLabel(key.Channel));
	}

	private static async Task<Alert> MapAlertAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
	{
		async Task<T?> ReadValueAsync<T>(int ordinal)
			where T : struct
			=> await reader.IsDBNullAsync(ordinal, cancellationToken).ConfigureAwait(false)
				? null
				: await reader.GetFieldValueAsync<T>(ordinal, cancellationToken).ConfigureAwait(false);

		async Task<string?> ReadTextAsync(int ordinal)
			=> await reader.IsDBNullAsync(ordinal, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(ordinal);

		async Task<AlertActor?> ReadActorAsync(int userOrdinal, int nameOrdinal)
			=> await ReadTextAsync(nameOrdinal).ConfigureAwait(false) is string name
				? new AlertActor { UserId = await ReadValueAsync<Guid>(userOrdinal).ConfigureAwait(false), Name = name }
				: null;

		return new Alert
		{
			Id = reader.GetGuid(0),
			AssignmentGroupId = reader.GetGuid(1),
			DedupKey = reader.GetString(2),
			Status = ParseStatus(reader.GetString(3)),
			RunNumber = reader.GetInt32(4),
			Severity = ParseSeverity(reader.GetString(5)),
			Data = await reader.GetFieldValueAsync<JsonNode>(6, cancellationToken).ConfigureAwait(false),
			TicketReference = await ReadTextAsync(7).ConfigureAwait(false),
			AssigneeUserId = await ReadValueAsync<Guid>(8).ConfigureAwait(false),
			OpenedAt = reader.GetDateTime(9),
			AcknowledgedAt = await ReadValueAsync<DateTime>(10).ConfigureAwait(false),
			AcknowledgedBy = await ReadActorAsync(11, 12).ConfigureAwait(false),
			ResolvedAt = await ReadValueAsync<DateTime>(13).ConfigureAwait(false),
			ResolvedBy = await ReadActorAsync(14, 15).ConfigureAwait(false),
			Deadline = new AlertDeadline
			{
				ResolveBy = await ReadValueAsync<DateTime>(16).ConfigureAwait(false),
				Origin = ParseOrigin(await ReadTextAsync(17).ConfigureAwait(false)),
				OnHoldSince = await ReadValueAsync<DateTime>(18).ConfigureAwait(false),
				HeldSeconds = reader.GetInt64(19),
				SourceAnsweredAt = await ReadValueAsync<DateTime>(20).ConfigureAwait(false),
			},
			DeadlineWarnedFor = await ReadValueAsync<DateTime>(21).ConfigureAwait(false),
			DeadlineBreachedFor = await ReadValueAsync<DateTime>(22).ConfigureAwait(false),
		};
	}

	private async Task<Alert> GetExistingAsync(Guid alertId, CancellationToken cancellationToken)
		=> await GetAsync(alertId, cancellationToken).ConfigureAwait(false)
			?? throw new DataException($"Alert {alertId} is gone right after it was written.");

	private async Task<AlertStatus?> ChangeStatusAsync(string sql, Guid alertId, AlertActor actor, string failureMessage, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(actor);
		ArgumentNullException.ThrowIfNull(actor.Name, nameof(actor));
		if (actor.Name.Length > MAX_ACTOR_NAME_LENGTH)
		{
			throw new ArgumentException($"The actor name is longer than {MAX_ACTOR_NAME_LENGTH} characters.", nameof(actor));
		}

		List<string> prior = await ReadColumnAsync<string>(
			sql,
			parameters =>
			{
				parameters.AddWithValue("@id", alertId);
				AddNullable(parameters, "@user_id", NpgsqlDbType.Uuid, actor.UserId);
				parameters.AddWithValue("@name", actor.Name);
			},
			failureMessage,
			cancellationToken).ConfigureAwait(false);

		return prior.Count == 0 ? null : ParseStatus(prior[0]);
	}

	private async Task<TResult> ExecuteCommandAsync<TResult>(
		string sql,
		Action<NpgsqlParameterCollection> bind,
		Func<NpgsqlCommand, Task<TResult>> run,
		string failureMessage,
		CancellationToken cancellationToken)
	{
		try
		{
			return await OpsRotaPlusCommands.ExecuteAsync(DataSource, sql, bind, run, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			_logger?.LogException(failureMessage, ex);
			throw;
		}
	}

	private Task<bool> ChangeAsync(string sql, Action<NpgsqlParameterCollection> bind, string failureMessage, CancellationToken cancellationToken)
		=> ExecuteCommandAsync(
			sql,
			bind,
			async command => await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0,
			failureMessage,
			cancellationToken);

	// Null when the statement answers no row.
	private Task<T?> ScalarAsync<T>(string sql, Action<NpgsqlParameterCollection> bind, string failureMessage, CancellationToken cancellationToken)
		where T : struct
		=> ExecuteCommandAsync<T?>(
			sql,
			bind,
			async command => await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is T value ? value : null,
			failureMessage,
			cancellationToken);

	private Task<List<T>> ReadColumnAsync<T>(string sql, Action<NpgsqlParameterCollection> bind, string failureMessage, CancellationToken cancellationToken)
		=> ExecuteCommandAsync(
			sql,
			bind,
			async command =>
			{
				List<T> values = [];
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
					{
						values.Add(await reader.GetFieldValueAsync<T>(0, cancellationToken).ConfigureAwait(false));
					}
				}

				return values;
			},
			failureMessage,
			cancellationToken);

	private Task<Alert?> QueryAlertAsync(string sql, Action<NpgsqlParameterCollection> bind, CancellationToken cancellationToken)
		=> ExecuteCommandAsync<Alert?>(
			sql,
			bind,
			async command =>
			{
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
						? await MapAlertAsync(reader, cancellationToken).ConfigureAwait(false)
						: null;
				}
			},
			"Failed to read an alert",
			cancellationToken);
}
