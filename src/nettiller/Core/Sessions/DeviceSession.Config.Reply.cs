// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Sessions;

/// <content>
/// The reply to one configuration line: its echo, what ends it, and whether the device refused the line.
/// </content>
public sealed partial class DeviceSession
{
	// What every line of one send is read and judged with. The echo is checked for the first CheckedLines lines only; the wait applies to the echo of a line and again to its reply.
	private readonly record struct LineRules(Regex? Rejection, int CheckedLines, TimeSpan Wait, string? PromptSuffix);

	// Everything that arrived for a line and, for a line the device refused, the text that says so and where in the exchange it is.
	private readonly record struct ConfigLineReply(string Text, string? Refused, int Position);

	private async ValueTask<ConfigLineReply> ReadConfigLineReplyAsync(string command, string line, bool verifyEcho, LineRules rules, CancellationToken cancellationToken)
	{
		// What came ahead of the echo belongs to the exchange and is not judged: it is not the device's answer to this line.
		string ahead = string.Empty;
		string echo = string.Empty;
		bool echoRead = verifyEcho && line.Length > 0;
		if (echoRead)
		{
			ReadResult echoed = await ReadConfigEchoAsync(line, rules.Wait, cancellationToken).ConfigureAwait(false);
			ahead = echoed.Text[..echoed.MatchIndex];
			echo = _context.EchoWithoutLogMessages(echoed.Text[echoed.MatchIndex..], line);
		}

		bool switchesContext = SwitchesContext(command);
		ReadResult reply = await _context.ReadAsync(
			new ReadSpec
			{
				Patterns = EndOfConfigReply(switchesContext, rules.PromptSuffix, echoRead),
				Timeout = rules.Wait,
				Settle = TimeSpanMath.Min(_driver.Platform.Timing.CommandSettle, rules.Wait),
				MaxLength = _context.Limit,
				AssemblePrompt = true,
			},
			cancellationToken).ConfigureAwait(false);

		if (reply.Truncated)
		{
			throw _context.LimitExceeded(LinesWrittenNote());
		}

		string text = ahead + echo + reply.Text;
		if (reply.TimedOut)
		{
			throw _context.TimeoutOf(
				text,
				rules.Wait,
				$"The end of the reply to a configuration line did not arrive within the {rules.Wait.TotalSeconds:0.###} seconds waited; ConfigOptions.ReadTimeout sets that wait, ConfigOptions.PromptSuffix names a text that also ends the reply, and DeviceConnectionOptions.ReadTimeoutOverride, when set, fixes the wait for every read of the connection.");
		}

		if (_interruptions.Of(reply) is var interruption and not ReplyInterruption.None)
		{
			// The line left the device waiting for input, which refuses it; the answer only gets the shell back to its prompt.
			string rest = await AnswerInterruptionAsync(interruption, QuotedQuestion(interruption, reply), _context.ResolveTimeout(_options.ReadTimeout), _context.Limit - text.Length, cancellationToken).ConfigureAwait(false);
			return new ConfigLineReply(text + rest, reply.Text[reply.MatchIndex..], ahead.Length + echo.Length + reply.MatchIndex);
		}

		// The read may have ended at the last line of a prompt of several lines, and the mode can show in a line above it.
		int block = _context.Prompt.MultiLineStart(reply.Text);
		if (block >= 0)
		{
			_context.Prompt.Observe(reply.Text[block..]);
		}

		if (switchesContext)
		{
			_ = await _context.RebasePromptAsync(cancellationToken).ConfigureAwait(false);
		}

		return MatchRejection(rules.Rejection, echo + reply.Text) is { Success: true } refused
			? new ConfigLineReply(text, refused.Value, ahead.Length + refused.Index)
			: new ConfigLineReply(text, null, 0);
	}

	private async ValueTask<ReadResult> ReadConfigEchoAsync(string line, TimeSpan wait, CancellationToken cancellationToken)
	{
		ReadResult echoed = await _context.ReadAsync(
			new ReadSpec
			{
				Patterns = [new ReadPattern { Pattern = EchoPattern(line), Role = ReadPatternRole.Expect, OneShot = true }],
				Timeout = wait,
				MaxLength = _context.Limit,
			},
			cancellationToken).ConfigureAwait(false);

		if (echoed.Truncated)
		{
			throw _context.LimitExceeded(LinesWrittenNote());
		}

		if (echoed.TimedOut)
		{
			// The line is not quoted: it can hold a secret.
			throw _context.TimeoutOf(
				echoed.Text,
				wait,
				$"{wait.TotalSeconds:0.###} seconds went by without the echo of a configuration line coming back; ConfigOptions.VerifyCommandEcho decides whether that echo is awaited, and DeviceConnectionOptions.VerifyCommandEchoOverride takes the decision for the whole connection.");
		}

		return echoed;
	}

	// This device's prompt ends a reply, so that a prompt-like line of the output does not. After a line that changes the context, or before a base prompt is known, any prompt of the platform does.
	private List<ReadPattern> EndOfConfigReply(bool switchesContext, string? promptSuffix, bool afterEcho)
	{
		string basePrompt = _context.Prompt.KnownBase;
		(string pattern, RegexOptions options) = switchesContext || basePrompt.Length == 0
			? (_context.PromptPattern, _driver.Platform.Prompt.PatternOptions)
			: (_context.Prompt.BaseLinePattern(basePrompt), RegexOptions.Multiline);

		List<ReadPattern> ends = [End(pattern, options)];
		if (!switchesContext && !string.IsNullOrEmpty(promptSuffix))
		{
			ends.Add(End(Regex.Escape(promptSuffix) + @"[ \t]*\z", RegexOptions.None));
		}

		ends.AddRange(_interruptions.Patterns);
		return ends;

		ReadPattern End(string text, RegexOptions textOptions) =>
			new() { Pattern = afterEcho ? $"(?:{text}){AFTER_ECHO_LINE}" : text, Options = textOptions, Role = ReadPatternRole.Prompt };
	}

	private static Match? MatchRejection(Regex? rejection, string text)
	{
		try
		{
			return rejection?.Match(text);
		}
		catch (RegexMatchTimeoutException ex)
		{
			throw new DeviceReadException(
				"Regular expression evaluation timed out on the reply to a configuration line, so it is not known whether the device accepted the line. The lines written up to then are on the device: read its configuration before retrying or rolling back.",
				ex)
			{
				IsRetriable = false,
			};
		}
	}
}
