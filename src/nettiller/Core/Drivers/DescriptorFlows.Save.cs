// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The part of <see cref="DescriptorFlows"/> that saves the running configuration.
/// </summary>
/// <remarks>
/// <para>
/// A save is judged from its own reply and from nothing else. A reply that matches an error pattern of scope <see cref="ErrorScope.Save"/> is a failure. When the platform declares success markers
/// or an empty reply that means success, the reply must also match one of the markers or be empty, so an unexpected reply is a failure and not a silent pass; a platform that declares neither is judged by
/// its error patterns alone.
/// A pattern of either kind that runs out of match time leaves it unknown whether the configuration was saved: the save command is written already.
/// </para>
/// <para>
/// A flow throws exceptions whose messages are fixed text; none quotes a command or device output.
/// </para>
/// </remarks>
internal static partial class DescriptorFlows
{
	private const string SAVE_ERRORS_MESSAGE = "Saving the configuration failed; the device reported errors.";

	private const string SAVE_NO_SUCCESS_MESSAGE = "Saving the configuration failed; the device did not report success.";

	private const string SAVE_PATTERN_TIMEOUT_MESSAGE = "Regular expression evaluation timed out on the reply to the save command, so it is not known whether the configuration was saved. Verify the device before retrying.";

	/// <summary>Writes the save command and, when the device asks for confirmation, answers it once.</summary>
	/// <param name="context">The context of the session, which is in the mode the save runs in.</param>
	/// <param name="save">The save part of the descriptor.</param>
	/// <param name="command">The save command of the caller; <see langword="null"/> or blank for the one of the descriptor.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>Everything that arrived, and the replies without the echoes and the prompts.</returns>
	/// <exception cref="DeviceReadTimeoutException">A reply did not end within <see cref="TimingSpec.SaveTimeout"/>.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The device sent more than the output limit of the session.</exception>
	internal static async ValueTask<LineReply> SendSaveAsync(DriverContext context, SaveSpec save, string? command, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(save);

		if (save.ProbePromptFirst)
		{
			_ = await context.ProbePromptAsync(cancellationToken).ConfigureAwait(false);
		}

		TimeSpan timeout = context.Descriptor.Timing.SaveTimeout;
		ReadPattern? question = save.Confirm && save.ConfirmPattern is { } pattern ? new ReadPattern { Pattern = pattern, Options = save.ConfirmPatternOptions, Role = ReadPatternRole.Expect } : null;

		LineReply saved = await SendLineAsync(context, string.IsNullOrWhiteSpace(command) ? save.Command : command, question is null ? [] : [question], timeout, cancellationToken).ConfigureAwait(false);
		if (question is null || !ReferenceEquals(saved.Matched, question))
		{
			return saved;
		}

		// The question is no longer a stop: it is answered once, and a device that asks again runs into the timeout.
		await context.WriteLineAsync(save.ConfirmResponse, cancellationToken).ConfigureAwait(false);
		LineReply answered = await ReadReplyAsync(context, save.ConfirmResponse, [], timeout, awaitEcho: false, cancellationToken).ConfigureAwait(false);
		return new LineReply(saved.Text + answered.Text, saved.Reply + answered.Reply, answered.Matched);
	}

	/// <summary>Judges the reply to a save.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="save">The save part of the descriptor.</param>
	/// <param name="line">The save command that was sent.</param>
	/// <param name="reply">The reply alone.</param>
	/// <param name="output">Everything that arrived, for the exception.</param>
	/// <exception cref="DeviceConfigException">Thrown when the reply matches an error pattern of the save, or the platform declares markers of success and the reply holds none.</exception>
	/// <exception cref="DeviceReadException">Thrown when an error pattern or a success pattern runs out of match time on the reply; <see cref="NetTillerException.IsRetriable"/> is <see langword="false"/>.</exception>
	internal static void JudgeSave(DriverContext context, SaveSpec save, string line, string reply, string output)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(save);

		string errors = DescriptorErrors.Combine(context.Descriptor, ErrorScope.Save);
		bool judged = save.SuccessPatterns.Count > 0 || save.EmptyReplyIsSuccess;
		Match? match;
		bool refused;
		try
		{
			match = errors.Length > 0 ? context.Pattern(errors, RegexOptions.Multiline).Match(reply) : null;
			refused = match is not { Success: true } && judged && !IsSuccess(context, reply, save.SuccessPatterns, save.EmptyReplyIsSuccess);
		}
		catch (RegexMatchTimeoutException ex)
		{
			// The save command is written already, so a pattern that ran out of time is a read that failed: it says nothing about the save, and repeating the call is not known to be safe.
			throw new DeviceReadException(SAVE_PATTERN_TIMEOUT_MESSAGE, ex) { IsRetriable = false };
		}

		if (match is { Success: true })
		{
			throw new DeviceConfigException(SAVE_ERRORS_MESSAGE)
			{
				Command = context.Scrub(line),
				MatchedError = context.ScrubMatched(match.Value, output, PositionOf(reply, match.Index, output)),
				Output = context.ScrubReply(output),
			};
		}

		if (refused)
		{
			throw new DeviceConfigException(SAVE_NO_SUCCESS_MESSAGE)
			{
				Command = context.Scrub(line),
				Output = context.ScrubReply(output),
			};
		}
	}
}
