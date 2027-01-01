// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using NpgsqlTypes;

namespace GoldBull.LogMgmt.Evidence;

/// <summary>The statements on the checkpoint chain. The advisory lock (1819240307, 4) lets one writer extend it at a time.</summary>
internal static class LogCheckpointDatabase
{
	/// <summary>The key of the chain lock, for the lock functions.</summary>
	internal const string LOCK_KEY = "1819240307, 4";

	/// <summary>Reads the chain, or a part of it, in sequence.</summary>
	/// <param name="connection">An open connection.</param>
	/// <param name="after">Only checkpoints of a higher sequence number.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the checkpoints.</returns>
	/// <exception cref="JsonException">Thrown when the partitions of a checkpoint cannot be read.</exception>
	internal static async Task<List<LogCheckpoint>> ReadAsync(NpgsqlConnection connection, long after = 0, CancellationToken cancellationToken = default)
	{
		NpgsqlCommand command = new(
			"SELECT sequence, kind, range_from, range_to, partitions::text, previous_hash, format_version, key_id, signature "
			+ "FROM logging.checkpoints WHERE sequence > @AFTER ORDER BY sequence",
			connection);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("AFTER", after);
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				List<LogCheckpoint> checkpoints = [];
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					checkpoints.Add(new LogCheckpoint
					{
						Sequence = reader.GetInt64(0),
						Kind = System.Enum.Parse<LogCheckpointKind>(reader.GetString(1)),
						From = await reader.IsDBNullAsync(2, cancellationToken).ConfigureAwait(false)
							? null
							: await reader.GetFieldValueAsync<DateTimeOffset>(2, cancellationToken).ConfigureAwait(false),
						To = await reader.GetFieldValueAsync<DateTimeOffset>(3, cancellationToken).ConfigureAwait(false),
						Partitions = JsonSerializer.Deserialize(reader.GetString(4), LogCheckpointJsonContext.Default.IReadOnlyListLogCheckpointPartition) ?? [],
						PreviousHash = await reader.IsDBNullAsync(5, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(5),
						FormatVersion = reader.GetInt32(6),
						KeyId = reader.GetString(7),
						Signature = reader.GetString(8),
					});
				}

				return checkpoints;
			}
		}
	}

	/// <summary>Signs a checkpoint as the next of the chain and stores it. The caller holds the chain lock.</summary>
	/// <param name="connection">An open connection.</param>
	/// <param name="head">The newest checkpoint, or <see langword="null"/> for an empty chain.</param>
	/// <param name="checkpoint">The content; its position in the chain is filled in here.</param>
	/// <param name="signer">The signer.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the stored checkpoint.</returns>
	internal static async Task<LogCheckpoint> AppendAsync(
		NpgsqlConnection connection,
		LogCheckpoint? head,
		LogCheckpoint checkpoint,
		ILogCheckpointSigner signer,
		CancellationToken cancellationToken)
	{
		LogCheckpoint signed = await LogCheckpointCanonical.SignAsync(
			checkpoint with
			{
				Sequence = (head?.Sequence ?? 0) + 1,
				PreviousHash = head is null ? null : LogCheckpointCanonical.Hash(head),
			},
			signer,
			cancellationToken).ConfigureAwait(false);

		NpgsqlCommand command = new(
			"INSERT INTO logging.checkpoints (sequence, kind, range_from, range_to, partitions, previous_hash, format_version, key_id, signature) "
			+ "VALUES (@SEQUENCE, @KIND, @FROM, @TO, @PARTITIONS, @PREVIOUS, @VERSION, @KEY, @SIGNATURE)",
			connection);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("SEQUENCE", signed.Sequence);
			_ = command.Parameters.AddWithValue("KIND", signed.Kind.ToString());
			_ = command.Parameters.AddWithValue("FROM", NpgsqlDbType.TimestampTz, signed.From is { } from ? from.UtcDateTime : DBNull.Value);
			_ = command.Parameters.AddWithValue("TO", NpgsqlDbType.TimestampTz, signed.To.UtcDateTime);
			_ = command.Parameters.AddWithValue("PARTITIONS", NpgsqlDbType.Jsonb,
				JsonSerializer.Serialize(signed.Partitions, LogCheckpointJsonContext.Default.IReadOnlyListLogCheckpointPartition));
			_ = command.Parameters.AddWithValue("PREVIOUS", NpgsqlDbType.Text, signed.PreviousHash is { } previous ? previous : DBNull.Value);
			_ = command.Parameters.AddWithValue("VERSION", signed.FormatVersion);
			_ = command.Parameters.AddWithValue("KEY", signed.KeyId);
			_ = command.Parameters.AddWithValue("SIGNATURE", signed.Signature);
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}

		return signed;
	}
}
