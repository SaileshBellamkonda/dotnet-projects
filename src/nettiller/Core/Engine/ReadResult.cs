// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// What a read returned: the text it collected and why it stopped.
/// </summary>
/// <remarks>
/// <para>
/// A read stops for exactly one of four reasons: a pattern matched (<see cref="Matched"/> is set), the quiet period of a <see cref="ReadMode.Quiet"/> read elapsed
/// (<see cref="Matched"/> is <see langword="null"/>, nothing else is set), the time budget ran out (<see cref="TimedOut"/>), or <see cref="ReadSpec.MaxLength"/> was reached
/// (<see cref="Truncated"/>). <see cref="Text"/> is what was collected up to that point in every case and can hold device output, so it is scrubbed before it reaches a log or a message.
/// </para>
/// </remarks>
internal sealed record ReadResult
{
	/// <summary>Gets the text the read collected.</summary>
	/// <value>The text, ending with the match when a pattern matched; empty when nothing arrived.</value>
	public required string Text { get; init; }

	/// <summary>Gets the pattern that ended the read.</summary>
	/// <value>The pattern, or <see langword="null"/> when no pattern matched (a quiet read, a timeout, a truncation).</value>
	public ReadPattern? Matched { get; init; }

	/// <summary>Gets where the text that <see cref="Matched"/> matched starts.</summary>
	/// <value>An index into <see cref="Text"/>; zero when no pattern matched.</value>
	/// <remarks>A prompt that is more than one line (a context line above it) starts above the last line of the text, which is why the position is kept.</remarks>
	public int MatchIndex { get; init; }

	/// <summary>Gets how long the text that <see cref="Matched"/> matched is.</summary>
	/// <value>The number of characters; zero when no pattern matched.</value>
	public int MatchLength { get; init; }

	/// <summary>Gets whether the read ended because <see cref="ReadSpec.MaxLength"/> was reached; the text is incomplete.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Truncated { get; init; }

	/// <summary>Gets whether the read ended because <see cref="ReadSpec.Timeout"/> ran out.</summary>
	/// <value><see langword="false"/> by default. When it is <see langword="true"/>, <see cref="Matched"/> is <see langword="null"/>.</value>
	public bool TimedOut { get; init; }

	/// <summary>Gets whether the read ended on a refusal pattern.</summary>
	/// <value><see langword="true"/> when <see cref="Matched"/> has the role <see cref="ReadPatternRole.Refusal"/>.</value>
	public bool IsRefusal => Matched?.Role == ReadPatternRole.Refusal;
}
