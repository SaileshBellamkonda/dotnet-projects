// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using LogEntryLevel = GoldBull.Core.Logging.LogEntryLevel;

namespace GoldBull.LogMgmt;

/// <summary>
/// gRPC service implementation for the Log API, handling structured log ingestion from remote clients.
/// </summary>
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
/// An entry dated outside the window of the partitions the log store holds (see <see cref="GrpcLogApiOptions"/>) is refused on its own: <see cref="Write"/> fails with
/// <see cref="StatusCode.InvalidArgument"/>, and <see cref="Stream"/> skips the entry and stores the others (see <see cref="Stream"/>).
/// </para>
/// <para>
/// A message, an exception or a property value longer than its bound is cut and ends with <c>…</c>; an entry with too many properties or a property key that is too long is refused (see <see cref="GrpcLogApiOptions"/>).
/// When an <see cref="ILogCallAuthorizer"/> runs through <see cref="LogCallAuthorizationInterceptor"/>, the service stores each entry under the application id of the caller and refuses an entry that names another with
/// <see cref="StatusCode.PermissionDenied"/>. A registered authorizer whose interceptor did not run leaves the call without an identity, and the service refuses it with <see cref="StatusCode.Unauthenticated"/>.
/// Without a registered authorizer the service trusts the application id of every entry and logs one warning.
/// </para>
/// <para>
/// The class is sealed: it is not designed for inheritance. A host maps it as it is and supplies the <see cref="ILogRepository"/>.
/// </para>
/// </remarks>
/// <seealso cref="ILogRepository"/>
public sealed partial class GrpcLogApi : Log.LogBase
{
	/// <summary>The maximum number of entries <see cref="Stream"/> buffers before it writes them to the repository.</summary>
	private const int StreamFlushSize = 500;

	/// <summary>The smallest <see cref="Timestamp.Seconds"/> value that is a valid protobuf timestamp (0001-01-01T00:00:00Z).</summary>
	private const long MinimumTimestampSeconds = -62135596800L;

	/// <summary>The largest <see cref="Timestamp.Seconds"/> value that is a valid protobuf timestamp (9999-12-31T23:59:59Z).</summary>
	private const long MaximumTimestampSeconds = 253402300799L;

	/// <summary>The largest <see cref="Timestamp.Nanos"/> value that is a valid protobuf timestamp.</summary>
	private const int MaximumTimestampNanos = 999_999_999;

	/// <summary>The name of the response trailer that carries the count of the entries <see cref="Stream"/> skipped.</summary>
	private const string RejectedEntriesTrailer = "x-logmgmt-rejected-entries";

	/// <summary>The name of the response trailer that carries the indexes of the first entries <see cref="Stream"/> skipped.</summary>
	private const string RejectedIndexesTrailer = "x-logmgmt-rejected-indexes";

	/// <summary>The most indexes of skipped entries the trailer lists.</summary>
	private const int MaximumReportedRejections = 20;

	/// <summary>The most characters the log store holds in a trace id.</summary>
	private const int MaximumTraceIdLength = 127;

	/// <summary>The most characters the log store holds in a span id.</summary>
	private const int MaximumSpanIdLength = 63;

	private readonly ILogRepository _logRepository;

	private readonly GrpcLogApiOptions _options;

	private readonly TimeProvider _timeProvider;

	private readonly ILogger<GrpcLogApi>? _logger;

	private readonly bool _requiresIdentity;

	/// <summary>
	/// Initializes a new instance of the <see cref="GrpcLogApi"/> class with the default <see cref="GrpcLogApiOptions"/> and the system clock.
	/// </summary>
	/// <param name="logRepository">The <see cref="ILogRepository"/> used to persist log entries. Must not be <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="logRepository"/> is <see langword="null"/>.</exception>
	public GrpcLogApi(ILogRepository logRepository)
		: this(logRepository, null)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="GrpcLogApi"/> class; the constructor that the activator of the gRPC host uses.
	/// </summary>
	/// <param name="logRepository">The <see cref="ILogRepository"/> used to persist log entries. Must not be <see langword="null"/>.</param>
	/// <param name="options">The bounds and the timestamp window, or <see langword="null"/> for the defaults of <see cref="GrpcLogApiOptions"/>.</param>
	/// <param name="timeProvider">The clock of the timestamp window, or <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
	/// <param name="logger">The logger of the warnings of the service, or <see langword="null"/> for none.</param>
	/// <param name="authorizer">The registered authorizer, or <see langword="null"/> when the host has none. With one, a call that carries no identity is refused.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="logRepository"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a bound of the options is zero or negative, or a month count is negative.</exception>
	[ActivatorUtilitiesConstructor]
	public GrpcLogApi(
		ILogRepository logRepository,
		IOptions<GrpcLogApiOptions>? options = null,
		TimeProvider? timeProvider = null,
		ILogger<GrpcLogApi>? logger = null,
		ILogCallAuthorizer? authorizer = null)
	{
		ArgumentNullException.ThrowIfNull(logRepository);

		_logRepository = logRepository;
		_options = options?.Value ?? new GrpcLogApiOptions();
		_options.Validate();
		_timeProvider = timeProvider ?? TimeProvider.System;
		_logger = logger;
		_requiresIdentity = authorizer is not null;
	}

	/// <summary>
	/// Accepts a single log entry from a gRPC client and persists it to the log store.
	/// </summary>
	/// <param name="request">The <see cref="Core.Logging.LogEntry"/> to write. Must not be <see langword="null"/>.</param>
	/// <param name="context">The <see cref="ServerCallContext"/> providing cancellation and request metadata. Must not be <see langword="null"/>.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns an <see cref="Empty"/> response upon successful write.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="RpcException">
	/// Thrown with <see cref="StatusCode.InvalidArgument"/> when a field of <paramref name="request"/> is missing or malformed, and with
	/// <see cref="StatusCode.Unauthenticated"/> when an authorizer is registered and the call carries no identity.
	/// </exception>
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

		return await MeasureAsync("write", () => WriteCoreAsync(request, context)).ConfigureAwait(false);
	}

	private async Task<Empty> WriteCoreAsync(Core.Logging.LogEntry request, ServerCallContext context)
	{
		LogCallIdentity? identity = IdentityOf(context);
		RequireIdentity(identity);

		if (request.Level == LogEntryLevel.None)
		{
			return new();
		}

		TimestampWindow window = WindowAt(_timeProvider.GetUtcNow());
		WarnWhenAnonymous(identity);
		if (!TryMapEntry(request, window, identity, out LogEntry? logEntry, out _, out _, out EntryFault fault, out string? error))
		{
			LogMgmtTelemetry.Rejected(1);
			throw Fail(fault, error);
		}

		await StoreAsync(() => _logRepository.WriteAsync(logEntry, context.CancellationToken), 1, context.CancellationToken).ConfigureAwait(false);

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
	/// entries received before it have been written by then; the malformed entry and everything after it are not. Thrown with
	/// <see cref="StatusCode.Unauthenticated"/>, before any entry is read, when an authorizer is registered and the call carries no identity.
	/// </exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="context"/> cancellation token.
	/// </para>
	/// <para>
	/// Entries with <c>Level == None</c> are discarded before buffering. At most 500 entries are held in memory at a time:
	/// each full chunk is written to the repository in order as soon as it fills, and a final partial chunk is written when
	/// the stream completes. An entry dated outside the timestamp window is skipped and the call still ends with OK: the response trailer
	/// <c>x-logmgmt-rejected-entries</c> carries the count of the skipped entries, <c>x-logmgmt-rejected-indexes</c> the zero-based positions of the first 20, and one warning is logged per call.
	/// Chunks already written survive a later fault or cancellation of the stream; the entries of the
	/// chunk still being filled at that moment do not.
	/// </para>
	/// </remarks>
	public override async Task<Empty> Stream(
		IAsyncStreamReader<Core.Logging.LogEntry> requestStream,
		ServerCallContext context)
	{
		ArgumentNullException.ThrowIfNull(requestStream);
		ArgumentNullException.ThrowIfNull(context);

		return await MeasureAsync("stream", () => StreamCoreAsync(requestStream, context)).ConfigureAwait(false);
	}

	private async Task<Empty> StreamCoreAsync(IAsyncStreamReader<Core.Logging.LogEntry> requestStream, ServerCallContext context)
	{
		TimestampWindow window = WindowAt(_timeProvider.GetUtcNow());
		LogCallIdentity? identity = IdentityOf(context);
		RequireIdentity(identity);
		WarnWhenAnonymous(identity);
		List<LogEntry> chunk = new(StreamFlushSize);
		int rejectedCount = 0;
		int truncatedCount = 0;
		List<int> rejectedIndexes = [];
		int position = 0;
		await foreach (Core.Logging.LogEntry request in requestStream.ReadAllAsync(context.CancellationToken).ConfigureAwait(false))
		{
			int entryIndex = position++;
			if (request.Level == LogEntryLevel.None)
			{
				continue;
			}

			if (!TryMapEntry(request, window, identity, out LogEntry? logEntry, out bool outsideWindow, out bool truncated, out EntryFault fault, out string? error))
			{
				LogMgmtTelemetry.Rejected(1);
				if (outsideWindow)
				{
					rejectedCount++;
					if (rejectedIndexes.Count < MaximumReportedRejections)
					{
						rejectedIndexes.Add(entryIndex);
					}

					continue;
				}

				await WriteChunkAsync(chunk, context.CancellationToken).ConfigureAwait(false);
				throw Fail(fault, $"Log entry at index {entryIndex}: {error}");
			}

			if (truncated)
			{
				truncatedCount++;
			}

			chunk.Add(logEntry);
			if (chunk.Count >= StreamFlushSize)
			{
				await WriteChunkAsync(chunk, context.CancellationToken).ConfigureAwait(false);
				chunk = new(StreamFlushSize);
			}
		}

		await WriteChunkAsync(chunk, context.CancellationToken).ConfigureAwait(false);

		if (rejectedCount > 0)
		{
			context.ResponseTrailers.Add(RejectedEntriesTrailer, rejectedCount.ToString(CultureInfo.InvariantCulture));
			context.ResponseTrailers.Add(RejectedIndexesTrailer, string.Join(',', rejectedIndexes));
		}

		if (_logger is not null && (rejectedCount > 0 || truncatedCount > 0))
		{
			LogAdjustedEntries(_logger, rejectedCount, truncatedCount, window.Describe(), string.Join(',', rejectedIndexes));
		}

		return new();
	}

	/// <summary>Logs that the service refused a call that the registered authorizer never saw.</summary>
	/// <param name="logger">The logger.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The gRPC log service refused a call that carries no identity although an ILogCallAuthorizer is registered. Add LogCallAuthorizationInterceptor to the gRPC pipeline.")]
	private static partial void LogUnauthorizedCall(ILogger logger);

	/// <summary>
	/// Refuses a call without an identity when the host registered an authorizer.
	/// </summary>
	/// <param name="identity">The identity of the caller, or <see langword="null"/>.</param>
	/// <exception cref="RpcException">Thrown with <see cref="StatusCode.Unauthenticated"/> when an authorizer is registered and <paramref name="identity"/> is <see langword="null"/>.</exception>
	private void RequireIdentity(LogCallIdentity? identity)
	{
		if (identity is not null || !_requiresIdentity)
		{
			return;
		}

		if (_logger is not null && _options.TryMarkAnonymousWarningLogged())
		{
			LogUnauthorizedCall(_logger);
		}

		throw new RpcException(new Status(StatusCode.Unauthenticated, "The call was not authorized."));
	}

	/// <summary>Logs that the service serves a call that carries no identity.</summary>
	/// <param name="logger">The logger.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The gRPC log service served a call that carries no identity: no authorization configured. Add LogCallAuthorizationInterceptor, or set GrpcLogApiOptions.AllowAnonymous for a trusted network.")]
	private static partial void LogAnonymousCall(ILogger logger);

	/// <summary>
	/// Logs a warning the first time a call carries no identity, unless the options allow anonymous calls or there is no logger.
	/// </summary>
	/// <param name="identity">The identity of the caller, or <see langword="null"/>.</param>
	private void WarnWhenAnonymous(LogCallIdentity? identity)
	{
		if (identity is null && _logger is not null && !_options.AllowAnonymous && _options.TryMarkAnonymousWarningLogged())
		{
			LogAnonymousCall(_logger);
		}
	}

	/// <summary>Logs, once per stream, the entries that the stream skipped or cut.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="rejectedCount">The number of skipped entries.</param>
	/// <param name="truncatedCount">The number of entries stored with a cut text.</param>
	/// <param name="window">The description of the accepted window.</param>
	/// <param name="indexes">The positions of the first skipped entries.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The log stream skipped {RejectedCount} entries dated outside the accepted window ({Window}) and truncated {TruncatedCount} entries that exceeded a length bound. First skipped entry indexes: {Indexes}.")]
	private static partial void LogAdjustedEntries(ILogger logger, int rejectedCount, int truncatedCount, string window, string indexes);

	/// <summary>
	/// Builds the <see cref="RpcException"/> that reports a malformed request as a client error.
	/// </summary>
	/// <param name="detail">The message naming the offending field and what is wrong with it.</param>
	/// <returns>An <see cref="RpcException"/> with <see cref="StatusCode.InvalidArgument"/>.</returns>
	private static RpcException InvalidArgument(string detail) => new(new Status(StatusCode.InvalidArgument, detail));

	/// <summary>
	/// Builds the <see cref="RpcException"/> for a refused entry.
	/// </summary>
	/// <param name="fault">What is wrong with the entry.</param>
	/// <param name="detail">The message naming the offending field.</param>
	/// <returns>An <see cref="RpcException"/> with <see cref="StatusCode.PermissionDenied"/> for a foreign application id, otherwise <see cref="StatusCode.InvalidArgument"/>.</returns>
	private static RpcException Fail(EntryFault fault, string detail) =>
		fault == EntryFault.ForeignApplication ? new(new Status(StatusCode.PermissionDenied, detail)) : InvalidArgument(detail);

	/// <summary>
	/// Reads the identity that <see cref="LogCallAuthorizationInterceptor"/> stored for the call.
	/// </summary>
	/// <param name="context">The context of the call.</param>
	/// <returns>The identity, or <see langword="null"/> when no interceptor authorized the call.</returns>
	private static LogCallIdentity? IdentityOf(ServerCallContext context) =>
		context.UserState.TryGetValue(LogCallIdentity.UserStateKey, out object? value) ? value as LogCallIdentity : null;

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

		await StoreAsync(() => _logRepository.WriteAsync(chunk, cancellationToken), chunk.Count, cancellationToken).ConfigureAwait(false);
	}

	private static async Task StoreAsync(Func<Task> write, int count, CancellationToken cancellationToken)
	{
		try
		{
			await write().ConfigureAwait(false);
		}
		catch when (!cancellationToken.IsCancellationRequested)
		{
			LogMgmtTelemetry.FailedStorage(count);
			throw;
		}

		LogMgmtTelemetry.Accepted(count);
	}

	private static async Task<Empty> MeasureAsync(string rpc, Func<Task<Empty>> call)
	{
		using Activity? activity = LogMgmtTelemetry.Source.StartActivity("logmgmt.ingest." + rpc, ActivityKind.Internal);
		long started = Stopwatch.GetTimestamp();
		bool completed = false;

		try
		{
			Empty response = await call().ConfigureAwait(false);
			completed = true;

			return response;
		}
		finally
		{
			if (!completed)
			{
				activity?.SetStatus(ActivityStatusCode.Error);
			}

			LogMgmtTelemetry.Request(rpc, Stopwatch.GetElapsedTime(started));
		}
	}

	/// <summary>
	/// Validates a wire-format entry and maps it to the <see cref="LogEntry"/> the repository persists.
	/// </summary>
	/// <param name="request">The wire-format entry, whose level is not <c>None</c>.</param>
	/// <param name="window">The window of timestamps the store holds partitions for.</param>
	/// <param name="identity">The identity of the caller, or <see langword="null"/> when no authorizer ran.</param>
	/// <param name="logEntry">The mapped entry when the method returns <see langword="true"/>.</param>
	/// <param name="outsideWindow"><see langword="true"/> when the entry was refused only because its timestamp is outside <paramref name="window"/>.</param>
	/// <param name="truncated"><see langword="true"/> when a text of the entry was cut at its bound.</param>
	/// <param name="fault">What is wrong with the entry when the method returns <see langword="false"/>.</param>
	/// <param name="error">The message naming the offending field when the method returns <see langword="false"/>.</param>
	/// <returns><see langword="true"/> when <paramref name="request"/> is valid; otherwise <see langword="false"/>.</returns>
	private bool TryMapEntry(
		Core.Logging.LogEntry request,
		TimestampWindow window,
		LogCallIdentity? identity,
		[NotNullWhen(true)] out LogEntry? logEntry,
		out bool outsideWindow,
		out bool truncated,
		out EntryFault fault,
		[NotNullWhen(false)] out string? error)
	{
		logEntry = null;
		outsideWindow = false;
		truncated = false;
		fault = EntryFault.Invalid;

		Guid applicationId;
		if (identity is not null && (string.IsNullOrEmpty(request.ApplicationId) || (Guid.TryParse(request.ApplicationId, out Guid claimed) && claimed == Guid.Empty)))
		{
			applicationId = identity.ApplicationId;
		}
		else if (!Guid.TryParse(request.ApplicationId, out applicationId) || applicationId == Guid.Empty)
		{
			error = "ApplicationId must be a non-empty GUID other than the zero GUID.";
			return false;
		}
		else if (identity is not null && applicationId != identity.ApplicationId)
		{
			fault = EntryFault.ForeignApplication;
			error = "ApplicationId is not the application the caller is authorized to write for.";
			return false;
		}

		if (request.Timestamp is null
			|| request.Timestamp.Seconds is < MinimumTimestampSeconds or > MaximumTimestampSeconds
			|| request.Timestamp.Nanos is < 0 or > MaximumTimestampNanos)
		{
			error = "Timestamp must be present and a valid point in time.";
			return false;
		}

		DateTimeOffset timestamp = request.Timestamp.ToDateTimeOffset();
		if (!window.Contains(timestamp))
		{
			outsideWindow = true;
			error = $"Timestamp must be {window.Describe()}.";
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

		if (request.Properties.Count > _options.MaximumPropertyCount)
		{
			error = $"Properties must not hold more than {_options.MaximumPropertyCount} entries.";
			return false;
		}

		foreach (string key in request.Properties.Keys)
		{
			if (key.Length > _options.MaximumPropertyKeyLength)
			{
				error = $"Properties: a key must not be longer than {_options.MaximumPropertyKeyLength} characters.";
				return false;
			}
		}

		bool cut = false;
		logEntry = new()
		{
			ApplicationId = applicationId,
			Timestamp = timestamp,
			Level = level,
			TraceId = request.TraceId,
			SpanId = request.SpanId,
			Message = Truncate(request.Message, _options.MaximumMessageLength, ref cut),
			Exception = Truncate(request.Exception, _options.MaximumExceptionLength, ref cut)
		};
		foreach ((string key, string value) in request.Properties)
		{
			logEntry.Properties[key] = Truncate(value, _options.MaximumPropertyValueLength, ref cut);
		}

		truncated = cut;
		error = null;
		return true;
	}

	/// <summary>
	/// Cuts a text at its bound, ending it with the single character <c>…</c>, without splitting a surrogate pair.
	/// </summary>
	/// <param name="value">The text, or <see langword="null"/>.</param>
	/// <param name="maximum">The most characters the stored text may have.</param>
	/// <param name="cut">Set to <see langword="true"/> when the text was cut; left as it is otherwise.</param>
	/// <returns><paramref name="value"/> when it is within the bound; otherwise the first characters of it and <c>…</c>, never longer than <paramref name="maximum"/>.</returns>
	[return: NotNullIfNotNull(nameof(value))]
	private static string? Truncate(string? value, int maximum, ref bool cut)
	{
		if (value is null || value.Length <= maximum)
		{
			return value;
		}

		int length = maximum - 1;
		if (length > 0 && char.IsHighSurrogate(value[length - 1]))
		{
			length--;
		}

		cut = true;
		return string.Concat(value.AsSpan(0, length), "\u2026");
	}

	/// <summary>
	/// Computes the window of timestamps the store holds partitions for, once per call.
	/// </summary>
	/// <param name="now">The current UTC time.</param>
	/// <returns>The window: from the first instant of the month <see cref="GrpcLogApiOptions.TimestampMonthsBack"/> before the current month up to, not including, the first instant of the month after the one <see cref="GrpcLogApiOptions.TimestampMonthsAhead"/> months ahead; a side is open when its month count is <see langword="null"/>.</returns>
	private TimestampWindow WindowAt(DateTimeOffset now)
	{
		DateTimeOffset currentMonth = new(now.UtcDateTime.Year, now.UtcDateTime.Month, 1, 0, 0, 0, TimeSpan.Zero);
		DateTimeOffset? start = _options.TimestampMonthsBack is { } back ? currentMonth.AddMonths(-back) : null;
		DateTimeOffset? endExclusive = _options.TimestampMonthsAhead is { } ahead ? currentMonth.AddMonths(ahead + 1) : null;
		return new TimestampWindow(start, endExclusive);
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

	/// <summary>
	/// What is wrong with an entry that was refused.
	/// </summary>
	private enum EntryFault
	{
		/// <summary>A field is missing or malformed.</summary>
		Invalid,

		/// <summary>The application id is not the one the caller is authorized to write for.</summary>
		ForeignApplication
	}

	/// <summary>
	/// The range of timestamps that the log store holds partitions for.
	/// </summary>
	/// <param name="Start">The first accepted instant, or <see langword="null"/> when there is no lower bound.</param>
	/// <param name="EndExclusive">The first instant that is no longer accepted, or <see langword="null"/> when there is no upper bound.</param>
	private readonly record struct TimestampWindow(DateTimeOffset? Start, DateTimeOffset? EndExclusive)
	{
		/// <summary>Determines whether a timestamp is inside the window.</summary>
		/// <param name="timestamp">The timestamp.</param>
		/// <returns><see langword="true"/> when the timestamp is not before <see cref="Start"/> and before <see cref="EndExclusive"/>.</returns>
		public bool Contains(DateTimeOffset timestamp) => (Start is not { } start || timestamp >= start) && (EndExclusive is not { } end || timestamp < end);

		/// <summary>Describes the window for a message.</summary>
		/// <returns>The text of the window, with UTC instants.</returns>
		public string Describe() => (Start, EndExclusive) switch
		{
			({ } start, { } end) => $"from {Format(start)} up to but not including {Format(end)}",
			({ } start, null) => $"not before {Format(start)}",
			(null, { } end) => $"before {Format(end)}",
			_ => "any time"
		};

		private static string Format(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
	}
}
