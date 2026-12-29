// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>Keeps alerts, their notifications and their history in PostgreSQL.</summary>
/// <remarks>
/// Each change of status, run number or deadline mark is one conditional statement, so that callers in several processes
/// cannot undo each other. The audit columns name the ambient <see cref="OpsRotaPlusAuditActor"/>, or without one the actor of
/// the connection, as in the other stores.
/// </remarks>
internal sealed partial class OpsRotaPlusAlertStore : IOpsRotaPlusAlertStore
{
	// The limits of the check constraints in 00002-alerts.pgsql.
	private const int MAX_DEDUP_KEY_LENGTH = 512;

	private const int MAX_TICKET_REFERENCE_LENGTH = 255;

	private const int MAX_ACTOR_NAME_LENGTH = 255;

	private const string SELECT_ALERT = """
		SELECT
			id, assignment_group_id, dedup_key, status, run_number, severity, data, ticket_reference, assignee_user_id, created_at,
			acknowledged_at, acknowledged_by_user_id, acknowledged_by_name, resolved_at, resolved_by_user_id, resolved_by_name,
			resolve_by, resolve_by_source, on_hold_since, held_seconds, source_answered_at, sla_warned_for, sla_breached_for
		FROM opsrotaplus.alerts
		""";

	private const string NOTIFICATION_MATCH = """
		alert_id = @alert_id AND run_number = @run_number AND plan_number = @plan_number AND repeat_number = @repeat_number
		AND level_number = @level_number AND purpose = @purpose AND deadline IS NOT DISTINCT FROM @deadline
		AND user_id IS NOT DISTINCT FROM @user_id AND group_id IS NOT DISTINCT FROM @group_id AND channel = @channel
		""";

	private readonly ILogger<OpsRotaPlusAlertStore>? _logger;

	/// <summary>Initializes a new instance of the <see cref="OpsRotaPlusAlertStore"/> class.</summary>
	/// <param name="dataSource">The data source of the database that holds the <c>opsrotaplus</c> schema.</param>
	/// <param name="logger">Receives the failures of the store, or <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="dataSource"/> is <see langword="null"/>.</exception>
	public OpsRotaPlusAlertStore(NpgsqlDataSource dataSource, ILogger<OpsRotaPlusAlertStore>? logger = null)
	{
		ArgumentNullException.ThrowIfNull(dataSource);

		DataSource = dataSource;
		_logger = logger;
	}

	/// <summary>Gets the data source of the database that holds the <c>opsrotaplus</c> schema.</summary>
	/// <value>The data source; the caller owns it.</value>
	internal NpgsqlDataSource DataSource { get; }

	/// <inheritdoc/>
	public async Task<AlertOpenResult> CreateOrGetAsync(AlertOpenRequest request, AlertSeverity defaultSeverity, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.Data, nameof(request));
		ThrowIfEmptyOrTooLong(request.DedupKey, MAX_DEDUP_KEY_LENGTH, nameof(request));
		if (request.TicketReference is not null)
		{
			ThrowIfEmptyOrTooLong(request.TicketReference, MAX_TICKET_REFERENCE_LENGTH, nameof(request));
		}

		string newSeverity = ToLabel(request.Severity ?? defaultSeverity);

		// A further turn is needed only when the unresolved alert of the key was resolved between two statements.
		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();

			Guid? createdId = await ScalarAsync<Guid>(
				"""
				INSERT INTO opsrotaplus.alerts (assignment_group_id, dedup_key, severity, data, ticket_reference)
				VALUES (@group_id, @dedup_key, @severity, @data, @ticket_reference)
				ON CONFLICT (dedup_key) WHERE status <> 'resolved' DO NOTHING
				RETURNING id
				""",
				parameters =>
				{
					parameters.AddWithValue("@group_id", request.AssignmentGroupId);
					parameters.AddWithValue("@dedup_key", request.DedupKey);
					parameters.AddWithValue("@severity", newSeverity);
					parameters.AddWithValue("@data", NpgsqlDbType.Jsonb, request.Data);
					AddNullable(parameters, "@ticket_reference", NpgsqlDbType.Text, request.TicketReference);
				},
				"Failed to open an alert",
				cancellationToken).ConfigureAwait(false);
			if (createdId is Guid id)
			{
				return new AlertOpenResult { Alert = await GetExistingAsync(id, cancellationToken).ConfigureAwait(false), Created = true };
			}

			if (request.Severity is AlertSeverity reported)
			{
				Guid? raisedId = await ScalarAsync<Guid>(
					"""
					UPDATE opsrotaplus.alerts
					SET severity = @severity
					WHERE dedup_key = @dedup_key AND status <> 'resolved'
						AND array_position(ARRAY['low', 'medium', 'high', 'critical'], severity)
							< array_position(ARRAY['low', 'medium', 'high', 'critical'], @severity)
					RETURNING id
					""",
					parameters =>
					{
						parameters.AddWithValue("@dedup_key", request.DedupKey);
						parameters.AddWithValue("@severity", ToLabel(reported));
					},
					"Failed to raise the severity of an alert",
					cancellationToken).ConfigureAwait(false);
				if (raisedId is Guid raised)
				{
					return new AlertOpenResult { Alert = await GetExistingAsync(raised, cancellationToken).ConfigureAwait(false), Created = false, SeverityRaised = true };
				}
			}

			Alert? existing = await QueryAlertAsync(
				$"{SELECT_ALERT} WHERE dedup_key = @dedup_key AND status <> 'resolved'",
				parameters => parameters.AddWithValue("@dedup_key", request.DedupKey),
				cancellationToken).ConfigureAwait(false);
			if (existing is not null)
			{
				return new AlertOpenResult { Alert = existing, Created = false };
			}
		}
	}

	/// <inheritdoc/>
	public Task<Alert?> GetAsync(Guid alertId, CancellationToken cancellationToken = default)
		=> QueryAlertAsync($"{SELECT_ALERT} WHERE id = @id", parameters => parameters.AddWithValue("@id", alertId), cancellationToken);

	/// <inheritdoc/>
	public Task<AlertStatus?> AcknowledgeAsync(Guid alertId, AlertActor actor, CancellationToken cancellationToken = default)
		=> ChangeStatusAsync(
			"""
			WITH prior AS (
				SELECT id, status FROM opsrotaplus.alerts WHERE id = @id FOR UPDATE
			), changed AS (
				UPDATE opsrotaplus.alerts AS a
				SET status = 'acknowledged', acknowledged_at = CURRENT_TIMESTAMP, acknowledged_by_user_id = @user_id, acknowledged_by_name = @name
				FROM prior
				WHERE a.id = prior.id AND prior.status IN ('open', 'unacknowledged')
			)
			SELECT status FROM prior
			""",
			alertId,
			actor,
			"Failed to acknowledge an alert",
			cancellationToken);

	/// <inheritdoc/>
	public Task<AlertStatus?> ResolveAsync(Guid alertId, AlertActor actor, CancellationToken cancellationToken = default)
		=> ChangeStatusAsync(
			"""
			WITH prior AS (
				SELECT id, status FROM opsrotaplus.alerts WHERE id = @id FOR UPDATE
			), changed AS (
				UPDATE opsrotaplus.alerts AS a
				SET status = 'resolved', resolved_at = CURRENT_TIMESTAMP, resolved_by_user_id = @user_id, resolved_by_name = @name
				FROM prior
				WHERE a.id = prior.id AND prior.status <> 'resolved'
			)
			SELECT status FROM prior
			""",
			alertId,
			actor,
			"Failed to resolve an alert",
			cancellationToken);

	/// <inheritdoc/>
	public async Task<Alert?> MarkUnacknowledgedAsync(Guid alertId, int runNumber, CancellationToken cancellationToken = default)
	{
		_ = await ChangeAsync(
			"UPDATE opsrotaplus.alerts SET status = 'unacknowledged' WHERE id = @id AND run_number = @run_number AND status = 'open'",
			parameters => AddAlertRun(parameters, alertId, runNumber),
			"Failed to mark an alert unacknowledged",
			cancellationToken).ConfigureAwait(false);

		return await GetAsync(alertId, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public Task<int?> StartNewRunAsync(Guid alertId, int expectedRunNumber, CancellationToken cancellationToken = default)
		=> ScalarAsync<int>(
			"""
			UPDATE opsrotaplus.alerts
			SET run_number = run_number + 1, status = CASE WHEN status = 'unacknowledged' THEN 'open' ELSE status END
			WHERE id = @id AND run_number = @run_number AND status <> 'resolved'
			RETURNING run_number
			""",
			parameters => AddAlertRun(parameters, alertId, expectedRunNumber),
			"Failed to start a new run of an alert",
			cancellationToken);

	/// <inheritdoc/>
	public Task<int?> ReassignAsync(Guid alertId, Guid assignmentGroupId, int expectedRunNumber, CancellationToken cancellationToken = default)
		=> ScalarAsync<int>(
			"""
			UPDATE opsrotaplus.alerts
			SET assignment_group_id = @group_id, run_number = run_number + 1, status = 'open', assignee_user_id = NULL,
				acknowledged_at = NULL, acknowledged_by_user_id = NULL, acknowledged_by_name = NULL
			WHERE id = @id AND run_number = @run_number AND status <> 'resolved'
			RETURNING run_number
			""",
			parameters =>
			{
				AddAlertRun(parameters, alertId, expectedRunNumber);
				parameters.AddWithValue("@group_id", assignmentGroupId);
			},
			"Failed to reassign an alert",
			cancellationToken);

	/// <inheritdoc/>
	public Task<bool> SetTicketReferenceAsync(Guid alertId, string ticketReference, CancellationToken cancellationToken = default)
	{
		ThrowIfEmptyOrTooLong(ticketReference, MAX_TICKET_REFERENCE_LENGTH, nameof(ticketReference));

		return ChangeAsync(
			"UPDATE opsrotaplus.alerts SET ticket_reference = @ticket_reference WHERE id = @id AND status <> 'resolved'",
			parameters =>
			{
				parameters.AddWithValue("@id", alertId);
				parameters.AddWithValue("@ticket_reference", ticketReference);
			},
			"Failed to link a ticket to an alert",
			cancellationToken);
	}

	/// <inheritdoc/>
	public Task<Guid?> AssignOnCallAsync(Guid alertId, Guid assignmentGroupId, int runNumber, CancellationToken cancellationToken = default)
		=> ScalarAsync<Guid>(
			"CALL opsrotaplus.sp_assign_alert(@id, @group_id, @run_number, NULL)",
			parameters =>
			{
				AddAlertRun(parameters, alertId, runNumber);
				parameters.AddWithValue("@group_id", assignmentGroupId);
			},
			"Failed to assign the person on call to an alert",
			cancellationToken);

	/// <inheritdoc/>
	public Task<Guid?> GetNextOnCallAsync(Guid assignmentGroupId, DateTime at, IReadOnlyCollection<Guid>? excludedUserIds = null, CancellationToken cancellationToken = default)
		=> ScalarAsync<Guid>(
			"SELECT opsrotaplus.fn_take_on_call_turn(@group_id, @at, @excluded)",
			parameters =>
			{
				parameters.AddWithValue("@group_id", assignmentGroupId);
				AddTime(parameters, "@at", at);
				AddNullable(parameters, "@excluded", NpgsqlDbType.Array | NpgsqlDbType.Uuid, excludedUserIds?.ToArray());
			},
			"Failed to take the next person on call",
			cancellationToken);

	/// <inheritdoc/>
	public Task<bool> SaveDeadlineAsync(Guid alertId, int runNumber, AlertDeadline deadline, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(deadline);
		string? origin = deadline.Origin switch
		{
			null => null,
			AlertDeadlineOrigin.Ticket => "ticket",
			AlertDeadlineOrigin.SlaTarget => "sla_target",
			_ => throw new ArgumentOutOfRangeException(nameof(deadline), deadline.Origin, "Unrecognized deadline origin."),
		};

		return ChangeAsync(
			"""
			UPDATE opsrotaplus.alerts
			SET resolve_by = @resolve_by, resolve_by_source = @source, on_hold_since = @on_hold_since,
				held_seconds = @held_seconds, source_answered_at = @source_answered_at
			WHERE id = @id AND run_number = @run_number AND status <> 'resolved'
			""",
			parameters =>
			{
				AddAlertRun(parameters, alertId, runNumber);
				AddTime(parameters, "@resolve_by", deadline.ResolveBy);
				AddNullable(parameters, "@source", NpgsqlDbType.Text, origin);
				AddTime(parameters, "@on_hold_since", deadline.OnHoldSince);
				parameters.AddWithValue("@held_seconds", deadline.HeldSeconds);
				AddTime(parameters, "@source_answered_at", deadline.SourceAnsweredAt);
			},
			"Failed to store the deadline of an alert",
			cancellationToken);
	}

	/// <inheritdoc/>
	public Task<bool> MarkDeadlineWarnedAsync(Guid alertId, int runNumber, DateTime deadline, CancellationToken cancellationToken = default)
		=> ChangeAsync(
			"UPDATE opsrotaplus.alerts SET sla_warned_for = @deadline WHERE id = @id AND run_number = @run_number AND status <> 'resolved'",
			parameters =>
			{
				AddAlertRun(parameters, alertId, runNumber);
				AddTime(parameters, "@deadline", deadline);
			},
			"Failed to mark the deadline warning of an alert",
			cancellationToken);

	/// <inheritdoc/>
	public async Task<bool> ReopenForDeadlineAsync(Guid alertId, int runNumber, DateTime deadline, CancellationToken cancellationToken = default)
	{
		void Bind(NpgsqlParameterCollection parameters)
		{
			AddAlertRun(parameters, alertId, runNumber);
			AddTime(parameters, "@deadline", deadline);
		}

		bool reopened = await ChangeAsync(
			"""
			UPDATE opsrotaplus.alerts
			SET status = 'open', acknowledged_at = NULL, acknowledged_by_user_id = NULL, acknowledged_by_name = NULL,
				sla_breached_for = @deadline
			WHERE id = @id AND run_number = @run_number AND status = 'acknowledged' AND sla_breached_for IS DISTINCT FROM @deadline
			""",
			Bind,
			"Failed to reopen an alert for its deadline",
			cancellationToken).ConfigureAwait(false);

		// A repeated call, or the caller that lost the race, finds the alert already reopened.
		return reopened || await ScalarAsync<bool>(
			"""
			SELECT EXISTS (
				SELECT 1 FROM opsrotaplus.alerts
				WHERE id = @id AND run_number = @run_number AND status = 'open' AND sla_breached_for = @deadline
			)
			""",
			Bind,
			"Failed to read the deadline mark of an alert",
			cancellationToken).ConfigureAwait(false) is true;
	}

	/// <inheritdoc/>
	public async Task<bool> ClaimNotificationAsync(AlertNotificationKey key, CancellationToken cancellationToken = default)
	{
		ThrowIfNotOneRecipient(key);

		// The update changes nothing; it makes the statement answer the row that is already there.
		return await ScalarAsync<bool>(
			"""
			INSERT INTO opsrotaplus.notifications AS n
				(alert_id, run_number, plan_number, repeat_number, level_number, purpose, deadline, user_id, group_id, channel)
			VALUES
				(@alert_id, @run_number, @plan_number, @repeat_number, @level_number, @purpose, @deadline, @user_id, @group_id, @channel)
			ON CONFLICT ON CONSTRAINT uq_notifications_key DO UPDATE SET alert_id = n.alert_id
			RETURNING n.sent_at IS NULL
			""",
			parameters => AddNotificationKey(parameters, key),
			"Failed to claim a notification",
			cancellationToken).ConfigureAwait(false) is true;
	}

	/// <inheritdoc/>
	public async Task CompleteNotificationAsync(AlertNotificationKey key, CancellationToken cancellationToken = default)
	{
		ThrowIfNotOneRecipient(key);

		bool claimed = await ChangeAsync(
			$"UPDATE opsrotaplus.notifications SET sent_at = COALESCE(sent_at, CURRENT_TIMESTAMP) WHERE {NOTIFICATION_MATCH}",
			parameters => AddNotificationKey(parameters, key),
			"Failed to mark a notification sent",
			cancellationToken).ConfigureAwait(false);
		if (!claimed)
		{
			throw new InvalidOperationException($"The notification of alert {key.AlertId} to {(key.GroupId is null ? $"user {key.UserId}" : $"group {key.GroupId}")} was never claimed.");
		}
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<NotificationType>> GetNotifiedChannelsAsync(Guid alertId, Guid userId, CancellationToken cancellationToken = default)
	{
		List<string> labels = await ReadColumnAsync<string>(
			"SELECT DISTINCT channel FROM opsrotaplus.notifications WHERE alert_id = @id AND user_id = @user_id AND sent_at IS NOT NULL",
			parameters =>
			{
				parameters.AddWithValue("@id", alertId);
				parameters.AddWithValue("@user_id", userId);
			},
			"Failed to read the notified channels of an alert",
			cancellationToken).ConfigureAwait(false);

		return [.. labels.Select(OpsRotaPlusDataOperations.ParseNotificationType)];
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<Guid>> ClaimAutomationRulesAsync(Guid alertId, int runNumber, IReadOnlyList<Guid> ruleIds, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(ruleIds);
		if (ruleIds.Count == 0)
		{
			return [];
		}

		Guid[] rules = [.. ruleIds.Distinct()];
		void Bind(NpgsqlParameterCollection parameters)
		{
			AddAlertRun(parameters, alertId, runNumber);
			parameters.AddWithValue("@rules", NpgsqlDbType.Array | NpgsqlDbType.Uuid, rules);
		}

		// The share lock holds the run number until the insert commits, so a superseded run claims nothing.
		// Inserting in one order keeps concurrent claims of the same rules from deadlocking.
		_ = await ChangeAsync(
			"""
			INSERT INTO opsrotaplus.alert_automations (alert_id, rule_id, run_number)
			SELECT a.id, r.rule_id, a.run_number
			FROM (SELECT id, run_number FROM opsrotaplus.alerts WHERE id = @id AND run_number = @run_number FOR SHARE) AS a
			CROSS JOIN unnest(@rules) AS r (rule_id)
			ORDER BY r.rule_id
			ON CONFLICT (alert_id, rule_id) DO NOTHING
			""",
			Bind,
			"Failed to claim automation rules",
			cancellationToken).ConfigureAwait(false);

		List<Guid> ofThisRun = await ReadColumnAsync<Guid>(
			"SELECT rule_id FROM opsrotaplus.alert_automations WHERE alert_id = @id AND run_number = @run_number AND rule_id = ANY(@rules)",
			Bind,
			"Failed to read the claimed automation rules",
			cancellationToken).ConfigureAwait(false);

		return [.. rules.Where(ofThisRun.Contains)];
	}

	/// <inheritdoc/>
	public async Task AppendEventAsync(AlertEvent alertEvent, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(alertEvent);
		if (!Enum.IsDefined(alertEvent.Kind))
		{
			throw new ArgumentOutOfRangeException(nameof(alertEvent), alertEvent.Kind, "Unrecognized alert event kind.");
		}

		_ = await ChangeAsync(
			"""
			INSERT INTO opsrotaplus.alert_events (alert_id, run_number, kind, actor_user_id, detail)
			VALUES (@id, @run_number, @kind, @actor_user_id, @detail)
			""",
			parameters =>
			{
				AddAlertRun(parameters, alertEvent.AlertId, alertEvent.RunNumber);
				parameters.AddWithValue("@kind", JsonNamingPolicy.SnakeCaseLower.ConvertName(alertEvent.Kind.ToString()));
				AddNullable(parameters, "@actor_user_id", NpgsqlDbType.Uuid, alertEvent.ActorUserId);
				AddNullable(parameters, "@detail", NpgsqlDbType.Text, alertEvent.Detail);
			},
			"Failed to add an alert event",
			cancellationToken).ConfigureAwait(false);
	}
}
