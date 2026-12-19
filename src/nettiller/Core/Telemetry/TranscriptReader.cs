// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Reads the transcripts that <see cref="FileSessionTranscriptSink"/> writes: one reader, one entry model (<see cref="TranscriptEntry"/>) for what a sink is given and what a transcript gives back.
/// </summary>
/// <remarks>
/// <para>
/// <b>Format.</b> The reader accepts versions 1 (<see cref="SCHEMA"/>) and 2 of the transcript format (the second is experimental and is for sessions of typed messages): a header line, one event line per entry, and for a
/// transcript that reached its size limit the end marker as the last line. The format is closed: a field, a value or a schema it does not define is refused, because a change to the format is a new version. Both line feed and carriage return plus line feed end a line, so a transcript
/// that a checkout converted to the line ends of the platform reads like the file that was written. A text that the writer left out reads as <see langword="null"/>; a text that the writer cut records its original length
/// in <see cref="TranscriptEntry.OriginalLength"/>.
/// </para>
/// <para>
/// <b>Segments.</b> A long session is written to several files. They are joined by the segment number in their headers, never by their names (<c>-10</c> sorts before <c>-2</c>), so the files can be given in any order.
/// They must belong to one session, be numbered from one without a gap or a repeat, and only the last one may end with the size-limit marker.
/// </para>
/// <para>
/// <b>Refusals.</b> A transcript that does not follow the format is refused with an <see cref="InvalidDataException"/> whose message is fixed text: it names the rule that was broken and never quotes the transcript, so a
/// message can be logged without leaking what a session recorded. Nothing is returned from a transcript that was refused.
/// </para>
/// <para>
/// <b>Transcripts that are still written.</b> The files are opened so that the writer can keep them open, which makes a running session readable. What is read is what the writer has flushed: a close or an error entry is
/// flushed at once, the other entries when the buffer of the writer fills up or the transcript closes. A flush can end inside a line, and the reader cannot tell a line that is not finished from a damaged one, so it refuses
/// that line like any other line that breaks the format. To read an open transcript, read it again once the line is complete, or after the session ended.
/// </para>
/// <para>
/// This type reads whole transcripts into memory. <see cref="TranscriptStreamReader"/> reads one file entry by entry.
/// </para>
/// </remarks>
/// <seealso cref="SessionRecording"/>
/// <seealso cref="TranscriptStreamReader"/>
public static class TranscriptReader
{
	/// <summary>The schema identifier that the header of a transcript file of a command-line session carries.</summary>
	public const string SCHEMA = "goldbull.nettiller.transcript/1";

	/// <summary>
	/// The schema of a transcript of typed messages: schema <see cref="SCHEMA"/> with the kind <c>rpc</c> and the event fields <c>c</c> (correlation) and <c>o</c> (operation name).
	/// </summary>
	/// <remarks>
	/// <para>A <c>/1</c> header has the kind <c>cli</c> and its events have neither field. A <c>/2</c> header has the kind <c>rpc</c>, whose events can have both, or <c>cli</c>, whose events have neither. Everything else is refused.</para>
	/// </remarks>
	[Experimental("GBNP0003", Message = "Typed message transcripts are experimental: no protocol package writes them yet and the format may change in a minor release.")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants are UPPER_SNAKE_CASE in this repository.")]
	public const string SCHEMA_V2 = "goldbull.nettiller.transcript/2";

	private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <summary>Reads one transcript file from a text reader.</summary>
	/// <param name="reader">The reader, positioned at the header line. It is not disposed: the caller owns it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the recording of the file. Its segment count is one and the segment number of the header is not checked.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidDataException">The text does not follow the format; the message is fixed text.</exception>
	/// <exception cref="OperationCanceledException">The token was canceled.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter. Cancellation is observed before each line and while the reader waits for text.
	/// </para>
	/// </remarks>
	public static ValueTask<SessionRecording> ReadAsync(TextReader reader, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(reader);

		return ReadCoreAsync(reader, cancellationToken);
	}

	/// <summary>Reads the files of one session and joins them by the segment number in their headers.</summary>
	/// <param name="paths">The paths of all files of the session, in any order.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the recording with the entries of all files in segment order.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="paths"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="paths"/> is empty or holds a path that is <see langword="null"/>, empty or white space.</exception>
	/// <exception cref="InvalidDataException">A file does not follow the format, the files belong to different sessions, their segment numbers are not 1 to n, or a file other than the last ends with the size-limit marker; the
	/// message is fixed text.</exception>
	/// <exception cref="IOException">A file cannot be opened or read.</exception>
	/// <exception cref="OperationCanceledException">The token was canceled.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter. The files are opened for reading while a writer may still hold them open; a line that the writer has flushed only
	/// in part is refused (see the remarks of <see cref="TranscriptReader"/>).
	/// </para>
	/// </remarks>
	public static ValueTask<SessionRecording> ReadFilesAsync(IEnumerable<string> paths, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(paths);

		return ReadFilesCoreAsync(paths, null, cancellationToken);
	}

	/// <summary>Reads the files that <see cref="FileSessionTranscriptSink"/> wrote for one session.</summary>
	/// <param name="directory">The directory of the transcript files. Only the files directly in it are considered.</param>
	/// <param name="sessionId">The identifier of the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the recording of the session.</returns>
	/// <exception cref="ArgumentException"><paramref name="directory"/> is <see langword="null"/>, empty or white space.</exception>
	/// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
	/// <exception cref="FileNotFoundException">The directory holds no file of the session; the message is fixed text.</exception>
	/// <exception cref="InvalidDataException">A file does not follow the format or belongs to another session than the requested one, or the files do not join; the message is fixed text.</exception>
	/// <exception cref="OperationCanceledException">The token was canceled.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter. The name of a file only narrows the search to the files that carry the identifier of the session in the form the
	/// sink writes it (<c>{start}-{sessionId}-{n}.ndjson</c>); the header decides which session a file belongs to and where it sits in the session, so a file whose header names another session is refused instead of skipped. The files of a session whose writer still runs are read up to
	/// the last line the writer flushed, or refused when that line is partial (see the remarks of <see cref="TranscriptReader"/>).
	/// </para>
	/// </remarks>
	public static ValueTask<SessionRecording> ReadSessionAsync(string directory, Guid sessionId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(directory);

		return ReadSessionCoreAsync(directory, sessionId, cancellationToken);
	}

	private static async ValueTask<SessionRecording> ReadCoreAsync(TextReader reader, CancellationToken cancellationToken)
	{
		TranscriptStreamReader stream = await TranscriptStreamReader.OpenCoreAsync(reader, ownsReader: false, cancellationToken).ConfigureAwait(false);
		await using (stream.ConfigureAwait(false))
		{
			List<TranscriptEntry> entries = [];
			await CollectAsync(stream, entries, cancellationToken).ConfigureAwait(false);
			return new SessionRecording { Session = stream.Session, Entries = entries.AsReadOnly(), IsTruncated = stream.IsTruncated, SegmentCount = 1 };
		}
	}

	private static async ValueTask<SessionRecording> ReadSessionCoreAsync(string directory, Guid sessionId, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		// The name only narrows the search to the form the sink writes; the headers decide below.
		string pattern = string.Create(CultureInfo.InvariantCulture, $"*-{sessionId:N}-*.ndjson");
		string[] files = [.. Directory.EnumerateFiles(directory, pattern, SearchOption.TopDirectoryOnly)];
		if (files.Length == 0)
		{
			throw new FileNotFoundException(TranscriptNdjson.NO_FILES_MESSAGE);
		}

		return await ReadFilesCoreAsync(files, sessionId, cancellationToken).ConfigureAwait(false);
	}

	private static async ValueTask<SessionRecording> ReadFilesCoreAsync(IEnumerable<string> paths, Guid? requested, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		string[] files = [.. paths];
		if (files.Length == 0)
		{
			throw new ArgumentException("At least one transcript file is needed.", nameof(paths));
		}

		foreach (string path in files)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(path, nameof(paths));
		}

		// The first pass reads the headers only, so that files which do not belong together are refused before any entry is held in memory.
		List<(string Path, int Segment)> segments = [];
		TranscriptSessionInfo? session = null;
		foreach (string path in files)
		{
			TranscriptStreamReader stream = await OpenFileAsync(path, cancellationToken).ConfigureAwait(false);
			await using (stream.ConfigureAwait(false))
			{
				if (requested is { } id && stream.Session.SessionId != id)
				{
					throw new InvalidDataException(TranscriptNdjson.REQUESTED_SESSION_MESSAGE);
				}

				session ??= stream.Session;
				if (!session.Equals(stream.Session))
				{
					throw new InvalidDataException(TranscriptNdjson.SESSION_MISMATCH_MESSAGE);
				}

				segments.Add((path, stream.Segment));
			}
		}

		segments.Sort(static (left, right) => left.Segment.CompareTo(right.Segment));
		for (int index = 0; index < segments.Count; index++)
		{
			if (segments[index].Segment != index + 1)
			{
				throw new InvalidDataException(TranscriptNdjson.SEGMENT_GAP_MESSAGE);
			}
		}

		// The second pass reads the entries in segment order. A file that changed between the passes no longer fits and is refused like any other mismatch.
		List<TranscriptEntry> entries = [];
		bool isTruncated = false;
		for (int index = 0; index < segments.Count; index++)
		{
			TranscriptStreamReader stream = await OpenFileAsync(segments[index].Path, cancellationToken).ConfigureAwait(false);
			await using (stream.ConfigureAwait(false))
			{
				if (!session!.Equals(stream.Session) || stream.Segment != index + 1)
				{
					throw new InvalidDataException(TranscriptNdjson.SESSION_MISMATCH_MESSAGE);
				}

				await CollectAsync(stream, entries, cancellationToken).ConfigureAwait(false);
				if (stream.IsTruncated)
				{
					// The end marker is the last line of the last file; a file after it breaks the format like a line after it would.
					if (index < segments.Count - 1)
					{
						throw new InvalidDataException(TranscriptNdjson.AFTER_END_MESSAGE);
					}

					isTruncated = true;
				}
			}
		}

		return new SessionRecording { Session = session!, Entries = entries.AsReadOnly(), IsTruncated = isTruncated, SegmentCount = segments.Count };
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The stream reader owns the text reader and the file under it: it disposes them with itself, and when its header is refused.")]
	private static ValueTask<TranscriptStreamReader> OpenFileAsync(string path, CancellationToken cancellationToken)
	{
		// Shared with a writer that still has the file open: a transcript can be read while its session runs.
		FileStream stream = new(
			path,
			new FileStreamOptions
			{
				Mode = FileMode.Open,
				Access = FileAccess.Read,
				Share = FileShare.ReadWrite,
				Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
				BufferSize = 0,
			});
		StreamReader reader = new(stream, _strictUtf8, detectEncodingFromByteOrderMarks: false, bufferSize: 16 * 1024);
		return TranscriptStreamReader.OpenCoreAsync(reader, ownsReader: true, cancellationToken);
	}

	private static async ValueTask CollectAsync(TranscriptStreamReader stream, List<TranscriptEntry> entries, CancellationToken cancellationToken)
	{
		await foreach (TranscriptEntry entry in stream.ReadEntriesAsync(cancellationToken).ConfigureAwait(false))
		{
			entries.Add(entry);
		}
	}
}
