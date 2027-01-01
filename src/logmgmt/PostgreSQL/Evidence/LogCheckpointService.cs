// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Evidence;

/// <summary>Seals each window of arrival time once it is closed, into one signed chain, and publishes the checkpoints.</summary>
/// <remarks>
/// <para>Windows follow each other without a gap, empty ones too. The first one holds everything older than its end.</para>
/// <para>
/// Nothing is sealed while the arrival time index is not built, or while the newest published checkpoint is not the one in
/// the database. A checkpoint that could not be published is published by a later run.
/// </para>
/// </remarks>
internal sealed partial class LogCheckpointService(
	NpgsqlDataSource dataSource,
	ILogCheckpointSigner signer,
	ILogCheckpointPublisher? publisher,
	LogCheckpointOptions options,
	TimeProvider timeProvider,
	ILogger<LogCheckpointService> logger) : BackgroundService
{
	/// <summary>Does one run.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the number of checkpoints sealed; 0 also while another run is active.</returns>
	/// <exception cref="InvalidOperationException">Thrown when nothing may be sealed; the message says why.</exception>
	internal async Task<int> RunOnceAsync(CancellationToken cancellationToken = default)
	{
		NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			if (await ScalarAsync(connection, $"SELECT pg_catalog.pg_try_advisory_lock({LogCheckpointDatabase.LOCK_KEY})", cancellationToken).ConfigureAwait(false) is not true)
			{
				return 0;
			}

			try
			{
				return await SealAsync(connection, cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				if (connection.State == System.Data.ConnectionState.Open)
				{
					_ = await ScalarAsync(connection, $"SELECT pg_catalog.pg_advisory_unlock({LogCheckpointDatabase.LOCK_KEY})", CancellationToken.None).ConfigureAwait(false);
				}
			}
		}
	}

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A run that fails must not stop the host; the next one tries again.")]
	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		while (!stoppingToken.IsCancellationRequested)
		{
			try
			{
				_ = await RunOnceAsync(stoppingToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
			{
				LogRunFailed(logger, exception);
			}

			await Task.Delay(options.Interval, timeProvider, stoppingToken).ConfigureAwait(false);
		}
	}

	private async Task<int> SealAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
	{
		if (await ScalarAsync(connection, "SELECT indisvalid FROM pg_catalog.pg_index WHERE indexrelid = to_regclass('logging.idx_logging_logs_created_at')", cancellationToken).ConfigureAwait(false) is not true)
		{
			throw new InvalidOperationException("The arrival time index of logging.logs is not built, so nothing is sealed. Run goldbull-db index-logs.");
		}

		List<LogCheckpoint> chain = await LogCheckpointDatabase.ReadAsync(connection, cancellationToken: cancellationToken).ConfigureAwait(false);
		LogCheckpoint? published = await NewestPublishedAsync(cancellationToken).ConfigureAwait(false);
		if (published is not null)
		{
			LogCheckpoint? stored = chain.Find(checkpoint => checkpoint.Sequence == published.Sequence);
			if (stored is null || LogCheckpointCanonical.Hash(stored) != LogCheckpointCanonical.Hash(published))
			{
				throw new InvalidOperationException(
					$"Published checkpoint {published.Sequence} is not in the database as published, so nothing is sealed. Verify the logs.");
			}
		}

		DateTimeOffset? sealedTo = chain.FindLast(static checkpoint => checkpoint.Kind == LogCheckpointKind.Window)?.To;
		DateTimeOffset closed = timeProvider.GetUtcNow() - options.GracePeriod;
		int count = 0;
		while (true)
		{
			DateTimeOffset end = sealedTo is { } previous ? previous + options.WindowLength : Floor(closed);
			if (end > closed)
			{
				break;
			}

			chain.Add(await LogCheckpointDatabase.AppendAsync(
				connection,
				chain.Count == 0 ? null : chain[^1],
				await WindowAsync(connection, sealedTo, end, cancellationToken).ConfigureAwait(false),
				signer,
				cancellationToken).ConfigureAwait(false));
			sealedTo = end;
			count++;
		}

		await PublishAsync(chain, published?.Sequence ?? 0, cancellationToken).ConfigureAwait(false);

		return count;
	}

	private DateTimeOffset Floor(DateTimeOffset time)
	{
		long ticks = time.UtcTicks - DateTimeOffset.UnixEpoch.UtcTicks;

		return DateTimeOffset.UnixEpoch.AddTicks(ticks - (ticks % options.WindowLength.Ticks));
	}

	private static async Task<LogCheckpoint> WindowAsync(NpgsqlConnection connection, DateTimeOffset? from, DateTimeOffset to, CancellationToken cancellationToken)
	{
		// One snapshot, so that the months are read as they were at one moment.
		NpgsqlTransaction snapshot = await connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancellationToken).ConfigureAwait(false);
		await using (snapshot.ConfigureAwait(false))
		{
			List<LogMonthDigest> digests = await LogMonthHasher.HashAsync(connection, from, to, [], null, cancellationToken).ConfigureAwait(false);
			await snapshot.CommitAsync(cancellationToken).ConfigureAwait(false);

			return new LogCheckpoint
			{
				Sequence = 0,
				Kind = LogCheckpointKind.Window,
				From = from,
				To = to,
				Partitions = [.. digests.Select(static digest => new LogCheckpointPartition { Name = digest.Month, Rows = digest.Rows, Hash = digest.Hash })],
				FormatVersion = LogCheckpointCanonical.FORMAT_VERSION,
				KeyId = string.Empty,
				Signature = string.Empty,
			};
		}
	}

	private async Task<LogCheckpoint?> NewestPublishedAsync(CancellationToken cancellationToken)
		=> publisher is null ? null : (await publisher.ReadAsync(cancellationToken).ConfigureAwait(false)).MaxBy(static checkpoint => checkpoint.Sequence);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A publisher of the host can fail in any way; a later run publishes again.")]
	private async Task PublishAsync(List<LogCheckpoint> chain, long publishedTo, CancellationToken cancellationToken)
	{
		if (publisher is null)
		{
			return;
		}

		foreach (LogCheckpoint checkpoint in chain.Where(checkpoint => checkpoint.Sequence > publishedTo))
		{
			try
			{
				await publisher.PublishAsync(checkpoint, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
			{
				LogPublishFailed(logger, checkpoint.Sequence, exception);
				return;
			}
		}
	}

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every caller passes a constant statement.")]
	private static async Task<object?> ScalarAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new(sql, connection);
		await using (command.ConfigureAwait(false))
		{
			return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	[LocalizedLoggerMessage(LogLevel.Error, "A checkpoint run failed.")]
	private static partial void LogRunFailed(ILogger logger, Exception exception);

	[LocalizedLoggerMessage(LogLevel.Warning, "Checkpoint {Sequence} could not be published; a later run tries again.")]
	private static partial void LogPublishFailed(ILogger logger, long sequence, Exception exception);
}
