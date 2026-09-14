// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

/// <summary>
/// Juniper Junos driver: a router or firewall with a candidate configuration that every administrator shares, and a commit that can be a check, a trial, or a commit with a comment.
/// </summary>
/// <remarks>
/// <para>
/// The platform is described by data (see the Junos platform description): the prompts with the lines that stand above them, the session setup, the configuration mode and the question that leaving it asks, the shared
/// candidate and how it is read and discarded, and the commit with the text that each of its forms prints when it worked. The class adds what data cannot say: a session whose login may land in a shell, and a
/// commit whose options compose (<see cref="JuniperJunosCommitOptions"/>).
/// </para>
/// <para>
/// <b>Preparation.</b> A login of the root user lands in a shell, not in the CLI. Such a session is taken into the CLI before the setup commands of the platform run; a shell of a named user is left alone.
/// </para>
/// <para>
/// <b>Commit.</b> A request (<see cref="CommitRequest"/>) is planned from the description. A commit that needs more than the request can say is planned by this class from
/// <see cref="JuniperJunosCommitOptions"/>; the markers of success and the characters a comment must not hold come from the description either way, and the wait is the one of the options. A commit is a success only when its reply holds the
/// text of its form, so a reply without it is a rejected configuration whose exception carries the device output. A wait that runs out after the commit line was written, or a pattern that runs out of match time on its reply, leaves the outcome unknown, except for a check,
/// which applies nothing.
/// </para>
/// <para>
/// Serves <c>juniper</c> and <c>juniper_junos</c>, over SSH and Telnet. Junos has no enable mode and no save command.
/// </para>
/// </remarks>
internal sealed partial class JuniperJunosDriver : DeviceDriver
{
	/// <summary>Initializes a new instance of the <see cref="JuniperJunosDriver"/> class.</summary>
	public JuniperJunosDriver()
		: this(JunosPlatform.Descriptor)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="JuniperJunosDriver"/> class for a description derived from the Junos one.</summary>
	/// <param name="descriptor">The description.</param>
	internal JuniperJunosDriver(PlatformDescriptor descriptor)
		: base(descriptor)
	{
	}

	/// <summary>Gets whether the host left the automatic rollback of failed sends on (<see cref="JuniperDriverOptions.AutomaticRollback"/>).</summary>
	/// <value><see langword="true"/> by default.</value>
	internal bool AutomaticRollback { get; init; } = true;

	/// <inheritdoc/>
	public override bool RollsBackFailedSends => AutomaticRollback && base.RollsBackFailedSends;

	/// <inheritdoc/>
	/// <remarks>
	/// Reads the first prompt, presses Enter and reads the prompt that answers, leaves a login shell with <c>cli</c>, runs the setup steps of the platform, and finds the base prompt. A session that shows neither
	/// the CLI prompt nor the prompt of a login shell fails the open on the read timeout of the preparation, before a setting is written.
	/// </remarks>
	protected override async ValueTask PrepareAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		// The session wrote the first Enter: banners and the login echo come before the first prompt.
		TimeSpan wait = context.Descriptor.Timing.PreparationTimeout;
		RequireComplete(context, await context.ReadUntilAsync(LoginPromptRead(wait), cancellationToken).ConfigureAwait(false));
		_ = await StartCliAsync(context, wait, cancellationToken).ConfigureAwait(false);
		await RunSetupAsync(context, cancellationToken).ConfigureAwait(false);

		// The prompt the setup leaves behind is the one every later read ends at.
		_ = await context.RebasePromptAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Commits the candidate configuration with the options of Junos.</summary>
	/// <param name="session">The session.</param>
	/// <param name="options">What the commit is to be.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the device output of entering the configuration mode (when needed) and of the commit, up to and including the final prompt.</returns>
	/// <exception cref="ArgumentException">Thrown, before anything is sent, when <paramref name="options"/> combines options the commit line cannot carry or holds a comment with a quote, a backslash, or a control character.</exception>
	/// <exception cref="DeviceConfigException">Thrown when the reply holds no text of success for the form of the commit; <see cref="DeviceConfigException.Output"/> carries the device output.</exception>
	/// <exception cref="DeviceCommitOutcomeUnknownException">Thrown when, after the commit line was written, the device stops answering or a pattern that reads or judges its reply runs out of match time; the commit may or may not have been applied. A check keeps its plain read failure, because it applies nothing.</exception>
	/// <exception cref="DeviceReadException">The same failures of a check.</exception>
	/// <remarks>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</remarks>
	internal async Task<string> CommitAsync(DeviceSession session, JuniperJunosCommitOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(options);

		// The options are judged before the session is touched: a refusal writes nothing and leaves the shell as it was.
		CommitPlan plan = PlanOf(options);
		return await CommitWithAsync(session, (context, token) => CommitPlanAsync(context, plan, token), options.Comment, DetailOf(options), cancellationToken).ConfigureAwait(false);
	}

	// The write gate is told of a trial and of the delay the caller chose for it; without a delay the device uses its own.
	private static CommitDetail? DetailOf(JuniperJunosCommitOptions options) =>
		options.Confirm
			? new CommitDetail { Confirmed = true, ConfirmDelay = options.ConfirmDelay is { } minutes ? TimeSpan.FromMinutes(minutes) : null }
			: null;

	/// <summary>Builds the plan of a commit from the options of Junos.</summary>
	/// <param name="options">What the commit is to be.</param>
	/// <returns>The plan, with the line, the marker of the form of the commit, and the wait. Nothing has been sent. A confirmed commit of a description without a marker of its own takes the markers of a plain commit, as a plan of the engine does.</returns>
	/// <exception cref="ArgumentException">Thrown when the options hold an unsupported combination or a comment the platform cannot carry; the message never quotes the comment.</exception>
	internal CommitPlan PlanOf(JuniperJunosCommitOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		CommitSpec spec = Descriptor.Commit;
		string comment = options.Comment ?? string.Empty;
		ThrowIfNotCombinable(options, comment.Length > 0);
		if (spec.CommentProblem(comment) is { } problem)
		{
			throw new ArgumentException(problem, nameof(options));
		}

		(CommitVariant variant, IReadOnlyList<string> successPatterns, bool emptyReplyIsSuccess) = options switch
		{
			{ Check: true } => (CommitVariant.Check, spec.CheckSuccessPatterns, false),
			{ Confirm: true } => (CommitVariant.Confirmed, spec.ConfirmedSuccessPatterns.Count > 0 ? spec.ConfirmedSuccessPatterns : spec.SuccessPatterns, spec.EmptyReplyIsSuccess),
			_ => (CommitVariant.Plain, spec.SuccessPatterns, spec.EmptyReplyIsSuccess),
		};

		// No question and no leaving of the mode: with "and-quit" the device leaves it, and without, the session stays.
		return new CommitPlan
		{
			Line = LineOf(options, comment),
			Variant = variant,
			Timeout = ReadBudget(options.ReadTimeout),
			SuccessPatterns = successPatterns,
			EmptyReplyIsSuccess = emptyReplyIsSuccess,
			ProbePromptFirst = spec.ProbePromptFirst,
		};
	}

	// A bad delay is judged first, so that it is reported as one whatever else the options hold.
	private static void ThrowIfNotCombinable(JuniperJunosCommitOptions options, bool hasComment)
	{
		if (options.ConfirmDelay is { } delay)
		{
			if (!options.Confirm)
			{
				throw new ArgumentException(DELAY_WITHOUT_CONFIRM_MESSAGE, nameof(options));
			}

			if (delay <= 0)
			{
				throw new ArgumentException(DELAY_NOT_POSITIVE_MESSAGE, nameof(options));
			}
		}

		if (options.Check && (options.Confirm || hasComment))
		{
			throw new ArgumentException(CHECK_COMBINATION_MESSAGE, nameof(options));
		}
	}

	private string LineOf(JuniperJunosCommitOptions options, string comment)
	{
		StringBuilder line = new(Descriptor.Commit.Command);
		if (options.Check)
		{
			_ = line.Append(' ').Append(JunosPlatform.CHECK_WORD);
		}

		if (options.Confirm)
		{
			_ = line.Append(' ').Append(JunosPlatform.CONFIRMED_WORD);
			if (options.ConfirmDelay is { } minutes)
			{
				_ = line.Append(CultureInfo.InvariantCulture, $" {minutes}");
			}
		}

		if (comment.Length > 0)
		{
			_ = line.Append(' ').Append(JunosPlatform.COMMENT_WORD).Append(" \"").Append(comment).Append('"');
		}

		if (options.AndQuit)
		{
			_ = line.Append(' ').Append(JunosPlatform.AND_QUIT_WORD);
		}

		return line.ToString();
	}
}
