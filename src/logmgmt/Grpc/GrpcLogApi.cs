// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using LogEntryLevel = GoldBull.Core.Logging.LogEntryLevel;

namespace GoldBull.LogMgmt;

/// <summary>
/// gRPC service implementation for the Log API, handling structured log ingestion from remote clients.
/// </summary>
/// <param name="logRepository">The <see cref="ILogRepository"/> used to persist log entries. Must not be <see langword="null"/>.</param>
/// <remarks>
/// <para>
/// Implements the <c>Log.LogBase</c> gRPC service contract and supports two write modes:
/// single-entry writes via <see cref="Write"/> and streaming batch writes via <see cref="Stream"/>.
/// Log entries at level <c>None</c> are silently discarded.
/// </para>
/// <para>
/// Every other entry is validated against the constraints the log store enforces (a non-empty application id that is not
/// the zero GUID, a representable timestamp, a non-empty message, a defined severity level, and a trace id and span id that fit
/// their columns). A malformed entry is a
/// client error and is rejected with <see cref="StatusCode.InvalidArgument"/> naming the offending field, instead of
/// reaching the store where it would abort an entire batch.
/// </para>
/// <para>
/// The class is sealed: it is not designed for inheritance. A host maps it as it is and supplies the <see cref="ILogRepository"/>.
/// </para>
/// </remarks>
/// <seealso cref="ILogRepository"/>
public sealed class GrpcLogApi(ILogRepository logRepository) : Log.LogBase
{
	/// <summary>The maximum number of entries <see cref="Stream"/> buffers before it writes them to the repository.</summary>
	private const int StreamFlushSize = 500;

	/// <summary>The smallest <see cref="Timestamp.Seconds"/> value that is a valid protobuf timestamp (0001-01-01T00:00:00Z).</summary>
	private const long MinimumTimestampSeconds = -62135596800L;

	/// <summary>The largest <see cref="Timestamp.Seconds"/> value that is a valid protobuf timestamp (9999-12-31T23:59:59Z).</summary>
	private const long MaximumTimestampSeconds = 253402300799L;

	/// <summary>The largest <see cref="Timestamp.Nanos"/> value that is a valid protobuf timestamp.</summary>
	private const int MaximumTimestampNanos = 999_999_999;

	/// <summary>The most characters the log store holds in a trace id.</summary>
	private const int MaximumTraceIdLength = 127;

	/// <summary>The most characters the log store holds in a span id.</summary>
	private const int MaximumSpanIdLength = 63;

	/// <summary>
	/// Accepts a single log entry from a gRPC client and persists it to the log store.
	/// </summary>
	/// <param name="request">The <see cref="Core.Logging.LogEntry"/> to write. Must not be <see langword="null"/>.</param>
	/// <param name="context">The <see cref="ServerCallContext"/> providing cancellation and request metadata. Must not be <see langword="null"/>.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns an <see cref="Empty"/> response upon successful write.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="RpcException">Thrown with <see cref="StatusCode.InvalidArgument"/> when a field of <paramref name="request"/> is missing or malformed.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="context"/> cancellation token.
	/// </para>
	/// <para>
	/// Entries with <c>Level == None</c> are silently ignored and an empty response is returned immediately.
	/// </para>
	/// </remarks>
	public override async Task<Empty> Write(
		Core.Logging.LogEntry request,
		ServerCallContext context)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(context);

		if (request.Level == LogEntryLevel.None)
		{
			return new();
		}

		if (!TryMapEntry(request, out LogEntry? logEntry, out string? error))
		{
			throw InvalidArgument(error);
		}

		await logRepository.WriteAsync(
			logEntry,
			context.CancellationToken).ConfigureAwait(false);

		return new();
	}

	/// <summary>
	/// Accepts a stream of log entries from a gRPC client and persists them to the log store in bounded chunks.
	/// </summary>
	/// <param name="requestStream">The async stream of <see cref="Core.Logging.LogEntry"/> messages from the client. Must not be <see langword="null"/>.</param>
	/// <param name="context">The <see cref="ServerCallContext"/> providing cancellation and request metadata. Must not be <see langword="null"/>.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns an <see cref="Empty"/> response once all streamed entries have been written.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="requestStream"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="RpcException">
	/// Thrown with <see cref="StatusCode.InvalidArgument"/> when a streamed entry has a missing or malformed field. The valid
	/// entries received before it have been written by then; the malformed entry and everything after it are not.
	/// </exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="context"/> cancellation token.
	/// </para>
	/// <para>
	/// Entries with <c>Level == None</c> are discarded before buffering. At most 500 entries are held in memory at a time:
	/// each full chunk is written to the repository in order as soon as it fills, and a final partial chunk is written when
	/// the stream completes. Chunks already written survive a later fault or cancellation of the stream; the entries of the
	/// chunk still being filled at that moment do not.
	/// </para>
	/// </remarks>
	public override async Task<Empty> Stream(
		IAsyncStreamReader<Core.Logging.LogEntry> requestStream,
		ServerCallContext context)
	{
		ArgumentNullException.ThrowIfNull(requestStream);
		ArgumentNullException.ThrowIfNull(context);

		List<LogEntry> chunk = new(StreamFlushSize);
		int position = 0;
		await foreach (Core.Logging.LogEntry request in requestStream.ReadAllAsync(context.CancellationToken).ConfigureAwait(false))
		{
			int entryIndex = position++;
			if (request.Level == LogEntryLevel.None)
			{
				continue;
			}

			if (!TryMapEntry(request, out LogEntry? logEntry, out string? error))
			{
				await WriteChunkAsync(chunk, context.CancellationToken).ConfigureAwait(false);
				throw InvalidArgument($"Log entry at index {entryIndex}: {error}");
			}

			chunk.Add(logEntry);
			if (chunk.Count >= StreamFlushSize)
			{
				await WriteChunkAsync(chunk, context.CancellationToken).ConfigureAwait(false);
				chunk = new(StreamFlushSize);
			}
		}

		await WriteChunkAsync(chunk, context.CancellationToken).ConfigureAwait(false);

		return new();
	}

	/// <summary>
	/// Builds the <see cref="RpcException"/> that reports a malformed request as a client error.
	/// </summary>
	/// <param name="detail">The message naming the offending field and what is wrong with it.</param>
	/// <returns>An <see cref="RpcException"/> with <see cref="StatusCode.InvalidArgument"/>.</returns>
	private static RpcException InvalidArgument(string detail) => new(new Status(StatusCode.InvalidArgument, detail));

	/// <summary>
	/// Writes <paramref name="chunk"/> to the repository when it holds any entry.
	/// </summary>
	/// <param name="chunk">The buffered entries to write.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous write operation.</returns>
	/// <remarks>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </remarks>
	private async Task WriteChunkAsync(List<LogEntry> chunk, CancellationToken cancellationToken)
	{
		if (chunk.Count == 0)
		{
			return;
		}

		await logRepository.WriteAsync(chunk, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Validates a wire-format entry and maps it to the <see cref="LogEntry"/> the repository persists.
	/// </summary>
	/// <param name="request">The wire-format entry, whose level is not <c>None</c>.</param>
	/// <param name="logEntry">The mapped entry when the method returns <see langword="true"/>.</param>
	/// <param name="error">The message naming the offending field when the method returns <see langword="false"/>.</param>
	/// <returns><see langword="true"/> when <paramref name="request"/> is valid; otherwise <see langword="false"/>.</returns>
	private static bool TryMapEntry(
		Core.Logging.LogEntry request,
		[NotNullWhen(true)] out LogEntry? logEntry,
		[NotNullWhen(false)] out string? error)
	{
		logEntry = null;

		if (!Guid.TryParse(request.ApplicationId, out Guid applicationId) || applicationId == Guid.Empty)
		{
			error = "ApplicationId must be a non-empty GUID other than the zero GUID.";
			return false;
		}

		if (request.Timestamp is null
			|| request.Timestamp.Seconds is < MinimumTimestampSeconds or > MaximumTimestampSeconds
			|| request.Timestamp.Nanos is < 0 or > MaximumTimestampNanos)
		{
			error = "Timestamp must be present and a valid point in time.";
			return false;
		}

		if (string.IsNullOrEmpty(request.Message))
		{
			error = "Message must not be empty.";
			return false;
		}

		string? level = ToStoreLevel(request.Level);
		if (level is null)
		{
			error = $"Level {(int)request.Level} is not a supported severity level.";
			return false;
		}

		if (IsLongerThan(request.TraceId, MaximumTraceIdLength))
		{
			error = $"TraceId must not be longer than {MaximumTraceIdLength} characters.";
			return false;
		}

		if (IsLongerThan(request.SpanId, MaximumSpanIdLength))
		{
			error = $"SpanId must not be longer than {MaximumSpanIdLength} characters.";
			return false;
		}

		logEntry = new()
		{
			ApplicationId = applicationId,
			Timestamp = request.Timestamp.ToDateTimeOffset(),
			Level = level,
			TraceId = request.TraceId,
			SpanId = request.SpanId,
			Message = request.Message,
			Exception = request.Exception
		};
		foreach ((string key, string value) in request.Properties)
		{
			logEntry.Properties[key] = value;
		}

		error = null;
		return true;
	}

	/// <summary>
	/// Determines whether a value is longer than its column allows, counting as the store does: by character, so a surrogate pair is one.
	/// </summary>
	/// <param name="value">The value to measure, or <see langword="null"/> when the entry has none.</param>
	/// <param name="maximum">The most characters the column holds.</param>
	/// <returns><see langword="true"/> when <paramref name="value"/> has more than <paramref name="maximum"/> characters.</returns>
	private static bool IsLongerThan(string? value, int maximum) =>
		value is not null && value.Length > maximum && value.EnumerateRunes().Count() > maximum;

	/// <summary>
	/// Maps a wire severity level to the level name the log store accepts.
	/// </summary>
	/// <param name="level">The wire severity level.</param>
	/// <returns>The store level name, or <see langword="null"/> when <paramref name="level"/> is <c>None</c> or not a defined value.</returns>
	private static string? ToStoreLevel(LogEntryLevel level) => level switch
	{
		LogEntryLevel.Trace => "Trace",
		LogEntryLevel.Debug => "Debug",
		LogEntryLevel.Information => "Information",
		LogEntryLevel.Warning => "Warning",
		LogEntryLevel.Error => "Error",
		LogEntryLevel.Critical => "Critical",
		_ => null
	};
}
