// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.LogMgmt.Evidence;

/// <summary>Checks the stored entries against the chain of signed checkpoints.</summary>
/// <remarks>
/// The login needs <c>SELECT</c> on <c>logging.logs</c>, <c>logging.checkpoints</c>, <c>logging.exports</c> and on any
/// detached month table, and <c>EXECUTE</c> on <c>logging.fn_list_partition_history</c>.
/// </remarks>
/// <param name="dataSource">The database.</param>
public sealed class LogCheckpointVerifier(NpgsqlDataSource dataSource) : ILogCheckpointVerifier
{
	/// <inheritdoc/>
	public async Task<LogVerificationReport> VerifyAsync(
		IReadOnlyCollection<string> trustedPublicKeys,
		IReadOnlyList<LogCheckpoint>? published = null,
		CancellationToken cancellationToken = default)
	{
		using LogCheckpointTrustedKeys keys = new(trustedPublicKeys);

		NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			// One snapshot of the chain, the history and the rows.
			NpgsqlTransaction snapshot = await connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancellationToken).ConfigureAwait(false);
			await using (snapshot.ConfigureAwait(false))
			{
				List<LogVerificationFinding> findings = [];
				List<LogCheckpoint> chain;
				try
				{
					chain = await LogCheckpointDatabase.ReadAsync(connection, cancellationToken: cancellationToken).ConfigureAwait(false);
				}
				catch (Exception exception) when (exception is JsonException or ArgumentException)
				{
					// A stored checkpoint that cannot even be read was changed.
					return new LogVerificationReport
					{
						Checkpoints = 0,
						PublishedCompared = published is not null,
						Findings = [new LogVerificationFinding { Outcome = LogVerificationOutcome.CheckpointAltered }],
					};
				}

				CheckChain(chain, keys, findings);
				CheckPublished(chain, published, findings);
				await CheckRowsAsync(connection, chain, findings, cancellationToken).ConfigureAwait(false);

				return new LogVerificationReport { Checkpoints = chain.Count, PublishedCompared = published is not null, Findings = findings };
			}
		}
	}

	private static LogVerificationFinding Finding(LogVerificationOutcome outcome, long? sequence = null, string? partition = null)
		=> new() { Outcome = outcome, Sequence = sequence, Partition = partition };

	private static void CheckChain(List<LogCheckpoint> chain, LogCheckpointTrustedKeys keys, List<LogVerificationFinding> findings)
	{
		LogCheckpoint? previous = null;
		DateTimeOffset? sealedTo = null;
		foreach (LogCheckpoint checkpoint in chain)
		{
			bool follows = checkpoint.Sequence == (previous?.Sequence ?? 0) + 1
				&& checkpoint.PreviousHash == (previous is null ? null : LogCheckpointCanonical.Hash(previous))
				&& (checkpoint.Kind != LogCheckpointKind.Window || checkpoint.From == sealedTo);
			if (!follows)
			{
				findings.Add(Finding(LogVerificationOutcome.CheckpointMissing, checkpoint.Sequence));
			}

			LogSignatureState signature = keys.Check(checkpoint);
			if (signature != LogSignatureState.Valid)
			{
				findings.Add(Finding(
					signature == LogSignatureState.UnknownKey ? LogVerificationOutcome.UnknownKey : LogVerificationOutcome.CheckpointAltered,
					checkpoint.Sequence));
			}

			previous = checkpoint;
			sealedTo = checkpoint.Kind == LogCheckpointKind.Window ? checkpoint.To : sealedTo;
		}
	}

	private static void CheckPublished(List<LogCheckpoint> chain, IReadOnlyList<LogCheckpoint>? published, List<LogVerificationFinding> findings)
	{
		Dictionary<long, string> stored = chain.ToDictionary(static checkpoint => checkpoint.Sequence, LogCheckpointCanonical.Hash);
		foreach (LogCheckpoint copy in published ?? [])
		{
			if (!stored.TryGetValue(copy.Sequence, out string? hash))
			{
				findings.Add(Finding(LogVerificationOutcome.PublishedMissing, copy.Sequence));
			}
			else if (hash != LogCheckpointCanonical.Hash(copy))
			{
				findings.Add(Finding(LogVerificationOutcome.PublishedDiffers, copy.Sequence));
			}
		}
	}

	private static async Task CheckRowsAsync(
		NpgsqlConnection connection,
		List<LogCheckpoint> chain,
		List<LogVerificationFinding> findings,
		CancellationToken cancellationToken)
	{
		List<LogCheckpoint> windows = [.. chain.Where(static checkpoint => checkpoint.Kind == LogCheckpointKind.Window)];
		Dictionary<string, DateTimeOffset> drops = await ReadDropsAsync(connection, cancellationToken).ConfigureAwait(false);
		Dictionary<string, bool> tables = await LogMonthHasher.ReadMonthTablesAsync(connection, cancellationToken).ConfigureAwait(false);
		Dictionary<(string Month, int Window), LogMonthDigest> actual = [];
		if (windows.Count > 0)
		{
			foreach (LogMonthDigest digest in await LogMonthHasher
				.HashAsync(connection, null, windows[^1].To, [.. windows.Select(static window => window.To)], null, cancellationToken)
				.ConfigureAwait(false))
			{
				actual[(digest.Month, digest.Window)] = digest;
			}
		}

		HashSet<string> missing = new(StringComparer.Ordinal);
		HashSet<string> retired = new(
			chain.Where(static checkpoint => checkpoint.Kind == LogCheckpointKind.Retirement)
				.SelectMany(static checkpoint => checkpoint.Partitions)
				.Select(static partition => partition.Name),
			StringComparer.Ordinal);
		for (int index = 0; index < windows.Count; index++)
		{
			LogCheckpoint window = windows[index];
			foreach (LogCheckpointPartition expected in window.Partitions)
			{
				// Rows that were sealed before a drop are gone with it. A history entry alone, without the table being gone
				// or a signed record of the retirement, hides nothing.
				if (drops.TryGetValue(expected.Name, out DateTimeOffset dropped) && (window.From ?? DateTimeOffset.MinValue) < dropped
					&& !actual.ContainsKey((expected.Name, index))
					&& (!tables.ContainsKey(expected.Name) || retired.Contains(expected.Name)))
				{
					continue;
				}

				if (!tables.ContainsKey(expected.Name) && !actual.ContainsKey((expected.Name, index)))
				{
					if (missing.Add(expected.Name))
					{
						findings.Add(Finding(LogVerificationOutcome.MonthMissing, window.Sequence, expected.Name));
					}

					continue;
				}

				if (!actual.Remove((expected.Name, index), out LogMonthDigest? digest) || digest.Rows < expected.Rows)
				{
					findings.Add(Finding(LogVerificationOutcome.RowsMissing, window.Sequence, expected.Name));
				}
				else if (digest.Rows > expected.Rows)
				{
					findings.Add(Finding(LogVerificationOutcome.RowsAdded, window.Sequence, expected.Name));
				}
				else if (digest.Hash != expected.Hash)
				{
					findings.Add(Finding(LogVerificationOutcome.RowsAltered, window.Sequence, expected.Name));
				}
			}
		}

		// What is left arrived, by its arrival time, in a window that was sealed without it.
		findings.AddRange(actual.Keys
			.OrderBy(static key => key.Window)
			.ThenBy(static key => key.Month, StringComparer.Ordinal)
			.Select(key => Finding(LogVerificationOutcome.RowsAdded, windows[key.Window].Sequence, key.Month)));

		await CheckDropsAsync(connection, chain, drops, findings, cancellationToken).ConfigureAwait(false);
	}

	private static async Task CheckDropsAsync(
		NpgsqlConnection connection,
		List<LogCheckpoint> chain,
		Dictionary<string, DateTimeOffset> drops,
		List<LogVerificationFinding> findings,
		CancellationToken cancellationToken)
	{
		foreach ((string month, _) in drops.OrderBy(static drop => drop.Key, StringComparer.Ordinal))
		{
			LogCheckpoint? record = chain.LastOrDefault(checkpoint => checkpoint.Kind == LogCheckpointKind.Retirement
				&& checkpoint.Partitions.Any(partition => partition.Name == month));
			bool covered = record?.Partitions[0] is { } partition && partition.Rows == partition.CoveredRows && partition.DifferingWindows.Count == 0;

			findings.Add(new LogVerificationFinding
			{
				Outcome = covered ? LogVerificationOutcome.Retired : LogVerificationOutcome.RetiredWithoutFullCoverage,
				Sequence = record?.Sequence,
				Partition = month,
				Exports = await ReadExportsAsync(connection, month, cancellationToken).ConfigureAwait(false),
			});
		}
	}

	// The newest drop of each month.
	private static async Task<Dictionary<string, DateTimeOffset>> ReadDropsAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new(
			"SELECT partition_name, max(created_at) FROM logging.fn_list_partition_history() WHERE action = 'Dropped' GROUP BY partition_name",
			connection);
		await using (command.ConfigureAwait(false))
		{
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				Dictionary<string, DateTimeOffset> drops = new(StringComparer.Ordinal);
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					drops.Add(reader.GetString(0), await reader.GetFieldValueAsync<DateTimeOffset>(1, cancellationToken).ConfigureAwait(false));
				}

				return drops;
			}
		}
	}

	private static async Task<IReadOnlyList<string>> ReadExportsAsync(NpgsqlConnection connection, string month, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new(
			"SELECT destination, received_from, received_to, entry_count FROM logging.exports "
			+ "WHERE received_from < @END AND received_to > @START ORDER BY received_from, destination",
			connection);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("START", LogMonthHasher.Start(month).UtcDateTime);
			_ = command.Parameters.AddWithValue("END", LogMonthHasher.Start(month).AddMonths(1).UtcDateTime);
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				List<string> exports = [];
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					exports.Add(string.Create(CultureInfo.InvariantCulture,
						$"{reader.GetString(0)}: {reader.GetDateTime(1):yyyy-MM-dd'T'HH:mm:ss'Z'} to {reader.GetDateTime(2):yyyy-MM-dd'T'HH:mm:ss'Z'}, {reader.GetInt32(3)} entries"));
				}

				return exports;
			}
		}
	}
}
