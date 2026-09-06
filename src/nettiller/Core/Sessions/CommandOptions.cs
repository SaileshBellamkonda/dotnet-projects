// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Options for sending one command.
/// </summary>
/// <remarks>
/// <para>
/// Passed to <see cref="DeviceSession.SendCommandAsync"/>, and to
/// <see cref="INetTillerClient.SendCommandAsync"/> and <see cref="INetTillerClient.SendCommandsAsync"/>; <see langword="null"/> means the defaults. The defaults are
/// pattern mode: read until the device prompt (or <see cref="ReplyEndPattern"/>), verify the command echo, and strip the echo and the trailing prompt.
/// <see cref="ReadUntilQuiet"/> switches to quiet-period reads (<see cref="QuietPeriod"/>), which default to a 120 second read timeout and no echo verification.
/// </para>
/// <para>
/// The record is immutable; derive a variation with a <see langword="with"/> expression. The setters validate eagerly, so a negative <see cref="ReadTimeout"/> or
/// <see cref="QuietPeriod"/> and a <see cref="MaxBufferedOutputLength"/> below one throw an <see cref="ArgumentOutOfRangeException"/> where the value is assigned
/// rather than when the command runs, and an empty or <see langword="null"/> text in <see cref="FailedWhenContains"/> throws an <see cref="ArgumentException"/> or an <see cref="ArgumentNullException"/> there as well.
/// A command whose reply holds one of the <see cref="FailedWhenContains"/> texts is not an error of the session: the result says <see cref="CommandResult.Failed"/>, and <see cref="StopOnFailed"/> lets a batch end there.
/// </para>
/// </remarks>
public sealed record CommandOptions
{
	/// <summary>Gets the regular expression that marks the end of output; when <see langword="null"/> the device prompt is used.</summary>
	/// <value>A regular expression, or <see langword="null"/>.</value>
	public string? ReplyEndPattern { get; init; }

	/// <summary>Gets the maximum time to wait for output.</summary>
	/// <value>A non-negative <see cref="TimeSpan"/>, or <see langword="null"/> for the mode default: <see cref="NetTillerOptions.ReadTimeout"/> in pattern mode (10 s unless configured), 120 s in timing mode. Zero waits without a limit.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is negative.</exception>
	/// <remarks>
	/// <para>
	/// The read timeout also bounds the wait for the echo of the command (used when <see cref="VerifyCommandEcho"/> is on, the default in pattern
	/// mode): the echo is waited for at most ten seconds (a fixed bound) or, when the effective read timeout is shorter than that, for the
	/// effective read timeout. A device that never echoes therefore fails a call with a short <see cref="ReadTimeout"/> at about that time, with a
	/// <see cref="DeviceReadTimeoutException"/>, instead of after ten seconds. A read timeout of ten seconds or more, and a zero (unlimited) one, leave the
	/// echo wait at ten seconds.
	/// </para>
	/// </remarks>
	public TimeSpan? ReadTimeout
	{
		get;
		init
		{
			if (value is { } timeout)
			{
				ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.Zero, nameof(ReadTimeout));
			}

			field = value;
		}
	}

	/// <summary>Gets whether to use quiet-period (timing) reads instead of prompt/pattern reads.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool ReadUntilQuiet { get; init; }

	/// <summary>Gets the quiet period after which timing reads consider output complete.</summary>
	/// <value>A non-negative <see cref="TimeSpan"/>. Defaults to 2 seconds.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is negative.</exception>
	public TimeSpan QuietPeriod
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero, nameof(QuietPeriod));
			field = value;
		}
	} = TimeSpan.FromSeconds(2);

	/// <summary>Gets whether to re-detect the prompt before sending.</summary>
	/// <value><see langword="true"/> by default.</value>
	/// <remarks>The session writes one Enter and reads the prompt the reply will end at. It does not do so for a quiet-period read, with a <see cref="ReplyEndPattern"/>, or for a command that changes the context of the device
	/// (<see cref="PromptSpec.ContextSwitchPattern"/>).</remarks>
	public bool RefreshPrompt { get; init; } = true;

	/// <summary>Gets whether to remove the trailing prompt from the output.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool StripPrompt { get; init; } = true;

	/// <summary>Gets whether to remove the command echo from the output.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool StripCommandEcho { get; init; } = true;

	/// <summary>Gets whether to submit the command with Enter.</summary>
	/// <value><see langword="true"/> by default: white space at the end of the command is removed and one Enter is appended. When <see langword="false"/>, exactly the given characters are written, with no Enter.</value>
	/// <remarks>This is about the command only. With <see cref="RefreshPrompt"/> on (the default) and no <see cref="ReplyEndPattern"/>, a read to the prompt still writes one Enter before the command (not for a command that changes the
	/// context of the device), and that Enter would answer a question the device is waiting on. Turn <see cref="RefreshPrompt"/> off to answer one.</remarks>
	public bool AppendEnter { get; init; } = true;

	/// <summary>Gets whether to verify the command echo before reading output.</summary>
	/// <value>A flag, or <see langword="null"/> for the mode default (true pattern mode, false timing mode).</value>
	public bool? VerifyCommandEcho { get; init; }

	/// <summary>Gets whether to parse the output into structured records using the configured parser.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool ParseOutput { get; init; }

	/// <summary>Gets an explicit template name for parsing; when <see langword="null"/> the template is looked up by platform and command.</summary>
	/// <value>A template name, or <see langword="null"/>.</value>
	public string? TemplateName { get; init; }

	/// <summary>Gets whether a parse failure throws instead of returning the raw output with <see cref="CommandResult.ParseError"/> set.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool ThrowOnParseError { get; init; }

	/// <summary>Gets the most characters of output that may be collected for this command before its end is detected.</summary>
	/// <value>A positive number of characters, or <see langword="null"/> (the default) for <see cref="NetTillerOptions.MaxBufferedOutputLength"/> (16 Mi characters unless configured).</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is less than 1.</exception>
	/// <remarks>
	/// The command fails with a <see cref="DeviceOutputLimitExceededException"/> (whose message never contains any of the output) as soon as the collected output, the echo
	/// of the command included, is longer than this. Raise it for one command whose output is legitimately huge instead of raising the connection-wide
	/// limit; lower it to fail fast on a command that should print little.
	/// </remarks>
	public int? MaxBufferedOutputLength
	{
		get;
		init
		{
			if (value is { } limit)
			{
				ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1, nameof(MaxBufferedOutputLength));
			}

			field = value;
		}
	}

	/// <summary>Gets the texts that mark a reply as failed when its output contains one of them.</summary>
	/// <value>
	/// Non-empty texts, or <see langword="null"/> (the default) or an empty list for none: no reply is then marked as failed. The list is copied when it is assigned, so changing the list that was passed in does not change the options.
	/// </value>
	/// <exception cref="ArgumentException">Thrown when a text is empty.</exception>
	/// <exception cref="ArgumentNullException">Thrown when a text is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// A device that does not like a line usually still answers it with an error text, and the session reads that answer as any other. When the output of a command contains one of these texts, the
	/// <see cref="CommandResult"/> has <see cref="CommandResult.Failed"/> set and <see cref="CommandResult.FailureMatch"/> holds the text that matched; nothing is thrown. When several texts are contained, the
	/// first one in list order is reported.
	/// </para>
	/// <para>
	/// The comparison is ordinal: the characters must be equal, so case and white space matter (list a text twice, in both spellings, to accept both). It runs on the reply after the echo of the command and the trailing prompt were removed as
	/// <see cref="StripCommandEcho"/> and <see cref="StripPrompt"/> say, and before <see cref="NetTillerOptions.RedactCommandOutput"/> masks anything; with <see cref="StripCommandEcho"/> off the echo is part of the text that is searched.
	/// A text is never empty because an empty text would be contained in every reply. The parser (<see cref="ParseOutput"/>) does not run on a failed reply.
	/// </para>
	/// </remarks>
	public IReadOnlyList<string>? FailedWhenContains
	{
		get;
		init
		{
			if (value is null)
			{
				field = null;
			}
			else
			{
				string[] texts = [.. value];
				foreach (string text in texts)
				{
					ArgumentNullException.ThrowIfNull(text, nameof(FailedWhenContains));
					if (text.Length == 0)
					{
						throw new ArgumentException("A failure text must not be empty: an empty text is contained in every reply.", nameof(FailedWhenContains));
					}
				}

				field = Array.AsReadOnly(texts);
			}
		}
	}

	/// <summary>Gets whether a batch of commands ends at the first failed result.</summary>
	/// <value><see langword="false"/> by default: every command of the batch is sent, and the failed ones are marked in their results.</value>
	/// <remarks>
	/// <para>
	/// Applies to <see cref="INetTillerClient.SendCommandsAsync"/>. When it is set, the batch ends after the first result that has <see cref="CommandResult.Failed"/> set: the remaining commands are not sent and the
	/// results of the commands that ran, the failed one last, are returned. A single command (<see cref="DeviceSession.SendCommandAsync"/>, <see cref="INetTillerClient.SendCommandAsync"/>) has no batch to end, so the
	/// flag has no effect there. It has no effect either when <see cref="FailedWhenContains"/> names no text, because no result fails then.
	/// </para>
	/// <para>
	/// A command that throws (a timeout, a lost connection) is not a failed result: the exception ends the batch whatever this flag says, and the results of the earlier commands are not returned.
	/// </para>
	/// </remarks>
	public bool StopOnFailed { get; init; }

	/// <summary>Gets whether to plan the command without sending it.</summary>
	/// <value><see langword="false"/> by default: the command is sent.</value>
	/// <remarks>
	/// <para>
	/// A dry run goes through everything that comes before the first write and stops there. The input checks run, and so does the write gate of the session (<see cref="DeviceConnectionOptions.WriteGate"/>), which is asked about the
	/// command exactly as it is for a real send: a gate that denies the command denies the dry run with the same <see cref="DeviceUnsupportedException"/>, and a command policy of the client (<see cref="ICommandPolicy"/>) refuses it before a
	/// session is opened. Then the call returns. The Enter that finds the prompt is not written, nothing is read, and the command is not typed, so the device sees no text of the caller and the state of the shell does not change.
	/// </para>
	/// <para>
	/// The result has <see cref="CommandResult.IsDryRun"/> set and <see cref="CommandResult.PlannedText"/> holds the text that a real send would have written, which is the text the gate was asked about: the command without the white space at its end
	/// while <see cref="AppendEnter"/> is on, the command as it was passed while it is off, in both cases without the line terminator. The output is empty and no other option that shapes a reply
	/// (<see cref="ParseOutput"/>, <see cref="FailedWhenContains"/>, <see cref="ReplyEndPattern"/>) has any effect.
	/// </para>
	/// <para>
	/// A dry run through the <see cref="INetTillerClient"/> still opens a session: it takes a lease, passes the connection checks, logs in, and enters enable mode when a secret is configured, because the client does that before the
	/// command runs. Those lines are the engine's and not the caller's, so a dry run is no way to avoid the connection itself. The audit records it as a successful operation of its kind, with the count of its commands, and marks the event
	/// (<see cref="AuditEvent.IsDryRun"/>) so that a reader of the trail can tell the plan from a change.
	/// </para>
	/// </remarks>
	public bool DryRun { get; init; }

	/// <summary>Gets what the caller declares about the command, which decides only whether a failure after it was sent can be retried.</summary>
	/// <value><see cref="CommandIntent.MayChange"/> by default.</value>
	/// <remarks>
	/// <para>
	/// With <see cref="CommandIntent.MayChange"/> no failure of the call is retriable (<see cref="NetTillerException.IsRetriable"/>) once the command was written, and in a batch or an operation of the caller's own the same holds for every later failure.
	/// With <see cref="CommandIntent.ReadOnly"/> a failure keeps the retriability of its type, as a failure of a configuration retrieval does: a read that timed out or a closed channel can be tried again. It never turns a reply into a success, and a reply
	/// that stopped at a pager or at a missing-argument question stays not retriable. A value that is neither counts as <see cref="CommandIntent.MayChange"/>.
	/// </para>
	/// <para>
	/// It is a declaration of the caller and is never inferred from the command text. Nothing else reads it: the write gate, a command policy, approvals, redaction and the session record treat the command the same, so a command that is refused is refused whatever it declares.
	/// </para>
	/// </remarks>
	public CommandIntent Intent { get; init; }
}
