// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// The description of the platform that the Acme driver serves: three modes (user, privileged, configuration), a candidate configuration that a commit applies, a save that asks a question, a login dialog with a
/// question of its own, and two detection signatures that rank as the cross-package contract says.
/// </summary>
/// <remarks>The platform is written from the public surface of NetTiller.Core only; nothing here is a copy of a built-in platform.</remarks>
internal static class AcmePlatform
{
	/// <summary>The name of the platform, which is the key of its driver.</summary>
	internal const string NAME = "acme_cli";

	/// <summary>The prompt of the user mode.</summary>
	internal const string USER_PROMPT = "acme>";

	/// <summary>The prompt of the privileged mode.</summary>
	internal const string ENABLE_PROMPT = "acme#";

	/// <summary>The prompt of the configuration mode.</summary>
	internal const string CONFIG_PROMPT = "acme(cfg)#";

	/// <summary>The question the device asks for a save.</summary>
	internal const string SAVE_QUESTION = "Overwrite the startup configuration? [y/n] ";

	/// <summary>The command that shows the version, which the detection signatures read.</summary>
	internal const string VERSION_COMMAND = "show version";

	/// <summary>Gets the description of the platform.</summary>
	/// <value>An immutable descriptor that validates clean.</value>
	internal static PlatformDescriptor Descriptor { get; } = new()
	{
		Name = NAME,
		ConfigFamily = ConfigFamilyId.FromName(AcmeConfigData.FAMILY),
		AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog],
		DialogLogin = new DialogLoginSpec(),
		Terminal = new TerminalSpec { LogoutCommand = "logout" },
		Prompt = new PromptSpec
		{
			Terminators = ["#", ">"],
			Modes =
			[
				new ModeRule { Mode = PlatformMode.Config, Pattern = @"\(cfg\)#[ \t]*\z" },
				new ModeRule { Mode = PlatformMode.Enable, Pattern = @"#[ \t]*\z" },
				new ModeRule { Mode = PlatformMode.User, Pattern = @">[ \t]*\z" },
			],
		},
		Setup = [new SetupStep { Command = "terminal length 0", Role = SetupStepRole.Paging }],
		Enable = new EnableSpec { Command = "enable", SecretPattern = @"password:[ \t]*\z", ExitCommand = "disable" },
		Config = new ConfigSpec { EnterCommand = "configure", ExitCommand = "exit" },
		ErrorPatterns =
		[
			new ErrorPattern { Pattern = "^% Error", Options = RegexOptions.Multiline, Origin = PatternOrigin.Capture, Source = "the scripted Acme device" },
		],
		Commit = new CommitSpec
		{
			Model = CommitModel.Candidate,
			Lifetime = CandidateLifetime.Session,
			Reject = RejectModel.KeepsAccepted,
			DiscardOnExit = true,
			Command = "commit",
			Features = CommitFeatures.Comment | CommitFeatures.Confirmed,
			CommentTemplate = "commit comment \"" + CommitSpec.COMMENT_TOKEN + "\"",
			CommentRejectedCharacters = "\"",
			ConfirmedTemplate = "commit trial " + CommitSpec.DELAY_TOKEN,
			ConfirmUnit = ConfirmUnit.Seconds,
			ConfirmedSuccessPatterns = ["trial commit started"],
			SuccessPatterns = ["commit complete"],
		},
		Save = new SaveSpec
		{
			Command = "save",
			RunsIn = PlatformMode.Config,
			Confirm = true,
			ConfirmPattern = @"\[y/n\][ \t]*\z",
			ConfirmResponse = "Y",
			SuccessPatterns = ["(?m)^saved"],
		},
		Timing = new TimingSpec { SetupSettle = TimeSpan.Zero, ModeCheckSettle = TimeSpan.Zero },
		Detection =
		[
			new DetectionSignature { Command = VERSION_COMMAND, Pattern = "Acme CLI", Priority = DetectionSignature.SPECIFIC_PRIORITY },
			new DetectionSignature { Command = VERSION_COMMAND, Pattern = "Acme", Priority = DetectionSignature.SHARED_PRIORITY },
		],
	};
}

/// <summary>
/// The driver of the Acme platform, a driver of a package outside NetTiller: it derives from <see cref="DeviceDriver"/> and uses only what the public surface offers a driver author, so every member it overrides or calls
/// is a member that a third party can override or call without an <c>InternalsVisibleTo</c> grant.
/// </summary>
/// <remarks>
/// <para>
/// The driver proves the authoring surface one use at a time. It runs a commit plan of its own (<see cref="CommitPlan"/>, <see cref="CommitPlanAsync"/>) and a commit that the session admits as any other commit
/// (<see cref="DeviceDriver.CommitWithAsync"/>); it says how many lines a device holds after a rejection (<see cref="RetainedLineCountAfterRejection"/> with <see cref="RejectedSend"/> and <see cref="RejectionCleanup"/>);
/// it logs in with a dialog and prepares the session with the flows of the facade; it enters the privileged mode with a message of its own; and it saves with an answer (<see cref="SaveWithAnswerAsync"/>).
/// </para>
/// </remarks>
internal sealed class AcmeDriver : DeviceDriver
{
	/// <summary>The answer the device gets to the tenant question of its login.</summary>
	internal const string TENANT = "lab";

	/// <summary>The message of the exception thrown when the device refused the enable secret.</summary>
	internal const string ENABLE_REFUSED_MESSAGE = "The Acme device refused the enable secret.";

	private static readonly SetupStep[] _widthSteps = [new SetupStep { Command = "terminal width 200" }];

	private static readonly AcmeLoginQuestion[] _loginQuestions =
	[
		new AcmeLoginQuestion(@"tenant:[ \t]*\z", AcmeLoginAnswer.Tenant),
		new AcmeLoginQuestion(@"username:[ \t]*\z", AcmeLoginAnswer.UserName),
		new AcmeLoginQuestion(@"password:[ \t]*\z", AcmeLoginAnswer.Password),
	];

	/// <summary>Initializes a new instance of the <see cref="AcmeDriver"/> class.</summary>
	internal AcmeDriver()
		: base(AcmePlatform.Descriptor)
	{
	}

	/// <inheritdoc/>
	protected override string EnableFailureMessage => ENABLE_REFUSED_MESSAGE;

	/// <summary>Commits the candidate configuration with a label that the device keeps beside the commit.</summary>
	/// <param name="session">The session.</param>
	/// <param name="label">The label: one word.</param>
	/// <param name="comment">The comment of the commit, which the write gate is asked about, or <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the output of the commit.</returns>
	/// <exception cref="ArgumentException">The comment cannot be placed on the commit; nothing was sent.</exception>
	internal Task<string> CommitLabelledAsync(DeviceSession session, string label, string? comment, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentException.ThrowIfNullOrWhiteSpace(label);

		CommitSpec spec = Descriptor.Commit;
		if (spec.CommentProblem(comment) is { } problem)
		{
			throw new ArgumentException(problem, nameof(comment));
		}

		CommitPlan plan = PlanOf(spec, "commit label " + label, CommitVariant.Plain, ReadBudget(Descriptor.Timing.CommitTimeout), spec.SuccessPatterns, spec.EmptyReplyIsSuccess, spec.Questions);
		CommitDetail detail = new() { Label = label };
		return CommitWithAsync(session, (context, token) => CommitPlanAsync(context, plan, token), comment, detail, cancellationToken);
	}

	/// <summary>Enters the privileged mode through the hook of the driver, run under the rules of the session.</summary>
	/// <param name="session">The session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the device output; empty when the session was already privileged.</returns>
	/// <exception cref="DeviceModeException">The device did not become privileged; the message is the one of the platform.</exception>
	internal Task<string> EnableAsync(DeviceSession session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);

		return RunDriverAsync(session, (context, token) => EnterEnableAsync(context, null, token), cancellationToken);
	}

	/// <summary>Enters the privileged mode through the flow of the facade with a command and a probe setting that the caller names, run under the rules of the session.</summary>
	/// <param name="session">The session.</param>
	/// <param name="command">The command that enters the mode, or <see langword="null"/> for the one of the description.</param>
	/// <param name="probeAfter"><see langword="true"/> to find the prompt again at the end of the flow; <see langword="false"/> to go by the prompt that ended the last read.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the device output; empty when the session was already privileged.</returns>
	/// <exception cref="DeviceModeException">The device did not become privileged; the message is the one of the platform.</exception>
	internal static Task<string> EnableWithAsync(DeviceSession session, string? command, bool probeAfter, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);

		return RunDriverAsync(session, (context, token) => EnterEnableAsync(context, command, ENABLE_REFUSED_MESSAGE, probeAfter, token), cancellationToken);
	}

	/// <summary>Runs one line through the facade of the driver and returns everything that arrived.</summary>
	/// <param name="session">The session.</param>
	/// <param name="line">The line.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the echo, the reply and the prompt.</returns>
	internal static Task<string> SendAsync(DeviceSession session, string line, CancellationToken cancellationToken = default) =>
		SendAsync(session, line, [], timeout: null, forceEcho: false, cancellationToken);

	/// <summary>Runs one line through the facade of the driver with the stops, the wait and the echo setting that the caller names, and returns everything that arrived.</summary>
	/// <param name="session">The session.</param>
	/// <param name="line">The line.</param>
	/// <param name="stops">The patterns, besides the prompt, that end the read of the reply.</param>
	/// <param name="timeout">The time the reply may take, or <see langword="null"/> for the read timeout of the session.</param>
	/// <param name="forceEcho">Whether the echo is read although the connection does not verify it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the echo, the reply and what ended the read.</returns>
	internal static Task<string> SendAsync(DeviceSession session, string line, IReadOnlyList<ReadPattern> stops, TimeSpan? timeout, bool forceEcho, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);

		return RunDriverAsync(session, (context, token) => SendLineAsync(context, line, stops, timeout, forceEcho, token), cancellationToken);
	}

	/// <summary>Runs the setup steps of the description through the facade, under the rules of the session.</summary>
	/// <param name="session">The session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the last step is done.</returns>
	internal static Task RunDescriptionStepsAsync(DeviceSession session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);

		return RunDriverAsync(session, async (context, token) =>
		{
			await RunSetupAsync(context, token).ConfigureAwait(false);
			return true;
		}, cancellationToken);
	}

	/// <summary>Runs the steps that the platform keeps of its own through the facade, under the rules of the session.</summary>
	/// <param name="session">The session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the last step is done.</returns>
	internal static Task RunPlatformStepsAsync(DeviceSession session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);

		return RunDriverAsync(session, async (context, token) =>
		{
			await RunStepsAsync(context, _widthSteps, token).ConfigureAwait(false);
			return true;
		}, cancellationToken);
	}

	/// <summary>Runs an operation under the rules of the session that fails when the token it is given is cancelled, to see whether the wrapper hands the token to the operation.</summary>
	/// <param name="session">The session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns <see langword="true"/> when the token was not cancelled.</returns>
	/// <exception cref="OperationCanceledException">The token the operation was given is cancelled.</exception>
	internal static Task<bool> ObserveTokenAsync(DeviceSession session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);

		return RunDriverAsync(
			session,
			static (_, token) =>
			{
				token.ThrowIfCancellationRequested();
				return ValueTask.FromResult(true);
			},
			cancellationToken);
	}

	/// <summary>Builds the read of the echo of a line through the facade.</summary>
	/// <param name="line">The line.</param>
	/// <param name="timeout">The time the echo may take, or <see langword="null"/> for the read timeout of the session.</param>
	/// <returns>The read.</returns>
	internal static DriverRead EchoReadOf(string line, TimeSpan? timeout) => EchoOf(line, timeout);

	/// <summary>Pairs the patterns of questions with the questions through the facade; each question is a regular expression of its own.</summary>
	/// <param name="questions">The questions.</param>
	/// <param name="settle">The quiet period after a match, or <see langword="null"/> for the settle time of the read.</param>
	/// <returns>The questions by their patterns.</returns>
	internal static Dictionary<ReadPattern, string> QuestionsOf(IEnumerable<string> questions, TimeSpan? settle) => QuestionMap(questions, static question => (question, RegexOptions.None), settle);

	/// <summary>Builds a commit plan from the commit part of a description through the facade.</summary>
	/// <param name="spec">The commit part.</param>
	/// <param name="line">The commit line.</param>
	/// <param name="variant">What kind of commit the line is.</param>
	/// <param name="timeout">The wait for each reply.</param>
	/// <param name="successPatterns">The markers of success.</param>
	/// <param name="emptyReplyIsSuccess">Whether an empty reply is a success.</param>
	/// <param name="questions">The questions the commit may ask.</param>
	/// <returns>The plan.</returns>
	internal static CommitPlan PlanFrom(CommitSpec spec, string line, CommitVariant variant, TimeSpan timeout, IReadOnlyList<string> successPatterns, bool emptyReplyIsSuccess, IReadOnlyList<CommitQuestion> questions) =>
		PlanOf(spec, line, variant, timeout, successPatterns, emptyReplyIsSuccess, questions);

	/// <summary>Asks the device which prompt it shows and tells whether the mode of that prompt is a privileged one.</summary>
	/// <param name="session">The session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns <see langword="true"/> when the prompt shows the privileged or the configuration mode.</returns>
	internal static Task<bool> HoldsPrivilegesAsync(DeviceSession session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);

		return RunDriverAsync(session, async (context, token) => IsPrivileged(await context.ProbePromptAsync(token).ConfigureAwait(false)), cancellationToken);
	}

	/// <summary>Reads whether the engine still vouches for the state of the shell, as a hook of the driver sees it.</summary>
	/// <param name="session">The session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the value the context reports.</returns>
	internal static Task<bool> VouchesForTheShellAsync(DeviceSession session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);

		return RunDriverAsync(session, static (context, _) => ValueTask.FromResult(context.ShellStateKnown), cancellationToken);
	}

	/// <summary>Saves the configuration and answers the question of the device with the letter the caller names.</summary>
	/// <param name="session">The session.</param>
	/// <param name="answer">The answer, of which only the first letter is typed in capitals, or <see langword="null"/> for the response of the description.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the output of the save.</returns>
	internal Task<string> SaveAnsweringAsync(DeviceSession session, string? answer, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);

		return RunDriverAsync(session, (context, token) => SaveWithAnswerAsync(context, null, confirm: null, answer, token), cancellationToken);
	}

	/// <summary>Logs in with a dialog that opens with a question of its own (the tenant) before the credentials.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <exception cref="DeviceAuthenticationException">The device refused the credentials.</exception>
	protected override async ValueTask DialogLoginAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		ReadPattern refusal = new() { Pattern = "login incorrect", Options = RegexOptions.IgnoreCase, Role = ReadPatternRole.Refusal };
		List<AcmeLoginQuestion> pending = [.. _loginQuestions];
		while (true)
		{
			Dictionary<ReadPattern, AcmeLoginQuestion> asked = QuestionMap(pending, static question => (question.Pattern, RegexOptions.IgnoreCase));
			DriverReadResult read = await context.ReadUntilAsync(
				new DriverRead { EndsAtPrompt = true, Timeout = Descriptor.Timing.PreparationTimeout, Patterns = [.. asked.Keys, refusal] },
				cancellationToken).ConfigureAwait(false);
			RequireComplete(context, read);

			if (read.IsRefusal)
			{
				throw new DeviceAuthenticationException("The Acme device refused the credentials.");
			}

			if (read.Matched is not { } matched || !asked.TryGetValue(matched, out AcmeLoginQuestion? question))
			{
				return;
			}

			_ = pending.Remove(question);
			switch (question.Answer)
			{
				case AcmeLoginAnswer.Tenant:
					await context.WriteLineAsync(TENANT, cancellationToken).ConfigureAwait(false);
					RequireComplete(context, await context.ReadUntilAsync(EchoOf(TENANT), cancellationToken).ConfigureAwait(false));
					break;
				case AcmeLoginAnswer.UserName:
					await context.WriteLineAsync(context.Username ?? string.Empty, cancellationToken).ConfigureAwait(false);
					break;
				default:
					await context.WriteSecretAsync(DriverSecret.Password, cancellationToken).ConfigureAwait(false);
					break;
			}
		}
	}

	/// <summary>Prepares the session: finds the first prompt, runs the steps of the description and then the steps the platform keeps of its own.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	protected override async ValueTask PrepareAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		RequireComplete(context, await context.ReadUntilPromptAsync(cancellationToken).ConfigureAwait(false));
		_ = await context.RebasePromptAsync(cancellationToken).ConfigureAwait(false);
		await RunSetupAsync(context, cancellationToken).ConfigureAwait(false);
		await RunStepsAsync(context, _widthSteps, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Enters the privileged mode; the exception that reports a refusal carries the message of the platform.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="command">The command that enters the mode, or <see langword="null"/> for the one of the descriptor.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the device output.</returns>
	protected override ValueTask<string> EnterEnableAsync(DriverContext context, string? command, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		return EnterEnableAsync(context, command, EnableFailureMessage, probeAfter: true, cancellationToken);
	}

	/// <summary>Commits the candidate configuration; a commit that asks for a trial time is written as the trial commit of the platform from a plan the driver builds itself.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="request">What the caller asks the commit to be.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the device output.</returns>
	protected override ValueTask<string> CommitAsync(DriverContext context, CommitRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(request);

		if (request.ConfirmDelay is not { } delay)
		{
			return base.CommitAsync(context, request, cancellationToken);
		}

		long seconds = (long)Math.Ceiling(delay.TotalSeconds);
		CommitPlan plan = new()
		{
			Line = "commit trial " + seconds.ToString(CultureInfo.InvariantCulture),
			Variant = CommitVariant.Confirmed,
			Timeout = request.Timeout is { } wait ? ReadBudget(wait) : Descriptor.Timing.CommitTimeout,
			SuccessPatterns = ["trial commit started"],
			Questions = Descriptor.Commit.Questions,
			LeavesMode = true,
		};
		return CommitPlanAsync(context, plan, cancellationToken);
	}

	/// <summary>
	/// Says how many of the leading lines of a send the device holds after the engine cleaned up a rejected line: the lines that take effect at once (<c>set</c>) stay, the lines that wait in a block (<c>add</c>) go with the mode,
	/// so the lines held are a leading run only when no <c>set</c> line follows the first <c>add</c> line.
	/// </summary>
	/// <param name="rejected">The send, the rejected line, and what the cleanup achieved.</param>
	/// <returns>The number of leading lines the device holds, or <see langword="null"/> when that is not known or the lines held are not a leading run.</returns>
	protected override int? RetainedLineCountAfterRejection(RejectedSend rejected)
	{
		ArgumentNullException.ThrowIfNull(rejected);

		if (rejected.DiscardFailed || rejected.Cleanup == RejectionCleanup.Failed || rejected.CommitLineSent)
		{
			return null;
		}

		if (rejected.Cleanup == RejectionCleanup.NotAttempted)
		{
			return rejected.Index;
		}

		List<string> accepted = [.. rejected.Commands.Take(rejected.Index)];
		int firstInBlock = accepted.FindIndex(static line => line.StartsWith("add ", StringComparison.Ordinal));
		if (firstInBlock < 0)
		{
			return rejected.Index;
		}

		return accepted.Skip(firstInBlock).Any(static line => line.StartsWith("set ", StringComparison.Ordinal)) ? null : firstInBlock;
	}

	/// <summary>Says how many of the leading lines of a send the device holds, as the engine asks it after a rejected line.</summary>
	/// <param name="rejected">The send, the rejected line, and what the cleanup achieved.</param>
	/// <returns>The answer of <see cref="RetainedLineCountAfterRejection"/>.</returns>
	internal int? RetainedAfter(RejectedSend rejected) => RetainedLineCountAfterRejection(rejected);

	/// <summary>Saves with the answer of the caller, cut to the one capital letter the device reads.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="command">The save command, or <see langword="null"/> for the one of the descriptor.</param>
	/// <param name="confirm"><see langword="false"/> when the device is not going to ask; otherwise the descriptor decides.</param>
	/// <param name="confirmResponse">What is typed to the question, or <see langword="null"/> for the response of the descriptor.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the device output.</returns>
	protected override ValueTask<string> SaveWithAnswerAsync(DriverContext context, string? command, bool? confirm, string? confirmResponse, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		string? letter = confirmResponse is { Length: > 0 } answer ? answer[..1].ToUpperInvariant() : confirmResponse;
		return base.SaveWithAnswerAsync(context, command, confirm, letter, cancellationToken);
	}

	/// <summary>What a login question of the device is answered with.</summary>
	private enum AcmeLoginAnswer
	{
		/// <summary>The tenant of the platform.</summary>
		Tenant = 0,

		/// <summary>The user name of the credentials.</summary>
		UserName = 1,

		/// <summary>The password of the credentials.</summary>
		Password = 2,
	}

	/// <summary>A question of the login dialog.</summary>
	/// <param name="Pattern">The expression that recognizes the question at the end of the text.</param>
	/// <param name="Answer">What answers it.</param>
	private sealed record AcmeLoginQuestion(string Pattern, AcmeLoginAnswer Answer);
}
