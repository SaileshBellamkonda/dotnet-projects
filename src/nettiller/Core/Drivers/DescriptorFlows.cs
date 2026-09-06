// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The flows a <see cref="PlatformDescriptor"/> describes, written once against a <see cref="DriverContext"/>: prepare the session, change modes, and clean up.
/// </summary>
/// <remarks>
/// <para>
/// A flow throws exceptions whose messages are fixed text; none quotes a command, a prompt, or device output.
/// </para>
/// </remarks>
internal static partial class DescriptorFlows
{
	private const string STARTING_UP_MESSAGE = "The device reports that it is still starting and did not open the session. Try again later.";

	/// <summary>Determines whether a mode is one in which the session has privileges: the enable mode, or a configuration mode entered from it.</summary>
	/// <param name="mode">The mode.</param>
	/// <returns><see langword="true"/> for the enable, configuration, and candidate modes.</returns>
	internal static bool IsPrivileged(PlatformMode mode) => mode is PlatformMode.Enable or PlatformMode.Config or PlatformMode.Candidate;

	/// <summary>Prepares a session after its login: waits for the first prompt, learns the base prompt, and runs the setup steps.</summary>
	/// <param name="context">The context of the session, which has already written one Enter.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that completes when the session is ready for commands.</returns>
	/// <exception cref="DeviceReadTimeoutException">The first prompt, or the reply to a setup step that is not optional, did not arrive in time.</exception>
	/// <exception cref="DevicePromptNotFoundException">No base prompt could be learned.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The device sent more than the output limit of the session.</exception>
	internal static async ValueTask PrepareAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		bool afterSetup = context.Descriptor.Prompt.BasePromptAfterSetup;
		await ReadFirstPromptAsync(context, cancellationToken).ConfigureAwait(false);
		if (!afterSetup)
		{
			_ = await context.RebasePromptAsync(cancellationToken).ConfigureAwait(false);
		}

		await RunSetupAsync(context, cancellationToken).ConfigureAwait(false);
		if (afterSetup)
		{
			_ = await context.RebasePromptAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Pairs the read pattern of each question with the question, so that the pattern a read matched leads back to the question it asked.</summary>
	/// <typeparam name="T">The kind of question.</typeparam>
	/// <param name="questions">The questions, in the order their patterns are tried: where two wordings match at the same place, the read takes the one listed first.</param>
	/// <param name="patternOf">Gives the regular expression of a question and the options it is evaluated with.</param>
	/// <param name="settle">The quiet period after a match of the patterns, or <see langword="null"/> for the settle time of the read.</param>
	/// <returns>The questions by their patterns. The patterns are compared by reference and enumerate in the order of <paramref name="questions"/>.</returns>
	internal static Dictionary<ReadPattern, T> QuestionMap<T>(IEnumerable<T> questions, Func<T, (string Pattern, RegexOptions Options)> patternOf, TimeSpan? settle = null)
	{
		ArgumentNullException.ThrowIfNull(questions);
		ArgumentNullException.ThrowIfNull(patternOf);

		Dictionary<ReadPattern, T> map = new(ReferenceEqualityComparer.Instance);
		foreach (T question in questions)
		{
			(string pattern, RegexOptions options) = patternOf(question);
			map.Add(new ReadPattern { Pattern = pattern, Options = options, Role = ReadPatternRole.Expect, Settle = settle }, question);
		}

		return map;
	}

	/// <summary>Enters the enable mode, typing the privileged-mode secret once when the device asks for it.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="command">The command to enter with, or <see langword="null"/> for the one of the descriptor.</param>
	/// <param name="failureMessage">The message of the failure when the device does not grant the mode.</param>
	/// <param name="probeAfter">Whether the mode is judged on a prompt the device is asked for at the end; otherwise the prompt that ended the last read is the answer.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The device output; empty when the session was already privileged or the platform has no enable mode.</returns>
	/// <remarks>A device that asks for the secret again has refused it. Then, and when the session has no secret to answer with, the flow leaves the question with the interrupt sequence of the terminal before it fails, so that the next command is not taken for a secret. When no prompt comes back, the session is given up and nothing more is written. A question behind a notice of <see cref="EnableSpec.NoticePattern"/> is left the same way, without any answer.</remarks>
	/// <exception cref="DeviceModeException">The device refused: it asked for the secret again, answered with a message and the prompt it had, or is not privileged at the end; or it printed the notice of <see cref="EnableSpec.NoticePattern"/>, and then the message is <see cref="EnableSpec.NoticeMessage"/>.</exception>
	/// <exception cref="DeviceAuthenticationException">The device asked for a secret the session does not have.</exception>
	/// <exception cref="DeviceReadTimeoutException">Neither a question nor the prompt of a privileged mode arrived in time.</exception>
	internal static async ValueTask<string> EnterEnableAsync(DriverContext context, string? command, string failureMessage, bool probeAfter, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		PlatformDescriptor descriptor = context.Descriptor;
		if (descriptor.Enable is not { } enable || IsPrivileged(await context.ProbePromptAsync(cancellationToken).ConfigureAwait(false)))
		{
			return string.Empty;
		}

		string entry = command ?? enable.Command;
		ReadPattern? question = enable.SecretPattern is { } pattern ? new ReadPattern { Pattern = pattern, Options = enable.SecretPatternOptions, Role = ReadPatternRole.Expect } : null;
		DriverRead read = new() { Patterns = question is null ? [] : [question], EndsAtPrompt = true };
		Regex? notice = enable.NoticePattern is { } warning ? context.Pattern(warning, enable.NoticePatternOptions) : null;

		await context.WriteLineAsync(entry, cancellationToken).ConfigureAwait(false);

		StringBuilder output = new();
		bool typed = false;
		while (true)
		{
			DriverReadResult reply = await context.ReadUntilAsync(read, cancellationToken).ConfigureAwait(false);
			RequireComplete(context, reply);
			output.Append(reply.Text);

			// Looked for in all that arrived since the command: the notice can come in pieces, ahead of the question it warns about. That question gets no answer at all.
			if (notice?.IsMatch(output.ToString()) is true)
			{
				await LeaveSecretQuestionAsync(context, cancellationToken).ConfigureAwait(false);
				throw EnableRefused(enable.NoticeMessage!);
			}

			if (question is not null && ReferenceEquals(reply.Matched, question))
			{
				// A secret is typed once: a device that asks again has refused it, and another try could lock the account.
				if (typed)
				{
					await LeaveSecretQuestionAsync(context, cancellationToken).ConfigureAwait(false);
					throw EnableRefused(failureMessage);
				}

				try
				{
					await context.WriteSecretAsync(DriverSecret.PrivilegedModeSecret, cancellationToken).ConfigureAwait(false);
				}
				catch (DeviceAuthenticationException)
				{
					// There is no secret to type, and the question is still open.
					await LeaveSecretQuestionAsync(context, cancellationToken).ConfigureAwait(false);
					throw;
				}

				typed = true;
				continue;
			}

			// A prompt is read without the blanks around it, so an indented line of a notice that ends in a prompt character reads like a privileged prompt. Until the secret is typed, the rule of the mode therefore
			// has to match the line as it arrived. Where a prompt keeps its name across the modes, a line without the name is no prompt either.
			if (IsPrivileged(context.Mode)
				&& (typed || question is null || ShowsEnableMode(context, reply.Text))
				&& (descriptor.Prompt.RebaseOnModeChange || HoldsBasePrompt(context, reply.Text)))
			{
				break;
			}

			// Anything else that ends like a prompt (a line of a notice, the old prompt drawn again) says nothing, so the read goes on until the device does or the time runs out.
			if (IsRefusal(context, reply.Text, entry, typed))
			{
				throw EnableRefused(failureMessage);
			}
		}

		PlatformMode mode = context.Mode;
		if (probeAfter)
		{
			if (descriptor.Prompt.RebaseOnModeChange)
			{
				_ = await context.RebasePromptAsync(cancellationToken).ConfigureAwait(false);
			}

			mode = await context.ProbePromptAsync(cancellationToken).ConfigureAwait(false);
		}

		return IsPrivileged(mode) ? output.ToString() : throw EnableRefused(failureMessage);
	}

	/// <summary>Leaves the enable mode.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The device output; empty when the session was not privileged or the platform has no enable mode.</returns>
	/// <exception cref="DeviceModeException">Thrown when the session is still privileged after the exit command.</exception>
	internal static async ValueTask<string> ExitEnableAsync(DriverContext context, CancellationToken cancellationToken)
	{
		PlatformDescriptor descriptor = context.Descriptor;
		if (descriptor.Enable is not { } enable || !IsPrivileged(await context.ProbePromptAsync(cancellationToken).ConfigureAwait(false)))
		{
			return string.Empty;
		}

		await context.WriteLineAsync(enable.ExitCommand, cancellationToken).ConfigureAwait(false);
		DriverReadResult left = await context.ReadUntilPromptAsync(cancellationToken).ConfigureAwait(false);
		RequireComplete(context, left);

		if (descriptor.Prompt.RebaseOnModeChange)
		{
			_ = await context.RebasePromptAsync(cancellationToken).ConfigureAwait(false);
		}

		if (IsPrivileged(await context.ProbePromptAsync(cancellationToken).ConfigureAwait(false)))
		{
			throw new DeviceModeException(ModeFailureMessages.EXIT_ENABLE_FAILED_MESSAGE);
		}

		return left.Text;
	}

	/// <summary>Enters the configuration mode.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="command">The command to enter with, or <see langword="null"/> for the one of the descriptor.</param>
	/// <param name="enableFailureMessage">The message of the failure on a platform whose configuration mode is the enable mode.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The device output; empty when the session was already in the mode or the platform has none.</returns>
	/// <exception cref="DeviceModeException">The device did not enter the mode, or kept lines of an earlier session that could not be discarded.</exception>
	internal static async ValueTask<string> EnterConfigAsync(DriverContext context, string? command, string enableFailureMessage, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (context.Descriptor.Config is not { } config)
		{
			return string.Empty;
		}

		if (config.IsEnableMode)
		{
			return await EnterEnableAsync(context, command, enableFailureMessage, probeAfter: true, cancellationToken).ConfigureAwait(false);
		}

		if (await context.ProbePromptAsync(cancellationToken).ConfigureAwait(false) == config.TargetMode)
		{
			return string.Empty;
		}

		DriverRead read = ModeReplyRead(context, config.EnterExpect, config.EnterExpectOptions);
		await context.WriteLineAsync(command ?? config.EnterCommand, cancellationToken).ConfigureAwait(false);
		DriverReadResult reply = await context.ReadUntilAsync(read, cancellationToken).ConfigureAwait(false);
		RequireComplete(context, reply);

		if (await ModeAfterCommandAsync(context, reply, cancellationToken).ConfigureAwait(false) != config.TargetMode)
		{
			throw new DeviceModeException(ModeFailureMessages.ENTER_CONFIG_FAILED_MESSAGE) { Kind = DeviceModeKind.Config };
		}

		return reply.Text + await DiscardOnEntryAsync(context, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Leaves the configuration mode.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <param name="modeKnown">Whether the caller has just read the prompt, so that the mode is taken from it and not asked again.</param>
	/// <returns>The device output; empty when the session was not in the mode, the platform has none, or the session logged in to it.</returns>
	/// <exception cref="DeviceModeException">The session is still in the mode, the device refused to leave and no answer is known, or uncommitted lines could not be discarded.</exception>
	internal static async ValueTask<string> ExitConfigAsync(DriverContext context, CancellationToken cancellationToken, bool modeKnown = false)
	{
		ArgumentNullException.ThrowIfNull(context);

		PlatformDescriptor descriptor = context.Descriptor;
		if (descriptor.Config is not { } config)
		{
			return string.Empty;
		}

		if (config.IsEnableMode)
		{
			// Leaving a shell that was privileged at login would end the login itself.
			return IsPrivileged(context.InitialMode) ? string.Empty : await ExitEnableAsync(context, cancellationToken).ConfigureAwait(false);
		}

		PlatformMode mode = modeKnown ? context.Mode : await context.ProbePromptAsync(cancellationToken).ConfigureAwait(false);
		if (mode != config.TargetMode)
		{
			return string.Empty;
		}

		StringBuilder output = new(await DiscardOnExitAsync(context, cancellationToken).ConfigureAwait(false));

		Regex? refusal = config.ExitRefusalPattern is { } pattern ? context.Pattern(pattern, RegexOptions.None) : null;
		DriverRead read = ModeReplyRead(context, config.ExitExpect, config.ExitExpectOptions, config.ExitRefusalPattern);
		if (config.ExitTimeoutDefersToModeCheck)
		{
			read = read with { Timeout = descriptor.Timing.PromptTotalWait, ThrowOnTimeout = false };
		}

		await context.WriteLineAsync(config.ExitCommand, cancellationToken).ConfigureAwait(false);
		DriverReadResult reply = await context.ReadUntilAsync(read, cancellationToken).ConfigureAwait(false);
		RequireComplete(context, reply);
		output.Append(reply.Text);

		// Judged on the text of the reply: a device may draw its prompt again before it says why it stays, and that prompt then ends the read.
		if (refusal?.IsMatch(reply.Text) is true)
		{
			string answer = config.ExitRefusalCommand is { Length: > 0 } known
				? known
				: throw new DeviceModeException("The device refused to leave configuration mode and no command to answer the refusal is known.") { Kind = DeviceModeKind.Config };
			await context.WriteLineAsync(answer, cancellationToken).ConfigureAwait(false);
			reply = await context.ReadUntilAsync(read, cancellationToken).ConfigureAwait(false);
			RequireComplete(context, reply);
			output.Append(reply.Text);
		}

		if (await ModeAfterCommandAsync(context, reply, cancellationToken).ConfigureAwait(false) == config.TargetMode)
		{
			throw new DeviceModeException(ModeFailureMessages.EXIT_CONFIG_FAILED_MESSAGE) { Kind = DeviceModeKind.Config };
		}

		return output.ToString();
	}

	/// <summary>Ends the session on the device: leaves the configuration mode when the session is in it, and writes the logout command.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that completes when the logout was written.</returns>
	/// <remarks>Nothing is committed. A failure to leave the mode is logged and does not keep the logout from being written; a cancellation is not caught.</remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Leaving a mode at close is best effort; the logout and the close of the transport must follow.")]
	internal static async ValueTask CleanupAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		PlatformDescriptor descriptor = context.Descriptor;
		if (descriptor.Config is { } config && !(config.IsEnableMode && IsPrivileged(context.InitialMode)))
		{
			try
			{
				await LeaveModeForCloseAsync(context, config, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is not OperationCanceledException)
			{
				NetTillerLog.IgnoredFailure(context.Logger, ex, descriptor.Name);
			}
		}

		if (descriptor.Terminal.LogoutCommand is { Length: > 0 } logout)
		{
			await context.WriteLineAsync(logout, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Fails a read that reached the output limit: a flow never draws a conclusion from truncated text.</summary>
	/// <param name="context">The context of the session, which knows the limit that applied.</param>
	/// <param name="result">The result of a read.</param>
	/// <exception cref="DeviceOutputLimitExceededException">Thrown when the read was truncated; it names the limit of the session.</exception>
	internal static void RequireComplete(DriverContext context, DriverReadResult result)
	{
		if (result.Truncated)
		{
			throw context.LimitExceeded();
		}
	}

	// The text a device that is still starting puts in place of its first prompt, or null for a platform that has none.
	private static ReadPattern? StartingUpOf(PromptSpec prompt) =>
		prompt.StartingUpPattern is { } pattern ? new ReadPattern { Pattern = pattern, Options = prompt.StartingUpPatternOptions, Role = ReadPatternRole.Refusal } : null;

	// Nothing was asked of the device yet, so it is as it was; the failure is retriable by its type.
	private static DeviceConnectionException StartingUp() => new(STARTING_UP_MESSAGE) { DeviceStateImpact = DeviceStateImpact.None };

	// The wait for the first prompt. A platform can put a question in front of it; each question is answered once, so one that comes back runs into the timeout.
	private static async ValueTask ReadFirstPromptAsync(DriverContext context, CancellationToken cancellationToken)
	{
		Dictionary<ReadPattern, StartupQuestion> unanswered = QuestionMap(context.Descriptor.Prompt.StartupQuestions, static question => (question.Pattern, question.Options));
		ReadPattern? startingUp = StartingUpOf(context.Descriptor.Prompt);
		while (true)
		{
			DriverReadResult read = await context.ReadUntilAsync(
				new DriverRead { Patterns = startingUp is null ? [.. unanswered.Keys] : [startingUp, .. unanswered.Keys], EndsAtPrompt = true, Timeout = context.Descriptor.Timing.PreparationTimeout },
				cancellationToken).ConfigureAwait(false);
			RequireComplete(context, read);
			if (startingUp is not null && ReferenceEquals(read.Matched, startingUp))
			{
				throw StartingUp();
			}

			if (read.Matched is null || !unanswered.Remove(read.Matched, out StartupQuestion? question))
			{
				return;
			}

			await context.WriteLineAsync(question.Answer, cancellationToken).ConfigureAwait(false);
		}
	}

	private static DeviceModeException EnableRefused(string message) => new(message) { Kind = DeviceModeKind.Enable };

	// Interrupts a secret question that gets no answer and reads up to the prompt. A device that takes its time after a refusal gets the whole read timeout of the session.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Leaving the question is best effort; the refusal of the mode is the failure to report.")]
	private static async ValueTask LeaveSecretQuestionAsync(DriverContext context, CancellationToken cancellationToken)
	{
		try
		{
			await context.WriteAsync(context.Descriptor.Terminal.InterruptSequence, cancellationToken).ConfigureAwait(false);
			DriverReadResult reply = await context.ReadUntilAsync(DriverRead.ToPrompt() with { ThrowOnTimeout = false }, cancellationToken).ConfigureAwait(false);
			if (!reply.TimedOut && !reply.Truncated)
			{
				return;
			}
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			NetTillerLog.IgnoredFailure(context.Logger, ex, context.Descriptor.Name);
		}

		context.AbandonShell();
	}

	// Whether a rule of the platform for the privileged mode matches the last line of a reply as it arrived.
	private static bool ShowsEnableMode(DriverContext context, string reply)
	{
		string line = reply[(reply.LastIndexOf('\n') + 1)..];
		return context.Descriptor.Prompt.Modes.Any(rule => rule.Mode == PlatformMode.Enable && context.Pattern(rule.Pattern, rule.Options).IsMatch(line));
	}

	// Whether the last line of a reply holds the base prompt.
	private static bool HoldsBasePrompt(DriverContext context, string reply) =>
		reply.AsSpan(reply.LastIndexOf('\n') + 1).Contains(context.BasePrompt, StringComparison.Ordinal);

	// A refusal is the prompt of this device again, either after the secret or with a message in front of it. The echo of the command alone is no message.
	private static bool IsRefusal(DriverContext context, string reply, string command, bool secretTyped) =>
		HoldsBasePrompt(context, reply)
		&& (secretTyped || reply.Split('\n').SkipLast(1).Any(line => !string.IsNullOrWhiteSpace(line) && !line.Contains(command.Trim(), StringComparison.Ordinal)));

	// The read of the reply to a mode command. An expected text of the descriptor is all that ends it, besides a refusal: a prompt without that text says nothing. An expected text that is the prompt pattern of
	// the platform is a prompt, and is taken as one, because only a prompt tells the mode.
	private static DriverRead ModeReplyRead(DriverContext context, string? expect, RegexOptions options, string? refusal = null)
	{
		PromptSpec prompt = context.Descriptor.Prompt;
		List<ReadPattern> patterns = [];
		if (expect is not null)
		{
			bool isPrompt = string.Equals(expect, prompt.Pattern, StringComparison.Ordinal) && options == prompt.PatternOptions;
			patterns.Add(new ReadPattern { Pattern = expect, Options = options, Role = isPrompt ? ReadPatternRole.Prompt : ReadPatternRole.Expect });
		}

		if (refusal is not null)
		{
			patterns.Add(new ReadPattern { Pattern = refusal, Role = ReadPatternRole.Refusal });
		}

		return new DriverRead { Patterns = patterns, EndsAtPrompt = expect is null };
	}

	// The mode after a mode command. The prompt that ended the reply is believed only on a platform that says so, and only when it had a quiet window to be drawn again or carries the mark of uncommitted lines.
	private static async ValueTask<PlatformMode> ModeAfterCommandAsync(DriverContext context, DriverReadResult reply, CancellationToken cancellationToken)
	{
		PlatformDescriptor descriptor = context.Descriptor;
		if (descriptor.Prompt.RebaseOnModeChange)
		{
			return await context.RebasePromptAsync(cancellationToken).ConfigureAwait(false);
		}

		bool settled = context.ReadSettle >= descriptor.Timing.ModeCheckSettle || descriptor.Commit.DirtyPattern is not null;
		return descriptor.Prompt.TrustsReplyPrompt && settled && reply.Matched?.Role == ReadPatternRole.Prompt
			? context.Mode
			: await context.ProbePromptAsync(cancellationToken).ConfigureAwait(false);
	}

	// Asks where the session is, unless the last prompt still shows a base mode, and leaves the configuration mode when the session is in it.
	private static async ValueTask LeaveModeForCloseAsync(DriverContext context, ConfigSpec config, CancellationToken cancellationToken)
	{
		PlatformMode leave = config.IsEnableMode ? PlatformMode.Enable : config.TargetMode;
		if (context.PromptIsCurrent && context.Mode is PlatformMode.User or PlatformMode.Enable && context.Mode != leave)
		{
			return;
		}

		if (await context.ProbePromptAsync(cancellationToken).ConfigureAwait(false) == leave)
		{
			_ = await ExitConfigAsync(context, cancellationToken, modeKnown: context.Descriptor.Prompt.TrustsReplyPrompt).ConfigureAwait(false);
		}
	}

	private static async ValueTask RunStepAsync(DriverContext context, SetupStep step, CancellationToken cancellationToken)
	{
		TimingSpec timing = context.Descriptor.Timing;
		TimeSpan timeout = step.Timeout ?? timing.PreparationTimeout;

		try
		{
			await context.WriteLineAsync(step.Command, cancellationToken).ConfigureAwait(false);

			if (step.VerifyEcho)
			{
				// The echo only synchronizes on the command: the read of the reply settles, once, for the step.
				RequireComplete(context, await context.ReadUntilAsync(EchoOf(step.Command, timeout, context.Descriptor.Prompt.LogMessagePattern), cancellationToken).ConfigureAwait(false));
			}

			DriverRead reply = step.Expect is { } expect
				? new DriverRead { Patterns = [new ReadPattern { Pattern = expect, Options = step.ExpectOptions, Role = ReadPatternRole.Expect }], Timeout = timeout, Settle = step.Settle }
				: new DriverRead { EndsAtPrompt = true, Timeout = timeout, Settle = step.Settle };
			RequireComplete(context, await context.ReadUntilAsync(reply, cancellationToken).ConfigureAwait(false));
		}
		catch (DeviceReadTimeoutException) when (step.Optional)
		{
			// The step is optional because some devices of the platform do not answer it: the session goes on without the answer.
		}

		if (step.RefreshPrompt)
		{
			_ = await context.RebasePromptAsync(cancellationToken).ConfigureAwait(false);
		}
	}
}
