// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Cisco IOS XR driver: a router with a candidate configuration that a commit installs, and a commit with a label, a comment, a trial, and a replace.
/// </summary>
/// <remarks>
/// <para>
/// The platform is described by data (see the Cisco IOS XR platform description and the shared pieces of the Cisco family): the prompts, the width and paging commands, <c>configure terminal</c> and <c>end</c>
/// with the question that leaving the mode asks, the rejection of a line, the commit with its comment and trial, the markers of a failed commit, and two of the three questions a commit can ask. The class adds what
/// data cannot say: a commit whose options compose (<see cref="CiscoXrCommitOptions"/>), including the replace option, which adds the third question to the commit, and a trial commit with a comment.
/// </para>
/// <para>
/// <b>Commit.</b> A request (<see cref="CommitRequest"/>) is planned from the description by the engine, except a trial commit with a comment, which the engine refuses and IOS XR takes. That request and the options
/// of <see cref="CiscoXrCommitOptions"/> are planned by this class, because the words of the line compose (<c>commit replace label nightly confirmed 60 comment c 1</c>); the markers, the unit of the delay and the questions come from the description either way. The commit is a success if the reply is empty
/// or holds only blank lines, or holds exactly one line with the time and nothing else; every other reply is a failure that carries the device text in its output. A question the commit does not answer, or a device
/// that goes silent, ends as an unknown outcome after the read timeout of the options, and so does a pattern that runs out of match time on the reply.
/// </para>
/// <para>
/// Serves <c>cisco_xr</c>, over SSH and Telnet. IOS XR has no enable mode and no save command.
/// </para>
/// </remarks>
internal sealed partial class CiscoXrDriver : DeviceDriver
{
	private const string COMMIT_REPLACE_WORD = " replace";

	private const string COMMIT_LABEL_WORD = " label ";

	private const string COMMIT_COMMENT_WORD = " comment ";

	private const string COMMIT_CONFIRMED_WORD = " confirmed ";

	/// <summary>Initializes a new instance of the <see cref="CiscoXrDriver"/> class.</summary>
	public CiscoXrDriver()
		: this(CiscoXrPlatform.Descriptor)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="CiscoXrDriver"/> class for a description derived from the IOS XR one.</summary>
	/// <param name="descriptor">The description.</param>
	internal CiscoXrDriver(PlatformDescriptor descriptor)
		: base(descriptor)
	{
	}

	/// <summary>Commits the candidate configuration with the options of IOS XR.</summary>
	/// <param name="session">The session.</param>
	/// <param name="options">What the commit is to be.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the output of entering the configuration mode (when needed) and of the commit.</returns>
	/// <exception cref="ArgumentException">Thrown, before anything is sent, when <paramref name="options"/> holds a delay below the smallest the description accepts (above zero, for IOS XR), a label that is not one word without control characters or holds a question mark, or a comment with a control character or a question mark.</exception>
	/// <exception cref="DeviceConfigException">Thrown when the reply of the device is not a success, or when the device asks whether to go on after commits from other sessions and the commit is declined; <see cref="DeviceConfigException.Output"/> carries the device output.</exception>
	/// <exception cref="DeviceCommitOutcomeUnknownException">Thrown when, after the commit line was written, the device stops answering, asks a question that the options do not answer, or a pattern that reads or judges its reply runs out of match time; the commit may or may not have been applied.</exception>
	/// <remarks>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</remarks>
	internal Task<string> CommitAsync(DeviceSession session, CiscoXrCommitOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(options);

		return CommitWithAsync(session, (context, token) => CommitPlanAsync(context, PlanOf(options), token), options.Comment, DetailOf(options), cancellationToken);
	}

	// What the write gate is told beyond the comment; nothing for a commit that asks for none of it. The values are not judged here: PlanOf refuses a bad one before anything is written.
	private static CommitDetail? DetailOf(CiscoXrCommitOptions options)
	{
		string? label = string.IsNullOrEmpty(options.Label) ? null : options.Label;
		if (label is null && !options.Replace && options.ConfirmDelay is null)
		{
			return null;
		}

		return new CommitDetail
		{
			Label = label,
			Replace = options.Replace,
			ConfirmDelay = options.ConfirmDelay is { } seconds ? TimeSpan.FromSeconds(seconds) : null,
		};
	}

	/// <inheritdoc/>
	/// <remarks>IOS XR takes a comment with a trial commit, which the engine refuses for every platform: this driver plans that one request itself and leaves every other to the engine.</remarks>
	protected override async ValueTask<string> CommitAsync(DriverContext context, CommitRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(request);

		if (request is not { Check: false, ConfirmDelay: { } delay, Comment.Length: > 0 })
		{
			return await base.CommitAsync(context, request, cancellationToken).ConfigureAwait(false);
		}

		// Judged here as the engine judges the comment of a plain commit, before the options trim it.
		if (Descriptor.Commit.CommentProblem(request.Comment) is { } problem)
		{
			throw new ArgumentException(problem, nameof(request));
		}

		// The router takes whole seconds; rounded up, so a trial never ends sooner than asked.
		CiscoXrCommitOptions options = new()
		{
			Comment = request.Comment,
			ConfirmDelay = (int)Math.Min(Math.Ceiling(delay.TotalSeconds), int.MaxValue),
			ReadTimeout = request.Timeout ?? Descriptor.Timing.CommitTimeout,
		};
		return await CommitPlanAsync(context, PlanOf(options), cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Builds the plan of a commit from the options of IOS XR.</summary>
	/// <param name="options">What the commit is to be.</param>
	/// <returns>The plan, with the markers, the unit, the questions and the wait of the description; a commit that replaces carries the replace question as well. A trial commit takes the markers of a trial when the description declares them, as a plan of the engine does. Nothing has been sent.</returns>
	/// <exception cref="ArgumentException">Thrown when the options hold an unsupported combination or a text the platform cannot carry; the message names the rule and never quotes the label or the comment.</exception>
	internal CommitPlan PlanOf(CiscoXrCommitOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		CommitSpec spec = Descriptor.Commit;
		string comment = options.Comment?.TrimEnd() ?? string.Empty;
		string label = options.Label ?? string.Empty;

		// ConfirmMinimum is one or more, so this also refuses a delay that is not above zero.
		if (options.ConfirmDelay < spec.ConfirmMinimum)
		{
			string message = spec.ConfirmMinimum > 1
				? string.Create(CultureInfo.InvariantCulture, $"The confirm delay must be at least {spec.ConfirmMinimum} seconds.")
				: DELAY_NOT_POSITIVE_MESSAGE;
			throw new ArgumentException(message, nameof(options));
		}

		if (comment.Any(char.IsControl))
		{
			throw new ArgumentException(COMMENT_CONTROL_CHARACTER_MESSAGE, nameof(options));
		}

		if (comment.Contains(CiscoXrPlatform.HELP_KEY, StringComparison.Ordinal))
		{
			throw new ArgumentException(COMMENT_HELP_KEY_MESSAGE, nameof(options));
		}

		if (label.Any(static character => char.IsWhiteSpace(character) || char.IsControl(character)))
		{
			throw new ArgumentException(LABEL_NOT_ONE_WORD_MESSAGE, nameof(options));
		}

		if (label.Contains(CiscoXrPlatform.HELP_KEY, StringComparison.Ordinal))
		{
			throw new ArgumentException(LABEL_HELP_KEY_MESSAGE, nameof(options));
		}

		StringBuilder line = new(spec.Command);
		if (options.Replace)
		{
			_ = line.Append(COMMIT_REPLACE_WORD);
		}

		if (label.Length > 0)
		{
			_ = line.Append(COMMIT_LABEL_WORD).Append(label);
		}

		bool trial = options.ConfirmDelay is not null;
		if (trial)
		{
			_ = line.Append(COMMIT_CONFIRMED_WORD).Append(CultureInfo.InvariantCulture, $"{options.ConfirmDelay}");
		}

		// Last: the router takes everything after the word as the text of the comment.
		if (comment.Length > 0)
		{
			_ = line.Append(COMMIT_COMMENT_WORD).Append(comment);
		}

		return PlanOf(
			spec,
			line.ToString(),
			trial ? CommitVariant.Confirmed : CommitVariant.Plain,
			ReadBudget(options.ReadTimeout),
			trial && spec.ConfirmedSuccessPatterns.Count > 0 ? spec.ConfirmedSuccessPatterns : spec.SuccessPatterns,
			spec.EmptyReplyIsSuccess,
			options.Replace ? [.. spec.Questions, CiscoXrPlatform.Replace] : spec.Questions);
	}
}
