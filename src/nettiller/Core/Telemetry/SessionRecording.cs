// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// The transcript of one session as <see cref="TranscriptReader"/> reads it back: the session, every entry of every segment in the order the session wrote them, and whether the transcript ended at its size limit.
/// </summary>
/// <remarks>
/// <para>
/// The entries are the same <see cref="TranscriptEntry"/> values that a transcript sink is given, so what a reader returns can be appended to a sink again or handed to a replay unchanged. The recording is
/// materialized: all entries are in memory. A transcript too large for that is read entry by entry with <see cref="TranscriptStreamReader"/>.
/// </para>
/// </remarks>
public sealed record SessionRecording
{
	/// <summary>Gets what the header of the transcript says about the session.</summary>
	/// <value>The identifier, the device type and the kind of conversation, as the header of every segment states them.</value>
	public required TranscriptSessionInfo Session { get; init; }

	/// <summary>Gets the entries of all segments, in the order the session wrote them.</summary>
	/// <value>A list without gaps: the entries of the first segment, then those of the second, and so on. It is empty for a transcript that holds a header only.</value>
	public required IReadOnlyList<TranscriptEntry> Entries { get; init; }

	/// <summary>Gets a value that says whether the transcript ended because it reached its size limit.</summary>
	/// <value><see langword="true"/> when the last segment ends with the size-limit marker, so entries after the last one were dropped by the writer; otherwise <see langword="false"/>.</value>
	public bool IsTruncated { get; init; }

	/// <summary>Gets the number of segments (files) that were joined.</summary>
	/// <value>One for a transcript read from a single reader; otherwise the number of files, which are numbered from one without a gap.</value>
	public int SegmentCount { get; init; } = 1;
}
