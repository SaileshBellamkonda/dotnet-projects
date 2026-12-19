// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// One event of a session transcript.
/// </summary>
/// <remarks>
/// <para>
/// <b>The text must already be scrubbed.</b> A transcript sink writes what it is given: the session masks its secrets (the login password, the enable secret, every registered secret literal) before it hands text to
/// a sink, so that no sink, and no sink written by a consumer, ever sees a credential. The entry carries no format provider and no host: it is plain data that every sink can store.
/// </para>
/// </remarks>
/// <param name="Offset">The time since the session started, from the clock of the session. A negative offset is stored as zero.</param>
/// <param name="Direction">What happened.</param>
/// <param name="Text">The scrubbed text, or <see langword="null"/> for none.</param>
public readonly record struct TranscriptEntry(TimeSpan Offset, TranscriptDirection Direction, string? Text)
{
	/// <summary>Gets the length in characters that the text had before it was cut.</summary>
	/// <value>A length greater than the length of <see cref="Text"/> when the text was cut, otherwise <see langword="null"/>, which is what a writer that does not cut leaves it at.</value>
	/// <remarks>
	/// <para>
	/// A writer that bounds the text of an entry (<see cref="FileSessionTranscriptSink"/>) records the original length of what it cut off, and <see cref="TranscriptReader"/> hands it back, so that a replay can tell
	/// a whole read from a shortened one. A writer that is given an entry with a length treats it as the original length of the text the entry holds and records it, so an entry that was read can be appended again unchanged.
	/// </para>
	/// </remarks>
	public int? OriginalLength { get; init; }

	/// <summary>
	/// Gets what ties a request to its reply, or <see langword="null"/>. Only a transcript of typed messages (schema <c>/2</c>) keeps it.
	/// </summary>
	/// <value>At most 128 characters without control characters. A writer cuts a longer value and replaces the characters it cannot keep.</value>
	[Experimental("GBNP0003", Message = "Typed message transcripts are experimental: no protocol package writes them yet and the format may change in a minor release.")]
	public string? Correlation { get; init; }

	/// <summary>
	/// Gets the name of the operation the entry belongs to, or <see langword="null"/>. Only a transcript of typed messages (schema <c>/2</c>) keeps it.
	/// </summary>
	/// <value>1 to 64 lower-case ASCII letters, digits, dots or hyphens. A writer leaves out a value that is not of that form.</value>
	[Experimental("GBNP0003", Message = "Typed message transcripts are experimental: no protocol package writes them yet and the format may change in a minor release.")]
	public string? Operation { get; init; }
}
