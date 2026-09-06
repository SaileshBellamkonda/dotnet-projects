// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// The patterns with which a read of the reply to a command also watches for a device that stops and waits for input: a question (for a missing argument or for a confirmation) and the prompt of a pager.
/// </summary>
/// <remarks>
/// <para>
/// A reply normally ends at the prompt. A device that waits on the same line for a value, or for a key, never draws one, so the read would run into its timeout with the device still waiting, and whatever is
/// written next is taken as the answer. The read therefore carries these patterns beside the prompt, and the session answers the interruption itself (the interrupt sequence for the question, the quit key for the pager)
/// before it reports the command as failed.
/// </para>
/// <para>
/// The question has a quiet period of its own: its pattern also fits the end of a chunk that holds the first half of a line (<c>Flags: </c> of a listing), so it only counts when nothing more arrives within that
/// time, and a prompt that arrives in that time wins. The pager prompt has none: the device prints nothing more until it gets a key.
/// </para>
/// </remarks>
internal sealed class ReplyInterruptions
{
	// How long the channel must stay silent after the text of a question before it is one. The rest of a line of a listing is on its way within a few milliseconds; a device that asks waits for good.
	private static readonly TimeSpan _questionQuietPeriod = TimeSpan.FromMilliseconds(500);

	/// <summary>Initializes a new instance of the <see cref="ReplyInterruptions"/> class.</summary>
	/// <param name="prompt">The prompt rules of the platform, which hold the two patterns.</param>
	/// <exception cref="ArgumentNullException"><paramref name="prompt"/> is <see langword="null"/>.</exception>
	internal ReplyInterruptions(PromptSpec prompt)
	{
		ArgumentNullException.ThrowIfNull(prompt);

		List<ReadPattern> patterns = [];
		if (prompt.ArgumentQuestionPattern is { } question)
		{
			Question = new ReadPattern { Pattern = question, Options = prompt.ArgumentQuestionPatternOptions, Role = ReadPatternRole.Expect, Settle = _questionQuietPeriod };
			patterns.Add(Question);
		}

		if (prompt.PagerPattern is { } pager)
		{
			Pager = new ReadPattern { Pattern = pager, Options = prompt.PagerPatternOptions, Role = ReadPatternRole.Expect, Settle = TimeSpan.Zero };
			patterns.Add(Pager);
		}

		QuitKey = prompt.PagerQuitKey;
		Patterns = patterns;
	}

	/// <summary>Gets the patterns to add to the read of a reply.</summary>
	/// <value>The patterns of the platform, in the order question, pager; empty when the platform describes neither.</value>
	internal IReadOnlyList<ReadPattern> Patterns { get; }

	/// <summary>Gets the key that leaves the pager.</summary>
	/// <value>The key of the platform, written as it is.</value>
	internal string QuitKey { get; }

	private ReadPattern? Question { get; }

	private ReadPattern? Pager { get; }

	/// <summary>Tells what a read ended at.</summary>
	/// <param name="read">The result of a read that carried <see cref="Patterns"/>.</param>
	/// <returns>The interruption whose pattern ended the read, or <see cref="ReplyInterruption.None"/> when the read ended at another pattern, timed out, or was cut at its limit.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="read"/> is <see langword="null"/>.</exception>
	internal ReplyInterruption Of(ReadResult read)
	{
		ArgumentNullException.ThrowIfNull(read);

		if (read is { Truncated: true } or { TimedOut: true } || read.Matched is null)
		{
			return ReplyInterruption.None;
		}

		if (ReferenceEquals(read.Matched, Question))
		{
			return ReplyInterruption.ArgumentQuestion;
		}

		return ReferenceEquals(read.Matched, Pager) ? ReplyInterruption.Pager : ReplyInterruption.None;
	}
}
