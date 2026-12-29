// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Buffers.Text;

namespace GoldBull.OpsRotaPlus.Store;

/// <content>The members of <see cref="IOpsRotaPlusAlertQueries"/>.</content>
internal sealed partial class OpsRotaPlusAlertStore : IOpsRotaPlusAlertQueries
{
	// The time in ticks and the identifier of the last alert of a page.
	private const int CONTINUATION_LENGTH = sizeof(long) + 16;

	private static readonly FrozenDictionary<string, AlertEventKind> _eventKinds = Enum.GetValues<AlertEventKind>()
		.ToFrozenDictionary(static kind => JsonNamingPolicy.SnakeCaseLower.ConvertName(kind.ToString()), StringComparer.Ordinal);

	/// <inheritdoc/>
	public async Task<AlertPage> ListAsync(AlertQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);
		ArgumentOutOfRangeException.ThrowIfLessThan(query.PageSize, 1, nameof(query));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(query.PageSize, AlertQuery.MaxPageSize, nameof(query));
		string[]? statuses = query.Statuses is { Count: > 0 } ? [.. query.Statuses.Select(ToLabel)] : null;
		string[]? severities = query.Severities is { Count: > 0 } ? [.. query.Severities.Select(ToLabel)] : null;
		(DateTime OpenedAt, Guid Id)? after = query.ContinuationToken is null ? null : ParseContinuationToken(query.ContinuationToken, nameof(query));

		// Only the filters that are set go into the statement, so that the plan can use an index.
		List<string> conditions = [];
		List<Action<NpgsqlParameterCollection>> bindings = [];
		void Where(string condition, Action<NpgsqlParameterCollection> bind)
		{
			conditions.Add(condition);
			bindings.Add(bind);
		}

		if (statuses is not null)
		{
			Where("status = ANY(@statuses)", parameters => parameters.AddWithValue("@statuses", NpgsqlDbType.Array | NpgsqlDbType.Text, statuses));
		}

		if (severities is not null)
		{
			Where("severity = ANY(@severities)", parameters => parameters.AddWithValue("@severities", NpgsqlDbType.Array | NpgsqlDbType.Text, severities));
		}

		if (query.AssignmentGroupId is Guid groupId)
		{
			Where("assignment_group_id = @group_id", parameters => parameters.AddWithValue("@group_id", groupId));
		}

		if (query.AssigneeUserId is Guid assigneeId)
		{
			Where("assignee_user_id = @assignee_id", parameters => parameters.AddWithValue("@assignee_id", assigneeId));
		}

		if (query.OpenedFrom is DateTime from)
		{
			Where("created_at >= @from", parameters => AddTime(parameters, "@from", from));
		}

		if (query.OpenedBefore is DateTime before)
		{
			Where("created_at < @before", parameters => AddTime(parameters, "@before", before));
		}

		if (after is (DateTime openedAt, Guid lastId))
		{
			Where("(created_at, id) < (@after_at, @after_id)", parameters =>
			{
				AddTime(parameters, "@after_at", openedAt);
				parameters.AddWithValue("@after_id", lastId);
			});
		}

		string where = conditions.Count == 0 ? string.Empty : $"WHERE {string.Join(" AND ", conditions)}";
		List<Alert> alerts = await ExecuteCommandAsync(
			$"{SELECT_ALERT} {where} ORDER BY created_at DESC, id DESC LIMIT @limit",
			parameters =>
			{
				bindings.ForEach(bind => bind(parameters));
				// One more than the page shows whether another page follows.
				parameters.AddWithValue("@limit", query.PageSize + 1);
			},
			async command =>
			{
				List<Alert> rows = [];
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
					{
						rows.Add(await MapAlertAsync(reader, cancellationToken).ConfigureAwait(false));
					}
				}

				return rows;
			},
			"Failed to list alerts",
			cancellationToken).ConfigureAwait(false);

		if (alerts.Count <= query.PageSize)
		{
			return new AlertPage { Alerts = alerts };
		}

		alerts.RemoveAt(query.PageSize);

		return new AlertPage { Alerts = alerts, ContinuationToken = ToContinuationToken(alerts[^1]) };
	}

	/// <inheritdoc/>
	public async Task<AlertDetails?> GetDetailsAsync(Guid alertId, CancellationToken cancellationToken = default)
	{
		Alert? alert = await GetAsync(alertId, cancellationToken).ConfigureAwait(false);
		if (alert is null)
		{
			return null;
		}

		List<AlertHistoryEntry> history = await ExecuteCommandAsync(
			"SELECT run_number, kind, actor_user_id, detail, created_at FROM opsrotaplus.alert_events WHERE alert_id = @id ORDER BY created_at, id",
			parameters => parameters.AddWithValue("@id", alertId),
			async command =>
			{
				List<AlertHistoryEntry> entries = [];
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
					{
						string kind = reader.GetString(1);
						entries.Add(new AlertHistoryEntry
						{
							Event = new AlertEvent
							{
								AlertId = alertId,
								RunNumber = reader.GetInt32(0),
								Kind = _eventKinds.TryGetValue(kind, out AlertEventKind parsed)
									? parsed
									: throw new InvalidDataException($"Column opsrotaplus.alert_events.kind holds the unrecognized label '{kind}'."),
								ActorUserId = await reader.IsDBNullAsync(2, cancellationToken).ConfigureAwait(false) ? null : reader.GetGuid(2),
								Detail = await reader.IsDBNullAsync(3, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(3),
							},
							RecordedAt = reader.GetDateTime(4),
						});
					}
				}

				return entries;
			},
			"Failed to read the history of an alert",
			cancellationToken).ConfigureAwait(false);

		return new AlertDetails { Alert = alert, History = history };
	}

	private static string ToContinuationToken(Alert alert)
	{
		Span<byte> bytes = stackalloc byte[CONTINUATION_LENGTH];
		BinaryPrimitives.WriteInt64BigEndian(bytes, alert.OpenedAt.Ticks);
		_ = alert.Id.TryWriteBytes(bytes[sizeof(long)..]);

		return Base64Url.EncodeToString(bytes);
	}

	private static (DateTime OpenedAt, Guid Id) ParseContinuationToken(string token, string paramName)
	{
		Span<byte> bytes = stackalloc byte[CONTINUATION_LENGTH];
		if (Base64Url.IsValid(token, out int length)
			&& length == CONTINUATION_LENGTH
			&& Base64Url.TryDecodeFromChars(token, bytes, out _)
			&& BinaryPrimitives.ReadInt64BigEndian(bytes) is long ticks
			&& ticks >= 0 && ticks <= DateTime.MaxValue.Ticks)
		{
			return (new DateTime(ticks, DateTimeKind.Utc), new Guid(bytes[sizeof(long)..]));
		}

		throw new ArgumentException("The continuation token is not one a page of alerts returned.", paramName);
	}
}
