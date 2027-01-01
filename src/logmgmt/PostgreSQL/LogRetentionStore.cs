// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using NpgsqlTypes;

namespace GoldBull.LogMgmt;

/// <summary>Manages legal holds and reads the monthly partitions, through the routines of the <c>logging</c> schema.</summary>
internal sealed class LogRetentionStore(NpgsqlDataSource dataSource, TimeSpan holdLockTimeout) : ILogRetentionStore
{
	private const int MAX_REASON = 1000;

	private const int MAX_ACTOR = 255;

	/// <inheritdoc/>
	public async Task<LogHoldPlacement> PlaceHoldAsync(
		Guid? applicationId,
		DateTimeOffset heldFrom,
		DateTimeOffset heldTo,
		string reason,
		string actor,
		CancellationToken cancellationToken = default)
	{
		if (applicationId == Guid.Empty)
		{
			throw new ArgumentException("The application id is empty; use null for all applications.", nameof(applicationId));
		}

		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(heldTo, heldFrom);
		ValidateTexts(reason, actor);

		NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			// A transaction, so that the lock timeout applies to this hold only.
			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
			await using (transaction.ConfigureAwait(false))
			{
				NpgsqlCommand timeout = new("SELECT set_config('lock_timeout', @TIMEOUT, true)", connection, transaction);
				await using (timeout.ConfigureAwait(false))
				{
					_ = timeout.Parameters.AddWithValue("TIMEOUT", ((long)holdLockTimeout.TotalMilliseconds).ToString(CultureInfo.InvariantCulture));
					_ = await timeout.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
				}

				LogHoldPlacement placement;
				try
				{
					placement = await InsertHoldAsync(connection, transaction, applicationId, heldFrom, heldTo, reason, actor, cancellationToken).ConfigureAwait(false);
				}
				catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.LockNotAvailable)
				{
					throw new TimeoutException("Retention did not release its lock in time, so the hold was not placed. Place it again.", exception);
				}

				await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

				return placement;
			}
		}
	}

	/// <inheritdoc/>
	public async Task<bool> ReleaseHoldAsync(Guid id, string reason, string actor, CancellationToken cancellationToken = default)
	{
		ValidateTexts(reason, actor);

		NpgsqlCommand command = dataSource.CreateCommand("SELECT logging.fn_release_legal_hold(@ID, @REASON, @ACTOR)");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("ID", id);
			_ = command.Parameters.AddWithValue("REASON", reason);
			_ = command.Parameters.AddWithValue("ACTOR", actor);

			return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true;
		}
	}

	/// <inheritdoc/>
	public async Task<LogLegalHold?> GetHoldAsync(Guid id, CancellationToken cancellationToken = default)
	{
		IReadOnlyList<LogLegalHold> holds = await ReadHoldsAsync(true, id, cancellationToken).ConfigureAwait(false);

		return holds.Count == 0 ? null : holds[0];
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<LogLegalHold>> ListHoldsAsync(bool includeReleased = false, CancellationToken cancellationToken = default)
		=> ReadHoldsAsync(includeReleased, null, cancellationToken);

	/// <inheritdoc/>
	public async Task<IReadOnlyList<LogPartitionStatus>> ListPartitionsAsync(CancellationToken cancellationToken = default)
	{
		NpgsqlCommand command = dataSource.CreateCommand(
			"SELECT partition_name, range_from, range_to, size_bytes, is_held, is_detached, is_detach_pending, is_indexed FROM logging.fn_list_partitions()");
		await using (command.ConfigureAwait(false))
		{
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				List<LogPartitionStatus> partitions = [];
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					partitions.Add(new LogPartitionStatus
					{
						Name = reader.GetString(0),
						From = await reader.GetFieldValueAsync<DateTimeOffset>(1, cancellationToken).ConfigureAwait(false),
						To = await reader.GetFieldValueAsync<DateTimeOffset>(2, cancellationToken).ConfigureAwait(false),
						SizeBytes = reader.GetInt64(3),
						IsHeld = reader.GetBoolean(4),
						IsDetached = reader.GetBoolean(5),
						IsDetachPending = reader.GetBoolean(6),
						IsIndexed = reader.GetBoolean(7),
					});
				}

				return partitions;
			}
		}
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<LogPartitionHistoryEntry>> ListHistoryAsync(CancellationToken cancellationToken = default)
	{
		NpgsqlCommand command = dataSource.CreateCommand(
			"SELECT partition_name, range_from, range_to, action, created_at, created_by FROM logging.fn_list_partition_history()");
		await using (command.ConfigureAwait(false))
		{
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				List<LogPartitionHistoryEntry> entries = [];
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					entries.Add(new LogPartitionHistoryEntry
					{
						PartitionName = reader.GetString(0),
						From = await reader.GetFieldValueAsync<DateTimeOffset>(1, cancellationToken).ConfigureAwait(false),
						To = await reader.GetFieldValueAsync<DateTimeOffset>(2, cancellationToken).ConfigureAwait(false),
						Action = System.Enum.Parse<LogPartitionAction>(reader.GetString(3)),
						At = await reader.GetFieldValueAsync<DateTimeOffset>(4, cancellationToken).ConfigureAwait(false),
						Actor = reader.GetString(5),
					});
				}

				return entries;
			}
		}
	}

	private static void ValidateTexts(string reason, string actor)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(reason);
		ArgumentException.ThrowIfNullOrWhiteSpace(actor);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(reason.Length, MAX_REASON, nameof(reason));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(actor.Length, MAX_ACTOR, nameof(actor));
	}

	private static async Task<LogHoldPlacement> InsertHoldAsync(
		NpgsqlConnection connection,
		NpgsqlTransaction transaction,
		Guid? applicationId,
		DateTimeOffset heldFrom,
		DateTimeOffset heldTo,
		string reason,
		string actor,
		CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new(
			"SELECT id, created_at, dropped_months, detached_months FROM logging.fn_place_legal_hold(@APPLICATION, @FROM, @TO, @REASON, @ACTOR)",
			connection,
			transaction);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("APPLICATION", NpgsqlDbType.Uuid, applicationId is Guid application ? application : DBNull.Value);
			_ = command.Parameters.AddWithValue("FROM", NpgsqlDbType.TimestampTz, heldFrom.UtcDateTime);
			_ = command.Parameters.AddWithValue("TO", NpgsqlDbType.TimestampTz, heldTo.UtcDateTime);
			_ = command.Parameters.AddWithValue("REASON", reason);
			_ = command.Parameters.AddWithValue("ACTOR", actor);

			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				_ = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);

				return new LogHoldPlacement
				{
					Hold = new LogLegalHold
					{
						Id = reader.GetGuid(0),
						ApplicationId = applicationId,
						From = heldFrom.ToUniversalTime(),
						To = heldTo.ToUniversalTime(),
						Reason = reason,
						PlacedBy = actor,
						PlacedAt = await reader.GetFieldValueAsync<DateTimeOffset>(1, cancellationToken).ConfigureAwait(false),
					},
					DroppedMonths = await reader.GetFieldValueAsync<DateOnly[]>(2, cancellationToken).ConfigureAwait(false),
					DetachedMonths = await reader.GetFieldValueAsync<DateOnly[]>(3, cancellationToken).ConfigureAwait(false),
				};
			}
		}
	}

	private async Task<IReadOnlyList<LogLegalHold>> ReadHoldsAsync(bool includeReleased, Guid? id, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = dataSource.CreateCommand(
			"SELECT id, application_id, range_from, range_to, reason, created_at, created_by, released_at, released_by, release_reason "
			+ "FROM logging.fn_list_legal_holds(@INCLUDE_RELEASED, @ID)");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("INCLUDE_RELEASED", includeReleased);
			_ = command.Parameters.AddWithValue("ID", NpgsqlDbType.Uuid, id is Guid hold ? hold : DBNull.Value);

			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				List<LogLegalHold> holds = [];
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					holds.Add(new LogLegalHold
					{
						Id = reader.GetGuid(0),
						ApplicationId = await reader.IsDBNullAsync(1, cancellationToken).ConfigureAwait(false) ? null : reader.GetGuid(1),
						From = await reader.GetFieldValueAsync<DateTimeOffset>(2, cancellationToken).ConfigureAwait(false),
						To = await reader.GetFieldValueAsync<DateTimeOffset>(3, cancellationToken).ConfigureAwait(false),
						Reason = reader.GetString(4),
						PlacedAt = await reader.GetFieldValueAsync<DateTimeOffset>(5, cancellationToken).ConfigureAwait(false),
						PlacedBy = reader.GetString(6),
						ReleasedAt = await reader.IsDBNullAsync(7, cancellationToken).ConfigureAwait(false)
							? null
							: await reader.GetFieldValueAsync<DateTimeOffset>(7, cancellationToken).ConfigureAwait(false),
						ReleasedBy = await reader.IsDBNullAsync(8, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(8),
						ReleaseReason = await reader.IsDBNullAsync(9, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(9),
					});
				}

				return holds;
			}
		}
	}
}
