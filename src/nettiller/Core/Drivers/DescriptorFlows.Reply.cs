// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The part of <see cref="DescriptorFlows"/> that reads the reply to one line: the echo, then the reply up to a prompt or a question, with the prompt taken away.
/// </summary>
/// <remarks>
/// <para>
/// A verdict about a line (a commit that worked, a save that failed) is drawn from the reply alone. The echo of the line is read on its own first, so text in the line (a comment that reads like a
/// prompt, or like the marker of a success) can neither end the read of the reply nor be taken for the reply. When the connection turns the verification of the echo off, the echo is the start
/// of what the reply read sees; the flow then reads on while all that arrived is the echo or the start of it, and takes the echo off the front of the reply.
/// </para>
/// </remarks>
internal static partial class DescriptorFlows
{
	// The time a device may take to echo a line it was sent.
	private static readonly TimeSpan _echoTimeout = TimeSpan.FromSeconds(10);

	// A wait of zero means "without a limit"; a year is as good as that and keeps the arithmetic of the time budget in range.
	private static readonly TimeSpan _noLimit = TimeSpan.FromDays(365);

	/// <summary>Creates the read of the echo of a line that was just written.</summary>
	/// <param name="line">The line.</param>
	/// <param name="timeout">The time the echo may take, or <see langword="null"/> for the read timeout of the session.</param>
	/// <returns>A request that ends at the text of the line and does not settle.</returns>
	/// <remarks>
	/// The echo is read to synchronize on the line, and the read of the reply that follows it settles: the channel is watched for the quiet period once for the line, and a window after the echo would
	/// watch the same silence a second time before anything is written. The expression of the echo is made for this read and not kept by the session, because a line is read once.
	/// </remarks>
	/// <param name="logMessage">The expression for a log message the device can print inside the echo (<see cref="PromptSpec.LogMessagePattern"/>), or <see langword="null"/> for none.</param>
	internal static DriverRead EchoOf(string line, TimeSpan? timeout = null, string? logMessage = null)
	{
		ArgumentNullException.ThrowIfNull(line);

		string text = line.Trim();
		return new DriverRead
		{
			Patterns = [new ReadPattern { Pattern = logMessage is null || text.Length == 0 ? Regex.Escape(text) : LogMessages.Echo(text, logMessage), Role = ReadPatternRole.Expect, OneShot = true }],
			Timeout = timeout,
			Settle = TimeSpan.Zero,
		};
	}

	/// <summary>Writes one line and reads its reply.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="line">The line.</param>
	/// <param name="stops">The patterns, besides the prompt of the platform, that end the read of the reply, in priority order.</param>
	/// <param name="timeout">The time the reply may take, or <see langword="null"/> for the read timeout of the session.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <param name="forceEcho">Whether the echo is read although the connection turned the verification of the echo off: a verdict that rests on an empty reply needs the reply to start where this line's reply starts.</param>
	/// <returns>What arrived, and the reply alone.</returns>
	/// <exception cref="DeviceOutputLimitExceededException">Thrown when the device sent more than the output limit before the end of the reply.</exception>
	internal static async ValueTask<LineReply> SendLineAsync(DriverContext context, string line, IReadOnlyList<ReadPattern> stops, TimeSpan? timeout, CancellationToken cancellationToken, bool forceEcho = false)
	{
		await context.WriteLineAsync(line, cancellationToken).ConfigureAwait(false);
		return await ReadReplyAsync(context, line, stops, timeout, awaitEcho: true, cancellationToken, forceEcho).ConfigureAwait(false);
	}

	/// <summary>Reads the reply to a line that was written.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="line">The line that was written.</param>
	/// <param name="stops">The patterns, besides the prompt of the platform, that end the read of the reply, in priority order.</param>
	/// <param name="timeout">The time the reply may take, or <see langword="null"/> for the read timeout of the session.</param>
	/// <param name="awaitEcho"><see langword="true"/> to read the echo of the line on its own first (when the connection verifies the echo); <see langword="false"/> for the answer to a question, whose echo, if the device prints one, is taken off the front of the reply.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <param name="forceEcho">Whether the echo is read although the connection turned the verification of the echo off.</param>
	/// <returns>What arrived, and the reply alone.</returns>
	/// <exception cref="DeviceOutputLimitExceededException">Thrown when the device sent more than the output limit before the end of the reply.</exception>
	internal static async ValueTask<LineReply> ReadReplyAsync(DriverContext context, string line, IReadOnlyList<ReadPattern> stops, TimeSpan? timeout, bool awaitEcho, CancellationToken cancellationToken, bool forceEcho = false)
	{
		string echo = line.Trim();
		bool echoRead = awaitEcho && echo.Length > 0 && (forceEcho || context.VerifiesEcho);
		StringBuilder text = new();
		if (echoRead)
		{
			DriverReadResult seen = await context.ReadUntilAsync(EchoOf(echo, _echoTimeout, context.Descriptor.Prompt.LogMessagePattern), cancellationToken).ConfigureAwait(false);
			RequireComplete(context, seen);
			text.Append(seen.Text);
		}

		int replyStart = text.Length;
		DriverRead read = new() { Patterns = stops, EndsAtPrompt = true, Timeout = timeout };
		DriverReadResult result;
		do
		{
			result = await context.ReadUntilAsync(read, cancellationToken).ConfigureAwait(false);
			RequireComplete(context, result);
			text.Append(result.Text);
		}
		while (!echoRead && EndsInsideEcho(text.ToString(), echo));

		// The reply ends where the line of the prompt (or of the question) that ended the read starts: neither is the device's reply to the line.
		string all = text.ToString();
		int replyEnd = all.Length;
		if (result.Matched is not null)
		{
			int matchAt = all.Length - result.Text.Length + Math.Min(result.MatchStart, result.Text.Length);
			replyEnd = matchAt == 0 ? 0 : all.LastIndexOf('\n', matchAt - 1) + 1;
		}

		string reply = all[replyStart..Math.Max(replyStart, replyEnd)];
		return new LineReply(all, echoRead ? reply : StripLeadingEcho(reply, echo), result.Matched);
	}

	/// <summary>Converts a wait to what a read takes: zero means without a limit.</summary>
	/// <param name="timeout">The wait; zero means without a limit.</param>
	/// <returns>A positive time budget.</returns>
	internal static TimeSpan ReadBudget(TimeSpan timeout) => timeout > TimeSpan.Zero ? timeout : _noLimit;

	// True when everything that arrived is the echo, or the start of it: the read ended inside the echo, and the reply has not begun.
	private static bool EndsInsideEcho(string reply, string echo)
	{
		string text = reply.Trim();
		return echo.Length > 0 && text.Length > 0 && echo.StartsWith(text, StringComparison.Ordinal);
	}

	// The reply without the echo of the line: the whole first line must be the line, so a reply that merely starts with the same word is a reply.
	private static string StripLeadingEcho(string reply, string echo)
	{
		int start = 0;
		while (start < reply.Length && char.IsWhiteSpace(reply[start]))
		{
			start++;
		}

		int lineEnd = reply.IndexOf('\n', start);
		string firstLine = lineEnd < 0 ? reply[start..] : reply[start..lineEnd];
		if (echo.Length == 0 || !string.Equals(firstLine.Trim(), echo, StringComparison.Ordinal))
		{
			return reply;
		}

		return lineEnd < 0 ? string.Empty : reply[(lineEnd + 1)..];
	}

	/// <summary>Determines whether a reply is a success: it matches one of the patterns, or it is empty and an empty reply is a success.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="reply">The reply, without the echo and the prompt.</param>
	/// <param name="successPatterns">The patterns of which one must match.</param>
	/// <param name="emptyReplyIsSuccess">Whether an empty reply is a success.</param>
	/// <returns><see langword="true"/> when the reply is a success.</returns>
	internal static bool IsSuccess(DriverContext context, string reply, IReadOnlyList<string> successPatterns, bool emptyReplyIsSuccess)
	{
		string text = reply.Trim();
		if (text.Length == 0)
		{
			return emptyReplyIsSuccess;
		}

		foreach (string pattern in successPatterns)
		{
			if (context.Pattern(pattern, RegexOptions.None).IsMatch(text))
			{
				return true;
			}
		}

		return false;
	}
}
