// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>Keeps the overrides of assignment groups in PostgreSQL.</summary>
/// <remarks>
/// The exclusion constraint of the table refuses overlapping overrides. A chain spans two rows of different replaced
/// people, so a create holds the lock of the group row while it looks for one.
/// </remarks>
internal sealed class OpsRotaPlusOverrideStore : IOpsRotaPlusOverrideStore
{
	private const string OVERLAP_CONSTRAINT = "ex_overrides_no_overlap";

	private const int MAX_REASON_LENGTH = 1000;

	private const string SELECT_OVERRIDE = """
		SELECT id, assignment_group_id, replaced_user_id, user_id, start_time, end_time, reason, notified_at, cancelled_at, cancelled_by, created_at, created_by
		FROM opsrotaplus.overrides
		""";

	private readonly NpgsqlDataSource _dataSource;

	private readonly ILogger<OpsRotaPlusOverrideStore>? _logger;

	/// <summary>Initializes a new instance of the <see cref="OpsRotaPlusOverrideStore"/> class.</summary>
	/// <param name="dataSource">The data source of the database that holds the <c>opsrotaplus</c> schema.</param>
	/// <param name="logger">Receives the failures of the store, or <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="dataSource"/> is <see langword="null"/>.</exception>
	public OpsRotaPlusOverrideStore(NpgsqlDataSource dataSource, ILogger<OpsRotaPlusOverrideStore>? logger = null)
	{
		ArgumentNullException.ThrowIfNull(dataSource);

		_dataSource = dataSource;
		_logger = logger;
	}

	/// <inheritdoc/>
	public async Task<Guid> CreateAsync(OnCallOverrideCreateRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		DateTime start = ToUtc(request.StartTime);
		DateTime end = ToUtc(request.EndTime);
		ThrowIfMeaningless(request, start, end);

		try
		{
			return await InsertAsync(request, start, end, cancellationToken).ConfigureAwait(false) ?? throw new OnCallOverrideConflictException(
				OnCallOverrideConflict.Chain,
				"One person would be replaced and replacing at the same time in the group.");
		}
		catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ExclusionViolation && ex.ConstraintName == OVERLAP_CONSTRAINT)
		{
			throw new OnCallOverrideConflictException(OnCallOverrideConflict.Overlap, "The override overlaps another one of the group.", ex);
		}
		catch (Exception ex) when (ex is not OnCallOverrideConflictException)
		{
			_logger?.LogException("Failed to add an override", ex);
			throw;
		}
	}

	/// <inheritdoc/>
	public async Task<OnCallOverride?> GetAsync(Guid id, CancellationToken cancellationToken = default)
	{
		IReadOnlyList<OnCallOverride> overrides = await QueryAsync(
			$"{SELECT_OVERRIDE} WHERE id = @id",
			parameters => parameters.AddWithValue("@id", id),
			"Failed to read an override",
			cancellationToken).ConfigureAwait(false);

		return overrides.Count == 0 ? null : overrides[0];
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<OnCallOverride>> ListAsync(
		DateTime rangeStart,
		DateTime rangeEnd,
		Guid? assignmentGroupId = null,
		bool includeCancelled = false,
		CancellationToken cancellationToken = default)
		=> QueryAsync(
			$"""
			{SELECT_OVERRIDE}
			WHERE start_time < @range_end AND end_time > @range_start
				AND (@group_id IS NULL OR assignment_group_id = @group_id)
				AND (@include_cancelled OR cancelled_at IS NULL)
			ORDER BY start_time, id
			""",
			parameters =>
			{
				parameters.AddWithValue("@range_start", NpgsqlDbType.TimestampTz, ToUtc(rangeStart));
				parameters.AddWithValue("@range_end", NpgsqlDbType.TimestampTz, ToUtc(rangeEnd));
				parameters.AddWithValue("@group_id", NpgsqlDbType.Uuid, assignmentGroupId is Guid groupId ? groupId : DBNull.Value);
				parameters.AddWithValue("@include_cancelled", includeCancelled);
			},
			"Failed to list overrides",
			cancellationToken);

	/// <inheritdoc/>
	public Task<bool> CancelAsync(Guid id, CancellationToken cancellationToken = default)
		=> ExecuteAsync(
			"""
			UPDATE opsrotaplus.overrides
			SET cancelled_at = CURRENT_TIMESTAMP, cancelled_by = core.get_actor()
			WHERE id = @id AND cancelled_at IS NULL
			""",
			parameters => parameters.AddWithValue("@id", id),
			async command => await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0,
			"Failed to cancel an override",
			cancellationToken);

	/// <inheritdoc/>
	public Task<bool> MarkNotifiedAsync(Guid id, CancellationToken cancellationToken = default)
		=> ExecuteAsync(
			"UPDATE opsrotaplus.overrides SET notified_at = CURRENT_TIMESTAMP WHERE id = @id AND notified_at IS NULL",
			parameters => parameters.AddWithValue("@id", id),
			async command => await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0,
			"Failed to mark an override as notified",
			cancellationToken);

	/// <inheritdoc/>
	public Task<IReadOnlyList<Guid>> GetOnCallAsync(Guid assignmentGroupId, DateTime at, CancellationToken cancellationToken = default)
		=> ExecuteAsync<IReadOnlyList<Guid>>(
			"SELECT user_id FROM opsrotaplus.fn_on_call_candidates(@group_id, @at) ORDER BY user_id",
			parameters =>
			{
				parameters.AddWithValue("@group_id", assignmentGroupId);
				parameters.AddWithValue("@at", NpgsqlDbType.TimestampTz, ToUtc(at));
			},
			async command =>
			{
				List<Guid> users = [];
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
					{
						users.Add(reader.GetGuid(0));
					}
				}

				return users;
			},
			"Failed to read who is on call",
			cancellationToken);

	// timestamptz takes UTC only; a value without a kind is meant as UTC, as in the other stores.
	private static DateTime ToUtc(DateTime value)
		=> value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc);

	private static void ThrowIfMeaningless(OnCallOverrideCreateRequest request, DateTime start, DateTime end)
	{
		if (request.AssignmentGroupId == Guid.Empty || request.UserId == Guid.Empty || request.ReplacedUserId == Guid.Empty)
		{
			throw new ArgumentException("An override needs a group and a user.", nameof(request));
		}

		if (request.ReplacedUserId == request.UserId)
		{
			throw new ArgumentException("A person cannot replace themselves.", nameof(request));
		}

		if (end <= start)
		{
			throw new ArgumentException("An override ends after it starts.", nameof(request));
		}

		if (request.Reason?.Length > MAX_REASON_LENGTH)
		{
			throw new ArgumentException($"The reason is longer than {MAX_REASON_LENGTH} characters.", nameof(request));
		}
	}

	// Returns null when the override would make a chain.
	private async Task<Guid?> InsertAsync(OnCallOverrideCreateRequest request, DateTime start, DateTime end, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = await _dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			// Read committed, so that the insert sees what was committed while it waited for the lock.
			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
			await using (transaction.ConfigureAwait(false))
			{
				if (OpsRotaPlusAuditActor.Current is string actor)
				{
					NpgsqlCommand setActor = new("SELECT set_config('app.user', @actor, true)", connection, transaction);
					await using (setActor.ConfigureAwait(false))
					{
						setActor.Parameters.AddWithValue("@actor", actor);
						_ = await setActor.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
					}
				}

				NpgsqlCommand lockGroup = new("SELECT 1 FROM opsrotaplus.assignment_groups WHERE id = @group_id FOR NO KEY UPDATE", connection, transaction);
				await using (lockGroup.ConfigureAwait(false))
				{
					lockGroup.Parameters.AddWithValue("@group_id", request.AssignmentGroupId);
					_ = await lockGroup.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
				}

				NpgsqlCommand insert = new(
					"""
					INSERT INTO opsrotaplus.overrides (assignment_group_id, replaced_user_id, user_id, start_time, end_time, reason)
					SELECT @group_id, @replaced_user_id, @user_id, @start_time, @end_time, @reason
					WHERE NOT EXISTS (
						SELECT 1
						FROM opsrotaplus.overrides AS o
						WHERE o.assignment_group_id = @group_id
							AND o.cancelled_at IS NULL
							AND o.start_time < @end_time
							AND o.end_time > @start_time
							AND (o.replaced_user_id = @user_id OR o.user_id = @replaced_user_id))
					RETURNING id
					""",
					connection,
					transaction);
				await using (insert.ConfigureAwait(false))
				{
					insert.Parameters.AddWithValue("@group_id", request.AssignmentGroupId);
					insert.Parameters.AddWithValue("@replaced_user_id", NpgsqlDbType.Uuid, request.ReplacedUserId is Guid replaced ? replaced : DBNull.Value);
					insert.Parameters.AddWithValue("@user_id", request.UserId);
					insert.Parameters.AddWithValue("@start_time", NpgsqlDbType.TimestampTz, start);
					insert.Parameters.AddWithValue("@end_time", NpgsqlDbType.TimestampTz, end);
					insert.Parameters.AddWithValue("@reason", NpgsqlDbType.Text, (object?)request.Reason ?? DBNull.Value);
					Guid? id = await insert.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as Guid?;
					await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

					return id;
				}
			}
		}
	}

	private Task<IReadOnlyList<OnCallOverride>> QueryAsync(string sql, Action<NpgsqlParameterCollection> bind, string failureMessage, CancellationToken cancellationToken)
		=> ExecuteAsync<IReadOnlyList<OnCallOverride>>(
			sql,
			bind,
			async command =>
			{
				List<OnCallOverride> overrides = [];
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
					{
						overrides.Add(new OnCallOverride
						{
							Id = reader.GetGuid(0),
							AssignmentGroupId = reader.GetGuid(1),
							ReplacedUserId = await reader.IsDBNullAsync(2, cancellationToken).ConfigureAwait(false) ? null : reader.GetGuid(2),
							UserId = reader.GetGuid(3),
							StartTime = reader.GetDateTime(4),
							EndTime = reader.GetDateTime(5),
							Reason = await reader.IsDBNullAsync(6, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(6),
							NotifiedAt = await reader.IsDBNullAsync(7, cancellationToken).ConfigureAwait(false) ? null : reader.GetDateTime(7),
							CancelledAt = await reader.IsDBNullAsync(8, cancellationToken).ConfigureAwait(false) ? null : reader.GetDateTime(8),
							CancelledBy = await reader.IsDBNullAsync(9, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(9),
							CreatedAt = reader.GetDateTime(10),
							CreatedBy = reader.GetString(11)
						});
					}
				}

				return overrides;
			},
			failureMessage,
			cancellationToken);

	private async Task<TResult> ExecuteAsync<TResult>(
		string sql,
		Action<NpgsqlParameterCollection> bind,
		Func<NpgsqlCommand, Task<TResult>> run,
		string failureMessage,
		CancellationToken cancellationToken)
	{
		try
		{
			return await OpsRotaPlusCommands.ExecuteAsync(_dataSource, sql, bind, run, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			_logger?.LogException(failureMessage, ex);
			throw;
		}
	}
}
