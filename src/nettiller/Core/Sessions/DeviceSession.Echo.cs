// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Sessions;

/// <content>
/// What a command waits for before its output: the prompt the reply will end at, and the echo of the command itself.
/// </content>
public sealed partial class DeviceSession
{
	// The echo of a command is waited for at most this long, even when the read timeout of the command is longer.
	private static readonly TimeSpan _maximumEchoWait = TimeSpan.FromSeconds(10);

	// Appended to the pattern that ends a reply when the echo was read: the first line of what follows is then the rest of the echo line, and a prompt that a redraw puts there does not end the reply.
	private const string AFTER_ECHO_LINE = @"(?<=\n[^\n]*)";

	// A command read by quiet period is bounded by this overall time unless the caller names another.
	internal static readonly TimeSpan DefaultTimingReadTimeout = TimeSpan.FromSeconds(120);

	/// <summary>Gets how long the echo of a command is waited for.</summary>
	/// <param name="readTimeout">The read timeout the command runs under, after the connection's override and the rule for "without a limit" were applied.</param>
	/// <returns>Ten seconds, or <paramref name="readTimeout"/> when that is shorter, so that a short read timeout also bounds a device that never echoes.</returns>
	private static TimeSpan EchoWait(TimeSpan readTimeout) => readTimeout < _maximumEchoWait ? readTimeout : _maximumEchoWait;

	/// <summary>Reads until the device has echoed a command.</summary>
	/// <param name="command">The command without white space around it; not empty.</param>
	/// <param name="timeout">The time to wait for the echo.</param>
	/// <param name="limit">The most characters that may arrive up to the end of the echo.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that returns the echo as it was found. What came before it is discarded; what follows it stays for the next read.</returns>
	/// <exception cref="DeviceReadTimeoutException">The echo did not arrive within <paramref name="timeout"/>.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">More than <paramref name="limit"/> characters arrived before the echo was complete.</exception>
	internal async ValueTask<string> ReadCommandEchoAsync(string command, TimeSpan timeout, int limit, CancellationToken cancellationToken)
	{
		ReadResult read = await _context.ReadAsync(
			new ReadSpec
			{
				Patterns = [new ReadPattern { Pattern = EchoPattern(command), Role = ReadPatternRole.Expect, OneShot = true }],
				Timeout = timeout,
				MaxLength = Math.Max(1, limit),
			},
			cancellationToken).ConfigureAwait(false);

		if (read.Truncated)
		{
			throw _context.LimitExceeded();
		}

		if (read.TimedOut)
		{
			// The command is not quoted: it can hold a secret.
			throw _context.TimeoutOf(
				read.Text,
				timeout,
				$"{timeout.TotalSeconds:0.###} seconds went by without the echo of the command coming back; CommandOptions.VerifyCommandEcho decides whether that echo is awaited, and DeviceConnectionOptions.VerifyCommandEchoOverride takes the decision for the whole connection.");
		}

		return _context.EchoWithoutLogMessages(read.Text[read.MatchIndex..], command);
	}

	// The command as the device may draw it.
	private string EchoPattern(string command) => LogMessages.Echo(command, _driver.Platform.Prompt.LogMessagePattern);

	// Learns the prompt the device has now, so that the reply can end at it. A device that shows none is sent the command all the same.
	private async ValueTask RefreshPromptAsync(CancellationToken cancellationToken)
	{
		try
		{
			_ = await _context.FindPromptAsync(clear: true, rebase: false, cancellationToken).ConfigureAwait(false);
		}
		catch (DevicePromptNotFoundException)
		{
			// What did arrive belongs to no command.
			_context.Engine.Clear(_options.MaxBufferedOutputLength, cancellationToken);
		}
	}

	// The patterns that end the reply to a command: the one the caller names, or else a prompt, beside the input a device can stop for.
	private List<ReadPattern> EndOfReply(string? replyEnd, bool anyPrompt, bool afterEcho)
	{
		if (replyEnd is not null)
		{
			return [new ReadPattern { Pattern = replyEnd, Role = ReadPatternRole.Expect, OneShot = true }];
		}

		string basePrompt = _context.Prompt.KnownBase;
		(string pattern, RegexOptions options) = anyPrompt || basePrompt.Length == 0
			? (_context.PromptPattern, _driver.Platform.Prompt.PatternOptions)
			: (_context.Prompt.BaseLinePattern(basePrompt), RegexOptions.Multiline);

		ReadPattern prompt = new() { Pattern = afterEcho ? $"(?:{pattern}){AFTER_ECHO_LINE}" : pattern, Options = options, Role = ReadPatternRole.Prompt };
		return [prompt, .. _interruptions.Patterns];
	}

	// What is left of a time budget that started at a timestamp.
	private TimeSpan Remaining(TimeSpan budget, long since)
	{
		TimeSpan left = budget - _context.TimeProvider.GetElapsedTime(since);
		return left > TimeSpan.Zero ? left : TimeSpan.Zero;
	}

	private DeviceReadTimeoutException ReplyTimedOut(string partial, TimeSpan readTimeout) =>
		_context.TimeoutOf(
			partial,
			readTimeout,
			$"The end of the reply did not arrive within the {readTimeout.TotalSeconds:0.###} seconds waited; CommandOptions.ReadTimeout sets that wait, CommandOptions.ReplyEndPattern names what ends a reply instead of the prompt, and DeviceConnectionOptions.ReadTimeoutOverride, when set, fixes the wait for every read of the connection.");
}
