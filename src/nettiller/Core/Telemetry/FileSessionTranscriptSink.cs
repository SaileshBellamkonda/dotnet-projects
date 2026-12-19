// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// An <see cref="ISessionTranscriptSink"/> that writes each session to newline-delimited JSON files in one directory, bounded in size, confined to that directory, and safe to use from many threads.
/// </summary>
/// <remarks>
/// <para>
/// <b>Format and names.</b> A session writes <c>{start}-{sessionId}-{n}.ndjson</c> where <c>start</c> is the UTC time of the first write (<c>yyyyMMddTHHmmssZ</c>), <c>sessionId</c> is the GUID of the session without
/// dashes and <c>n</c> is the one-based number of the file. No host, device name or user is part of a name or of the content except what the scrubbed text of the session itself holds; the header names the device
/// type only. The file starts with a header line and holds one JSON event per line, see <see cref="TranscriptEntry"/> for what an event holds, and <see cref="TranscriptReader"/> reads the files back. The file is created only when the first entry arrives, so a connection that
/// fails before anything is read leaves no file, and it is created exclusively (an existing file or link is never opened) and, on Unix, readable by its owner only.
/// </para>
/// <para>
/// <b>Bounds.</b> One file is at most <see cref="SessionTranscriptFileOptions.MaxFileBytes"/> bytes and one session writes at most <see cref="SessionTranscriptFileOptions.MaxFilesPerSession"/> files; the transcript then
/// ends with <c>{"end":"size-limit"}</c> and later entries are dropped (one Information line reports it). An entry longer than <see cref="SessionTranscriptFileOptions.MaxEntryChars"/> characters is cut and records its
/// original length, and an entry that declares an original length (<see cref="TranscriptEntry.OriginalLength"/>) is
/// written with it. Every path is resolved through the same confinement as the local files of a file transfer, so a
/// file cannot be created outside the directory, whatever links lie in the way.
/// </para>
/// <para>
/// <b>Failure isolation.</b> The sink does not throw for a failure of its store. A failure to create the directory or a file, to write, or to close disables the transcript of that session: one Warning with the
/// exception type (never its text) is logged, and every later entry is dropped without a cost. The session notices after the entry that failed and ends once with a <see cref="NetTillerException"/> of fixed text,
/// because a transcript is a record and a session does not go on without it. The text is written as it is given: scrubbing is the job of the session, which owns the secrets.
/// </para>
/// <para>
/// <b>A default group.</b> The sink that writes <see cref="NetTillerOptions.SessionLogDirectory"/> is this class, made by the client from the options of its credential domain. <c>AddNetTiller</c> puts the sink in force for each domain
/// (<see cref="TelemetryBuilderExtensions.AddFileTranscriptSink"/>), and <see cref="TelemetryBuilderExtensions.RemoveFileTranscriptSink"/> or <c>RemoveDefaults</c> takes it away. A sink that a package creates itself for another directory is a
/// different sink and is not affected.
/// </para>
/// </remarks>
public sealed class FileSessionTranscriptSink : ISessionTranscriptSink
{
	private const int MIN_FILE_BYTES = 4096;

	private const int MAX_FILE_BYTES = 1024 * 1024 * 1024;

	private const int MAX_FILES = 64;

	private const int MIN_ENTRY_CHARS = 16;

	private const int MAX_ENTRY_CHARS = 1024 * 1024;

	private readonly SessionTranscriptFileOptions _options;

	private readonly TimeProvider _timeProvider;

	private readonly ILogger? _logger;

	private readonly int _entryCharLimit;

	private readonly int _typedEntryCharLimit;

	/// <summary>Initializes a new instance of the <see cref="FileSessionTranscriptSink"/> class.</summary>
	/// <param name="options">Where transcripts go and how large they can grow.</param>
	/// <param name="timeProvider">The clock of the file names, or <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
	/// <param name="logger">The logger that reports a transcript that had to be disabled, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The directory is not an absolute path.</exception>
	/// <exception cref="ArgumentOutOfRangeException">A size limit is outside its range (see <see cref="SessionTranscriptFileOptions"/>).</exception>
	public FileSessionTranscriptSink(SessionTranscriptFileOptions options, TimeProvider? timeProvider = null, ILogger? logger = null)
	{
		ArgumentNullException.ThrowIfNull(options);

		if (string.IsNullOrWhiteSpace(options.Directory) || options.Directory.Contains('\0', StringComparison.Ordinal) || !Path.IsPathFullyQualified(options.Directory))
		{
			throw new ArgumentException("The transcript directory must be an absolute path.", nameof(options));
		}

		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxFileBytes, MIN_FILE_BYTES, nameof(options));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.MaxFileBytes, MAX_FILE_BYTES, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxFilesPerSession, 1, nameof(options));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.MaxFilesPerSession, MAX_FILES, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxEntryChars, MIN_ENTRY_CHARS, nameof(options));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.MaxEntryChars, MAX_ENTRY_CHARS, nameof(options));

		_options = options;
		_timeProvider = timeProvider ?? TimeProvider.System;
		_logger = logger;
		_entryCharLimit = EntryCharLimit(options, TranscriptNdjson.ENTRY_OVERHEAD);
		_typedEntryCharLimit = EntryCharLimit(options, TranscriptNdjson.TYPED_ENTRY_OVERHEAD);
	}

	// An entry that is cut to this many characters fits an empty file, whatever the characters are.
	private static int EntryCharLimit(SessionTranscriptFileOptions options, int entryOverhead) => Math.Min(
		options.MaxEntryChars,
		(options.MaxFileBytes - TranscriptNdjson.END_MARKER_RESERVE - TranscriptNdjson.HEADER_ALLOWANCE - entryOverhead) / TranscriptNdjson.MAX_BYTES_PER_CHAR);

	/// <inheritdoc/>
	/// <remarks>Nothing is created yet: the directory and the first file are created when the first entry is appended.</remarks>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the transcript and disposes it when the session ends.")]
	public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);

		return ValueTask.FromResult<ISessionTranscript>(new FileSessionTranscript(session, _options, session.Kind == TranscriptKind.Rpc ? _typedEntryCharLimit : _entryCharLimit, _timeProvider, _logger));
	}
}
