// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Sessions;

/// <content>
/// A reply that stops before its prompt because the device waits for input: a question (for a missing argument or for a confirmation) and the prompt of a pager.
/// </content>
public sealed partial class DeviceSession
{
	/// <summary>Answers the input a device waits for in the way that ends the command, and reads the reply up to the prompt.</summary>
	/// <param name="interruption">What the device waits for; not <see cref="ReplyInterruption.None"/>.</param>
	/// <param name="question">The question a time-out names, from <see cref="QuotedQuestion"/>; <see langword="null"/> to name none.</param>
	/// <param name="readTimeout">The time to wait for the prompt that follows the answer.</param>
	/// <param name="limit">The most characters the reply to the answer may hold.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that returns what the device printed after the answer, up to and including the prompt.</returns>
	/// <exception cref="DeviceReadTimeoutException">No prompt came within <paramref name="readTimeout"/>; the state of the shell is not known.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The device sent more than <paramref name="limit"/> characters before the prompt.</exception>
	/// <remarks>
	/// The question is answered with the interrupt sequence of the terminal, which cancels the command; the pager is answered with its quit key, written alone. Nothing else is written: a line written while the device waits
	/// would be taken as the value, or lost in the pager. The answer is written only here, after the read saw the question or the prompt of the pager, so a key never lands on the command line of a device that was not paging.
	/// </remarks>
	private async ValueTask<string> AnswerInterruptionAsync(ReplyInterruption interruption, string? question, TimeSpan readTimeout, int limit, CancellationToken cancellationToken)
	{
		string answer = interruption == ReplyInterruption.Pager ? _interruptions.QuitKey : _driver.Platform.Terminal.InterruptSequence;
		await _context.WriteRawAsync(answer, WriteOrigin.Engine, cancellationToken).ConfigureAwait(false);

		ReadResult reply = await _context.ReadAsync(
			new ReadSpec
			{
				Patterns = [new ReadPattern { Pattern = _context.PromptPattern, Options = _driver.Platform.Prompt.PatternOptions, Role = ReadPatternRole.Prompt }],
				Timeout = readTimeout,
				Settle = TimeSpanMath.Min(_context.DefaultSettle, readTimeout),
				MaxLength = Math.Max(1, limit),
				AssemblePrompt = true,
			},
			cancellationToken).ConfigureAwait(false);

		if (reply.Truncated)
		{
			throw _context.LimitExceeded();
		}

		if (reply.TimedOut)
		{
			string asked = question is null ? string.Empty : $" The device had asked: '{question}'";
			throw _context.TimeoutOf(
				reply.Text,
				readTimeout,
				$"{readTimeout.TotalSeconds:0.###} seconds went by without the prompt coming back after the session answered the input the device waited for (the interrupt sequence for a question, the quit key for a pager).{asked}");
		}

		return reply.Text;
	}

	/// <summary>Gets the question a failure quotes: the line a device that asks for a confirmation waits at.</summary>
	/// <param name="interruption">What the device waits for.</param>
	/// <param name="stopped">The read that ended at it.</param>
	/// <returns>The question as the session gives device text to a caller (scrubbed, and redacted when the session redacts its output), or <see langword="null"/> for a pager and for a question about a missing argument.</returns>
	private string? QuotedQuestion(ReplyInterruption interruption, ReadResult stopped) =>
		interruption == ReplyInterruption.ArgumentQuestion && _driver.Platform.Prompt.ArgumentQuestionAsksConfirmation
			? _context.ScrubMatched(stopped.Text[stopped.MatchIndex..], stopped.Text, stopped.MatchIndex)
			: null;

	/// <summary>Creates the exception for a command whose reply stopped at input the device waits for.</summary>
	/// <param name="interruption">What the device waited for.</param>
	/// <param name="question">The question to quote, from <see cref="QuotedQuestion"/>.</param>
	/// <returns>The exception, not yet thrown. The only device text it holds is <paramref name="question"/>.</returns>
	private static DeviceReadException CommandInterrupted(ReplyInterruption interruption, string? question)
	{
		if (question is not null)
		{
			return new DeviceReadException($"The device asked for a confirmation and waited, so the session typed no answer, left the question with the interrupt sequence of the terminal and failed the command. What the device applied is not known: read it before sending the command again. The question: '{question}'")
			{
				IsRetriable = false,
				DeviceStateImpact = DeviceStateImpact.Unknown,
			};
		}

		return interruption == ReplyInterruption.Pager
			? new DeviceReadException("The output of the command stopped at the pager of the device, so it is incomplete. The session left the pager with its quit key. Name the option that turns paging off in the command, or log in with the options that fix the size of the terminal.")
			{
				IsRetriable = false,
			}
			: new DeviceReadException("The command lacks a required argument: the device asked for its value and waited, so the session cancelled the command with the interrupt sequence of the terminal. Nothing was applied. Give the command all the arguments it requires.")
			{
				IsRetriable = false,
				DeviceStateImpact = DeviceStateImpact.None,
			};
	}
}
