// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Engine;

internal sealed partial class SessionContext
{
	/// <inheritdoc/>
	public override async ValueTask<DriverReadResult> ReadUntilAsync(DriverRead request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		IReadOnlyList<string> problems = request.Validate();
		if (problems.Count > 0)
		{
			throw new ArgumentException("The read request is not valid: " + string.Join(' ', problems), nameof(request));
		}

		List<ReadPattern> patterns = [.. request.Patterns];
		if (request.EndsAtPrompt)
		{
			patterns.Add(new ReadPattern { Pattern = PromptPattern, Options = Descriptor.Prompt.PatternOptions, Role = ReadPatternRole.Prompt });
		}

		TimeSpan timeout = ResolveTimeout(request.Timeout ?? _options.ReadTimeout);
		TimeSpan settle = request.Settle ?? DefaultSettle;
		ReadSpec spec = new()
		{
			Patterns = patterns,
			Timeout = timeout,
			Settle = settle > timeout ? timeout : settle,
			MaxLength = Limit,
			AssemblePrompt = patterns.Exists(static pattern => pattern.Role == ReadPatternRole.Prompt),
		};

		ReadResult result = await ReadAsync(spec, cancellationToken).ConfigureAwait(false);
		if (result.TimedOut && request.ThrowOnTimeout)
		{
			throw TimeoutOf(result.Text, timeout);
		}

		return new DriverReadResult { Text = result.Text, Matched = result.Matched, MatchStart = MatchStartOf(result), Truncated = result.Truncated, TimedOut = result.TimedOut };
	}

	/// <inheritdoc/>
	public override async ValueTask<PlatformMode> ProbePromptAsync(CancellationToken cancellationToken = default)
	{
		await FindPromptAsync(clear: true, rebase: false, cancellationToken).ConfigureAwait(false);
		return Prompt.Mode;
	}

	/// <inheritdoc/>
	public override async ValueTask<PlatformMode> RebasePromptAsync(CancellationToken cancellationToken = default)
	{
		await FindPromptAsync(clear: true, rebase: true, cancellationToken).ConfigureAwait(false);
		return Prompt.Mode;
	}

	/// <summary>Finds the prompt the device shows now, by sending Enter and reading up to a prompt.</summary>
	/// <param name="clear">Whether output that nobody read is discarded first, so that a prompt left over from earlier cannot answer for the device.</param>
	/// <param name="rebase">Whether the base prompt is learned from the prompt that is found.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that returns the current prompt.</returns>
	/// <exception cref="DevicePromptNotFoundException">No prompt came within the read timeout of the connection. The message holds no device text.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The device sent more than the output limit before a prompt, or more than the limit of the connection waited to be discarded.</exception>
	internal async ValueTask<string> FindPromptAsync(bool clear, bool rebase, CancellationToken cancellationToken)
	{
		if (clear)
		{
			// The limit of the connection, not the one of the operation: what is discarded is no output of the operation.
			Engine.Clear(_options.MaxBufferedOutputLength, cancellationToken);
		}

		await SendAsync(EnterSequence, WriteOrigin.Engine, cancellationToken).ConfigureAwait(false);

		TimeSpan timeout = ResolveTimeout(_options.ReadTimeout);
		ReadResult result = await ReadAsync(
			new ReadSpec
			{
				Patterns = [new ReadPattern { Pattern = PromptPattern, Options = Descriptor.Prompt.PatternOptions, Role = ReadPatternRole.Prompt }],
				Timeout = timeout,
				Settle = TimeSpanMath.Min(DefaultSettle, timeout),
				MaxLength = Limit,
				AssemblePrompt = true,
			},
			cancellationToken).ConfigureAwait(false);

		if (result.Truncated)
		{
			throw LimitExceeded();
		}

		if (result.TimedOut)
		{
			throw new DevicePromptNotFoundException("What the device sent after Enter held no prompt that the platform's rules recognise.");
		}

		if (rebase)
		{
			Prompt.Rebase(PromptTextOf(result));
			UpdateAssembly();
		}

		return Prompt.Current;
	}

	/// <summary>Creates the exception for a read that reached an output limit.</summary>
	/// <param name="note">A sentence appended to the message, or <see langword="null"/> for none.</param>
	/// <returns>The exception, not yet thrown. When the read ended because the transport reached its own limit (the one of the connection, which can be lower than the one of the operation), it carries the message and
	/// the limit of the transport, which also says that output was discarded; otherwise it names the limit of the operation.</returns>
	internal override DeviceOutputLimitExceededException LimitExceeded(string? note = null)
	{
		DeviceOutputLimitExceededException? overflow = Engine.TakeTransportOverflow();
		if (overflow is null)
		{
			return OutputLimit.Exceeded(Limit, note);
		}

		return new DeviceOutputLimitExceededException(string.IsNullOrEmpty(note) ? overflow.Message : $"{overflow.Message} {note}", overflow)
		{
			Limit = overflow.Limit > 0 ? overflow.Limit : Limit,
		};
	}

	private void ObservePrompt(ReadResult result) => Prompt.Observe(PromptTextOf(result));

	// Whether a read ended at the whole prompt as the platform draws it, so that the mode was read from what a probe would read: the read ended at the prompt pattern of the platform, or that pattern,
	// tried on the end of the text from the line above, starts on the line the read ended at. A platform that shows the mode in a line above the prompt line (a context line) fails the second test after a
	// read that ended at the prompt line alone.
	private bool IsWholePrompt(ReadResult result, ReadPattern matched)
	{
		if (string.Equals(matched.Pattern, PromptPattern, StringComparison.Ordinal) && matched.Options == Descriptor.Prompt.PatternOptions)
		{
			return true;
		}

		string text = result.Text;
		int lineStart = LineStartOf(result);
		if (lineStart == 0)
		{
			// The line above, if the platform draws one, came with an earlier read: it cannot be checked.
			return false;
		}

		int above = lineStart >= 2 ? text.LastIndexOf('\n', lineStart - 2) + 1 : 0;
		string tail = text[above..];
		Match match = Patterns.Get(PromptPattern, Descriptor.Prompt.PatternOptions).Match(tail);
		return match.Success && (match.Index == 0 ? 0 : tail.LastIndexOf('\n', match.Index - 1) + 1) == lineStart - above;
	}

	private static string PromptTextOf(ReadResult result) => result.Text[LineStartOf(result)..];

	// Where the matched text starts; for a prompt, where its first line starts: a terminator pattern matches "$ " of "user@host:~$ ", and the prompt is the whole line.
	private static int MatchStartOf(ReadResult result) =>
		result.Matched is null ? 0 : result.Matched.Role == ReadPatternRole.Prompt ? LineStartOf(result) : Math.Min(result.MatchIndex, result.Text.Length);

	private static int LineStartOf(ReadResult result)
	{
		string text = result.Text;
		int index = Math.Min(result.MatchIndex, text.Length);
		return index == 0 ? 0 : text.LastIndexOf('\n', index - 1) + 1;
	}
}
