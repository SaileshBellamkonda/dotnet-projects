// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The part of <see cref="DescriptorFlows"/> that commits a candidate configuration: plan the line, send it, read the reply to a prompt or a question, and judge it.
/// </summary>
/// <remarks>
/// <para>
/// <b>A commit is a success only when the device says so.</b> The reply must match one of the success patterns of the platform, or be empty when the platform prints nothing for a commit that worked.
/// A reply that matches an error pattern of scope <see cref="ErrorScope.Commit"/> is a failure, and so is a reply that matches neither, because the absence of an error is not the presence of success.
/// </para>
/// <para>
/// <b>Once the line is written the outcome can be unknown.</b> Every read after the write is inside <see cref="CommitOutcomes.RunStepAsync{T}"/>, so a timeout, the output limit, a closed channel, and a
/// connection that is gone become a <see cref="DeviceCommitOutcomeUnknownException"/> whatever the patterns say, and so does an error pattern or a success pattern that runs out of match time when the reply is judged; a
/// failure before the write stays what it is. A check applies nothing, so its failures stay plain read failures.
/// </para>
/// <para>
/// A flow throws exceptions whose messages are fixed text; none quotes a command, a comment, a prompt, or device output.
/// </para>
/// </remarks>
internal static partial class DescriptorFlows
{
	private const string COMMIT_ERRORS_MESSAGE = "The commit failed; the device reported errors.";

	private const string COMMIT_NO_SUCCESS_MESSAGE = "The commit failed; the device did not report success.";

	private const string COMMIT_DECLINED_MESSAGE = "The device asked a question that declines the commit, so the commit was aborted.";

	private const string COMMIT_CANNOT_SUCCEED_MESSAGE = "The commit plan cannot report success: it has no success pattern and an empty reply is not a success. The commit line was not written.";

	/// <summary>Builds the plan of a commit request from the commit part of a descriptor.</summary>
	/// <param name="descriptor">The descriptor of the platform.</param>
	/// <param name="request">What the caller asks for.</param>
	/// <returns>The plan. Nothing has been sent.</returns>
	/// <exception cref="DeviceUnsupportedException">The platform has no commit model, no check, no confirmed commit, or cannot take the delay.</exception>
	/// <exception cref="ArgumentException">The comment cannot be placed on the commit line, or the request combines options the commit line cannot carry; the message never quotes the comment.</exception>
	[SuppressMessage("Usage", "CA2208:Instantiate argument exceptions correctly", Justification = "The comment reaches the engine as a member of the request, but callers pass it as the 'comment' parameter of the session call, so that is the name an argument failure reports.")]
	internal static CommitPlan PlanCommit(PlatformDescriptor descriptor, CommitRequest request)
	{
		ArgumentNullException.ThrowIfNull(descriptor);
		ArgumentNullException.ThrowIfNull(request);

		CommitSpec spec = descriptor.Commit;
		if (spec.Model != CommitModel.Candidate)
		{
			throw new DeviceUnsupportedException($"Device type '{descriptor.Name}' does not support commit.");
		}

		TimeSpan timeout = request.Timeout is { } wait ? ReadBudget(wait) : descriptor.Timing.CommitTimeout;
		string comment = request.Comment ?? string.Empty;
		if (comment.Length > 0 && spec.CommentProblem(comment) is { } problem)
		{
			throw new ArgumentException(problem, "comment");
		}

		if (request.Check)
		{
			if (!spec.Features.HasFlag(CommitFeatures.Check))
			{
				throw new DeviceUnsupportedException($"Device type '{descriptor.Name}' cannot check a candidate configuration without committing it.");
			}

			if (comment.Length > 0 || request.ConfirmDelay is not null)
			{
				throw new ArgumentException("A commit check cannot be combined with a comment or a confirm delay.", nameof(request));
			}

			return PlanOf(spec, spec.CheckCommand!, CommitVariant.Check, timeout, spec.CheckSuccessPatterns, emptyReplyIsSuccess: false, spec.Questions);
		}

		if (request.ConfirmDelay is { } delay)
		{
			if (!spec.Features.HasFlag(CommitFeatures.Confirmed))
			{
				throw new DeviceUnsupportedException($"Device type '{descriptor.Name}' does not support a confirmed commit.");
			}

			if (comment.Length > 0)
			{
				throw new ArgumentException("A confirmed commit cannot carry a comment on this platform.", nameof(request));
			}

			string line = spec.ConfirmedTemplate!.Replace(CommitSpec.DELAY_TOKEN, ConfirmUnits(descriptor, spec, delay).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
			return PlanOf(spec, line, CommitVariant.Confirmed, timeout, spec.ConfirmedSuccessPatterns.Count > 0 ? spec.ConfirmedSuccessPatterns : spec.SuccessPatterns, spec.EmptyReplyIsSuccess, spec.Questions);
		}

		string commitLine = comment.Length > 0
			? spec.CommentTemplate!.Replace(CommitSpec.COMMENT_TOKEN, comment, StringComparison.Ordinal)
			: spec.Command!;
		return PlanOf(spec, commitLine, CommitVariant.Plain, timeout, spec.SuccessPatterns, spec.EmptyReplyIsSuccess, spec.Questions);
	}

	/// <summary>Refuses a plan whose commit could only be reported as failed.</summary>
	/// <param name="plan">The plan.</param>
	/// <exception cref="ArgumentException">The plan has no success pattern and an empty reply is not a success; <see cref="ArgumentException.ParamName"/> is <c>plan</c>.</exception>
	/// <remarks>The reply is judged only after the commit line is written, so such a commit would take effect on the device and then be reported as failed. The check spans two members of the plan, so no accessor of the plan can make it.</remarks>
	internal static void ThrowIfSuccessCannotBeReported(CommitPlan plan)
	{
		ArgumentNullException.ThrowIfNull(plan);

		if (plan.SuccessPatterns.Count == 0 && !plan.EmptyReplyIsSuccess)
		{
			throw new ArgumentException(COMMIT_CANNOT_SUCCEED_MESSAGE, nameof(plan));
		}
	}

	/// <summary>Writes the commit line and reads the reply, answering the questions of the plan.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="plan">The plan.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>Everything that arrived, and the replies alone (the replies to the line and to each answer, without the echo and without the prompts).</returns>
	/// <exception cref="DeviceCommitOutcomeUnknownException">Thrown when a read or a write after the commit line was written fails; a check keeps its plain exception.</exception>
	/// <exception cref="DeviceConfigException">Thrown when the device asked a question that declines the commit.</exception>
	internal static async ValueTask<LineReply> SendCommitAsync(DriverContext context, CommitPlan plan, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(plan);

		// Before the line is written a failure is an ordinary one: the device has not seen the commit.
		if (plan.ProbePromptFirst)
		{
			_ = await context.ProbePromptAsync(cancellationToken).ConfigureAwait(false);
		}

		// A commit that can change the device counts from its line on; a check applies nothing.
		if (plan.HasEffect)
		{
			(context as SessionContext)?.NoteChange();
		}

		await context.WriteLineAsync(plan.Line, cancellationToken).ConfigureAwait(false);

		return plan.HasEffect
			? await CommitOutcomes.RunStepAsync(() => ReadCommitAsync(context, plan, cancellationToken)).ConfigureAwait(false)
			: await ReadCommitAsync(context, plan, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Runs a step that follows the reply of a commit, such as leaving the configuration mode, and reports its failure as an unknown commit outcome.</summary>
	/// <typeparam name="T">The result type of the step.</typeparam>
	/// <param name="plan">The plan of the commit that was sent.</param>
	/// <param name="step">The step.</param>
	/// <returns>The result of <paramref name="step"/>.</returns>
	internal static ValueTask<T> AfterCommitAsync<T>(CommitPlan plan, Func<ValueTask<T>> step)
	{
		ArgumentNullException.ThrowIfNull(plan);
		ArgumentNullException.ThrowIfNull(step);

		return plan.HasEffect ? CommitOutcomes.RunStepAsync(step) : step();
	}

	// Where in the output a match in the reply is: the reply is a part of the output. Negative when the output does not hold the reply as one piece.
	private static int PositionOf(string reply, int index, string output)
	{
		int start = output.LastIndexOf(reply, StringComparison.Ordinal);
		return start < 0 ? -1 : start + index;
	}

	/// <summary>Judges the reply to a commit.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="plan">The plan that was sent.</param>
	/// <param name="reply">The replies alone, with what leaving the mode printed when the plan leaves it.</param>
	/// <param name="output">Everything that arrived, for the exception.</param>
	/// <exception cref="DeviceConfigException">Thrown when the reply matches an error pattern of the commit, or matches no success marker.</exception>
	/// <exception cref="DeviceCommitOutcomeUnknownException">Thrown when an error pattern or a success pattern runs out of match time on the reply of a commit that can change the device.</exception>
	/// <exception cref="DeviceReadException">Thrown when a pattern runs out of match time on the reply of a check.</exception>
	internal static void JudgeCommit(DriverContext context, CommitPlan plan, string reply, string output)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(plan);

		string errors = DescriptorErrors.Combine(context.Descriptor, ErrorScope.Commit);
		Match? match;
		bool succeeded;
		try
		{
			match = errors.Length > 0 ? context.Pattern(errors, RegexOptions.Multiline).Match(reply) : null;
			succeeded = match is not { Success: true } && IsSuccess(context, reply, plan.SuccessPatterns, plan.EmptyReplyIsSuccess);
		}
		catch (RegexMatchTimeoutException ex)
		{
			// The commit line is already written, so a pattern that ran out of time is a read that failed, as it is when the read engine runs one: it says nothing about the commit.
			DeviceReadException failure = new("Regular expression evaluation timed out.", ex);
			throw plan.HasEffect ? CommitOutcomes.OutcomeUnknown(failure) : failure;
		}

		if (match is { Success: true })
		{
			throw new DeviceConfigException(COMMIT_ERRORS_MESSAGE)
			{
				Command = context.Scrub(plan.Line),
				MatchedError = context.ScrubMatched(match.Value, output, PositionOf(reply, match.Index, output)),
				Output = context.ScrubReply(output),
			};
		}

		if (!succeeded)
		{
			throw new DeviceConfigException(COMMIT_NO_SUCCESS_MESSAGE)
			{
				Command = context.Scrub(plan.Line),
				Output = context.ScrubReply(output),
			};
		}
	}

	/// <summary>Builds a plan from the commit part of a descriptor: the parts that depend on the request are arguments, the rest is the description's.</summary>
	/// <param name="spec">The commit part of the descriptor, which says whether the engine probes the prompt first and leaves the mode after the line.</param>
	/// <param name="line">The commit line.</param>
	/// <param name="variant">What kind of commit the line is.</param>
	/// <param name="timeout">The wait for each reply.</param>
	/// <param name="successPatterns">The markers of success.</param>
	/// <param name="emptyReplyIsSuccess">Whether an empty reply is a success.</param>
	/// <param name="questions">The questions the commit may ask: those of the description, and one more for a commit that replaces the configuration.</param>
	/// <returns>The plan. Nothing has been sent.</returns>
	internal static CommitPlan PlanOf(CommitSpec spec, string line, CommitVariant variant, TimeSpan timeout, IReadOnlyList<string> successPatterns, bool emptyReplyIsSuccess, IReadOnlyList<CommitQuestion> questions) =>
		new()
		{
			Line = line,
			Variant = variant,
			Timeout = timeout,
			SuccessPatterns = successPatterns,
			EmptyReplyIsSuccess = emptyReplyIsSuccess,
			Questions = questions,
			ProbePromptFirst = spec.ProbePromptFirst,
			LeavesMode = spec.LeavesModeAfterCommit,
		};

	// The delay in whole units of the platform, rounded up so that a trial never ends sooner than asked.
	private static long ConfirmUnits(PlatformDescriptor descriptor, CommitSpec spec, TimeSpan delay)
	{
		long ticksPerUnit = spec.ConfirmUnit == ConfirmUnit.Minutes ? TimeSpan.TicksPerMinute : TimeSpan.TicksPerSecond;
		long units = (delay.Ticks + ticksPerUnit - 1) / ticksPerUnit;
		if (units < spec.ConfirmMinimum)
		{
			throw new DeviceUnsupportedException($"Device type '{descriptor.Name}' cannot take a confirm delay of that length: it is outside the range the platform accepts.");
		}

		return units;
	}

	private static async ValueTask<LineReply> ReadCommitAsync(DriverContext context, CommitPlan plan, CancellationToken cancellationToken)
	{
		List<CommitQuestion> pending = [.. plan.Questions];
		Dictionary<ReadPattern, CommitQuestion> asked = QuestionPatterns(pending);
		LineReply current = await ReadReplyAsync(context, plan.Line, [.. asked.Keys], plan.Timeout, awaitEcho: true, cancellationToken).ConfigureAwait(false);

		StringBuilder text = new(current.Text);
		StringBuilder replies = new(current.Reply);
		while (current.Matched is { } matched && asked.TryGetValue(matched, out CommitQuestion? question))
		{
			_ = pending.Remove(question);
			await context.WriteLineAsync(question.Answer, cancellationToken).ConfigureAwait(false);

			asked = QuestionPatterns(question.Aborts ? [] : pending);
			current = await ReadReplyAsync(context, question.Answer, [.. asked.Keys], plan.Timeout, awaitEcho: false, cancellationToken).ConfigureAwait(false);
			text.Append(current.Text);
			replies.Append(current.Reply);

			if (question.Aborts)
			{
				throw new DeviceConfigException(COMMIT_DECLINED_MESSAGE)
				{
					Command = context.Scrub(plan.Line),
					Output = context.ScrubReply(text.ToString()),
				};
			}
		}

		return new LineReply(text.ToString(), replies.ToString(), current.Matched);
	}

	private static Dictionary<ReadPattern, CommitQuestion> QuestionPatterns(IReadOnlyList<CommitQuestion> questions) =>
		QuestionMap(questions, static question => (question.Pattern, question.Options));
}
