// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Evidence;

/// <summary>What the checkpoints cover of one month.</summary>
internal sealed record LogMonthCoverage(string Month, long Rows, long CoveredRows, IReadOnlyList<long> DifferingWindows)
{
	/// <summary>Gets whether every row is covered and no window differs.</summary>
	/// <value><see langword="true"/> when nothing of the month is left unproven.</value>
	internal bool IsFull => Rows == CoveredRows && DifferingWindows.Count == 0;
}

/// <summary>Records in the chain what was covered of a month that retention removes.</summary>
internal sealed class LogRetirementRecorder(ILogCheckpointSigner signer, TimeProvider timeProvider)
{
	/// <summary>Compares a month with its checkpoints.</summary>
	/// <param name="connection">The connection of retention, under its lock, so the month is not removed meanwhile.</param>
	/// <param name="month">The table name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the coverage.</returns>
	internal static async Task<LogMonthCoverage> CheckAsync(NpgsqlConnection connection, string month, CancellationToken cancellationToken)
	{
		List<LogCheckpoint> windows =
		[
			.. (await LogCheckpointDatabase.ReadAsync(connection, cancellationToken: cancellationToken).ConfigureAwait(false))
				.Where(static checkpoint => checkpoint.Kind == LogCheckpointKind.Window),
		];
		List<LogMonthDigest> digests = await LogMonthHasher
			.HashAsync(connection, null, null, [.. windows.Select(static window => window.To)], month, cancellationToken)
			.ConfigureAwait(false);

		long rows = digests.Sum(static digest => digest.Rows);
		long covered = 0;
		List<long> differing = [];
		for (int index = 0; index < windows.Count; index++)
		{
			LogCheckpointPartition? expected = windows[index].Partitions.FirstOrDefault(partition => partition.Name == month);
			LogMonthDigest? actual = digests.Find(digest => digest.Window == index);
			if (expected is null && actual is null)
			{
				continue;
			}

			if (expected is not null && actual is not null && expected.Rows == actual.Rows && expected.Hash == actual.Hash)
			{
				covered += actual.Rows;
			}
			else
			{
				differing.Add(windows[index].Sequence);
			}
		}

		return new LogMonthCoverage(month, rows, covered, differing);
	}

	/// <summary>Counts the rows of a month table that is detached.</summary>
	/// <param name="connection">The connection of retention.</param>
	/// <param name="month">The table name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the count.</returns>
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The name is a month table of retention.")]
	internal static async Task<long> CountAsync(NpgsqlConnection connection, string month, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new($"SELECT count(*) FROM logging.{month}", connection);
		await using (command.ConfigureAwait(false))
		{
			command.CommandTimeout = 0;
			return (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
		}
	}

	/// <summary>Appends the signed retirement record of a month.</summary>
	/// <param name="connection">The connection of retention, outside a transaction.</param>
	/// <param name="coverage">The coverage to record.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the record is stored.</returns>
	internal async Task RecordAsync(NpgsqlConnection connection, LogMonthCoverage coverage, CancellationToken cancellationToken)
	{
		NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
		await using (transaction.ConfigureAwait(false))
		{
			NpgsqlCommand chainLock = new($"SELECT pg_catalog.pg_advisory_xact_lock({LogCheckpointDatabase.LOCK_KEY})", connection, transaction);
			await using (chainLock.ConfigureAwait(false))
			{
				_ = await chainLock.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			}

			List<LogCheckpoint> chain = await LogCheckpointDatabase.ReadAsync(connection, cancellationToken: cancellationToken).ConfigureAwait(false);
			_ = await LogCheckpointDatabase.AppendAsync(
				connection,
				chain.Count == 0 ? null : chain[^1],
				new LogCheckpoint
				{
					Sequence = 0,
					Kind = LogCheckpointKind.Retirement,
					To = DateTimeOffset.UnixEpoch.AddTicks((timeProvider.GetUtcNow() - DateTimeOffset.UnixEpoch).Ticks / TimeSpan.TicksPerMicrosecond * TimeSpan.TicksPerMicrosecond),
					Partitions =
					[
						new LogCheckpointPartition
						{
							Name = coverage.Month,
							Rows = coverage.Rows,
							CoveredRows = coverage.CoveredRows,
							DifferingWindows = coverage.DifferingWindows,
						},
					],
					FormatVersion = LogCheckpointCanonical.FORMAT_VERSION,
					KeyId = string.Empty,
					Signature = string.Empty,
				},
				signer,
				cancellationToken).ConfigureAwait(false);
			await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
		}
	}
}
