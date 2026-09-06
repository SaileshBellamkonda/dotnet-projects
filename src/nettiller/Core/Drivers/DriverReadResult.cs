// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// What <see cref="DriverContext.ReadUntilAsync"/> returned to a driver hook: the text collected and the reason the read stopped.
/// </summary>
/// <remarks>
/// <para>
/// A read stops because a pattern matched (<see cref="Matched"/>), because the time budget ran out (<see cref="TimedOut"/>, only when the request asked not to throw), or because the output limit was reached
/// (<see cref="Truncated"/>). <see cref="Text"/> can hold device output and is as sensitive as the output itself: a hook must not put it in a message, a log, or an exception.
/// </para>
/// </remarks>
public sealed record DriverReadResult
{
	/// <summary>Gets the text the read collected.</summary>
	/// <value>The text, ending with the match when a pattern matched; empty when nothing arrived.</value>
	public required string Text { get; init; }

	/// <summary>Gets the pattern that ended the read.</summary>
	/// <value>The pattern, or <see langword="null"/> when no pattern matched.</value>
	public ReadPattern? Matched { get; init; }

	/// <summary>Gets where the text that <see cref="Matched"/> matched starts in <see cref="Text"/>.</summary>
	/// <value>
	/// An index into <see cref="Text"/>; zero when no pattern matched. For a <see cref="ReadPatternRole.Prompt"/> match it is the start of the first line of the prompt, so <c>Text[..MatchStart]</c> is the
	/// output without the prompt, whatever part of the prompt line the pattern itself matches.
	/// </value>
	public int MatchStart { get; init; }

	/// <summary>Gets whether the read ended because the output limit was reached; the text is incomplete and proves nothing either way.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Truncated { get; init; }

	/// <summary>Gets whether the read ended because its time budget ran out.</summary>
	/// <value><see langword="false"/> by default. It can be <see langword="true"/> only for a request with <see cref="DriverRead.ThrowOnTimeout"/> off.</value>
	public bool TimedOut { get; init; }

	/// <summary>Gets whether the read ended on a refusal pattern.</summary>
	/// <value><see langword="true"/> when <see cref="Matched"/> has the role <see cref="ReadPatternRole.Refusal"/>.</value>
	public bool IsRefusal => Matched?.Role == ReadPatternRole.Refusal;
}
