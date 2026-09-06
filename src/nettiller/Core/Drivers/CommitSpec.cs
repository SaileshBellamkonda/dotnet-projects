// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// When configuration takes effect on a platform, how a candidate configuration behaves, and how a commit is written and judged.
/// </summary>
/// <remarks>
/// <para>
/// <b>The model.</b> <see cref="Model"/> says whether lines take effect at once or only on a commit. For a candidate platform, <see cref="Lifetime"/> says who can see uncommitted lines and
/// how long they live, <see cref="DiscardOnEntry"/> and <see cref="DiscardOnExit"/> say when the engine throws leftovers away (a persistent candidate keeps the lines of an earlier session, so
/// the engine discards them when it enters and when it leaves), and <see cref="Reject"/> says what remains on the device after a line was rejected and the engine cleaned up.
/// </para>
/// <para>
/// <b>Judging a commit.</b> A commit is successful only when the device says so: the reply must match one of <see cref="SuccessPatterns"/>, or be empty when
/// <see cref="EmptyReplyIsSuccess"/> is set (VyOS prints nothing for a commit that worked). A reply that matches an <see cref="ErrorPattern"/> of scope <see cref="ErrorScope.Commit"/> is a
/// failure, and so is a reply that matches neither: the absence of an error is not the presence of success. If the device stops answering after the commit line was written, or a pattern runs out of
/// match time on its reply, the outcome is unknown (<see cref="DeviceCommitOutcomeUnknownException"/>), whatever the patterns say.
/// </para>
/// <para>
/// <b>Writing a commit.</b> The commit line is <see cref="Command"/>, or the template of the option in use with its token replaced: <see cref="COMMENT_TOKEN"/> in
/// <see cref="CommentTemplate"/> by the comment, <see cref="DELAY_TOKEN"/> in <see cref="ConfirmedTemplate"/> by the delay in <see cref="ConfirmUnit"/>. A comment that contains a character of
/// <see cref="CommentRejectedCharacters"/> or any control character is refused before anything is sent.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed record CommitSpec
{
	/// <summary>The token that <see cref="CommentTemplate"/> carries in the place of the comment.</summary>
	public const string COMMENT_TOKEN = "{comment}";

	/// <summary>The token that <see cref="ConfirmedTemplate"/> carries in the place of the delay.</summary>
	public const string DELAY_TOKEN = "{delay}";

	/// <summary>Gets when configuration lines take effect.</summary>
	/// <value><see cref="CommitModel.None"/> by default.</value>
	public CommitModel Model { get; init; } = CommitModel.None;

	/// <summary>Gets how long uncommitted lines live.</summary>
	/// <value><see cref="CandidateLifetime.None"/> by default; anything else needs <see cref="CommitModel.Candidate"/>.</value>
	public CandidateLifetime Lifetime { get; init; } = CandidateLifetime.None;

	/// <summary>Gets what the device keeps of the lines before a rejected line.</summary>
	/// <value><see cref="RejectModel.KeepsAccepted"/> by default.</value>
	public RejectModel Reject { get; init; } = RejectModel.KeepsAccepted;

	/// <summary>Gets whether the engine discards the candidate when it enters configuration mode, so that no line is written to a candidate that holds someone else's lines.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool DiscardOnEntry { get; init; }

	/// <summary>Gets whether the engine discards uncommitted lines when it leaves configuration mode.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool DiscardOnExit { get; init; }

	/// <summary>Gets whether a send that commits and then fails discards the lines it staged, without the caller asking for it.</summary>
	/// <value><see langword="false"/> by default. Only a <see cref="CandidateLifetime.Shared"/> candidate with a discard command and a way to read the candidate may set it (Junos, PAN-OS do).</value>
	/// <remarks><see cref="ConfigOptions.AutomaticRollback"/> says which sends it applies to and turns it off for one send; <see cref="DeviceDriver.RollsBackFailedSends"/> is what the engine asks.</remarks>
	public bool AutomaticRollback { get; init; }

	/// <summary>Gets the command that discards the uncommitted lines.</summary>
	/// <value>One line of printable text, or <see langword="null"/>. Required by <see cref="DiscardOnEntry"/> and <see cref="DiscardOnExit"/> unless the candidate is private to the session.</value>
	public string? DiscardCommand { get; init; }

	/// <summary>Gets the regular expression that recognizes, in the prompt, that the candidate holds uncommitted lines.</summary>
	/// <value>A .NET regular expression, or <see langword="null"/> (the default) when the prompt does not show it. Nokia SR Linux marks the prompt of a dirty candidate with <c>*</c>.</value>
	public string? DirtyPattern { get; init; }

	/// <summary>Gets the options <see cref="DirtyPattern"/> is evaluated with.</summary>
	/// <value><see cref="RegexOptions.None"/> by default.</value>
	public RegexOptions DirtyPatternOptions { get; init; } = RegexOptions.None;

	/// <summary>Gets the command that shows the difference between the candidate and the running configuration.</summary>
	/// <value>A command whose reply is empty when the candidate holds no change, or <see langword="null"/> (the default) when the platform has none.</value>
	public string? CandidateDiffCommand { get; init; }

	/// <summary>Gets the plain commit command.</summary>
	/// <value>One line of printable text, for example <c>commit</c> or <c>commit stay</c>; required by <see cref="CommitModel.Candidate"/>.</value>
	public string? Command { get; init; }

	/// <summary>Gets the optional forms of the commit command the platform accepts.</summary>
	/// <value><see cref="CommitFeatures.None"/> by default.</value>
	public CommitFeatures Features { get; init; } = CommitFeatures.None;

	/// <summary>Gets the commit line with a comment.</summary>
	/// <value>A line that contains <see cref="COMMENT_TOKEN"/>, for example <c>commit comment "{comment}"</c>; required by <see cref="CommitFeatures.Comment"/>.</value>
	public string? CommentTemplate { get; init; }

	/// <summary>Gets the characters a comment must not contain, besides control characters.</summary>
	/// <value>A string of characters, empty by default. The VyOS commit runs in a shell, so <c>"</c>, <c>\</c>, <c>$</c>, the backtick, and <c>!</c> would be expanded inside the quotes.</value>
	public string CommentRejectedCharacters { get; init; } = string.Empty;

	/// <summary>Gets the commit line of a trial commit that the device rolls back unless it is confirmed.</summary>
	/// <value>A line that contains <see cref="DELAY_TOKEN"/>, for example <c>commit confirmed {delay}</c>; required by <see cref="CommitFeatures.Confirmed"/>.</value>
	public string? ConfirmedTemplate { get; init; }

	/// <summary>Gets the unit of the delay in <see cref="ConfirmedTemplate"/>.</summary>
	/// <value><see cref="Drivers.ConfirmUnit.None"/> by default; required by <see cref="CommitFeatures.Confirmed"/>.</value>
	public ConfirmUnit ConfirmUnit { get; init; } = ConfirmUnit.None;

	/// <summary>Gets the command that validates the candidate without applying it.</summary>
	/// <value>One line of printable text, or <see langword="null"/>; required by <see cref="CommitFeatures.Check"/>.</value>
	public string? CheckCommand { get; init; }

	/// <summary>Gets whether the engine sends an Enter key and reads the prompt before it writes the commit line.</summary>
	/// <value><see langword="false"/> by default. VyOS repaints the prompt of the configuration mode just after it was entered, so its commit is preceded by one Enter.</value>
	public bool ProbePromptFirst { get; init; }

	/// <summary>Gets whether the engine leaves the configuration mode after the commit line was answered, before it judges the reply.</summary>
	/// <value><see langword="false"/> by default. Huawei VRPv8 and PAN-OS leave the mode as part of the commit; what leaving prints is judged with the reply.</value>
	public bool LeavesModeAfterCommit { get; init; }

	/// <summary>Gets the questions the device may ask while it commits.</summary>
	/// <value>An empty list by default. The list is copied when it is assigned.</value>
	public IReadOnlyList<CommitQuestion> Questions { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Gets the smallest delay of a confirmed commit, in <see cref="ConfirmUnit"/>.</summary>
	/// <value>1 by default. A delay below it, after the engine rounded a request up to whole units, is refused before anything is sent.</value>
	public int ConfirmMinimum { get; init; } = 1;

	/// <summary>Gets the regular expressions of which one must match the reply of a successful confirmed commit.</summary>
	/// <value>Empty by default, which judges a confirmed commit by <see cref="SuccessPatterns"/> like any other. Junos prints a line of its own for a trial commit.</value>
	public IReadOnlyList<string> ConfirmedSuccessPatterns { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Gets the regular expressions of which one must match the reply of a successful check.</summary>
	/// <value>A list of .NET regular expressions evaluated case-exactly; required by <see cref="CommitFeatures.Check"/>, empty otherwise. The list is copied when it is assigned.</value>
	public IReadOnlyList<string> CheckSuccessPatterns { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Gets the regular expressions of which one must match the reply of a successful commit.</summary>
	/// <value>A list of .NET regular expressions evaluated case-exactly; empty by default. The list is copied when it is assigned.</value>
	public IReadOnlyList<string> SuccessPatterns { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Gets whether an empty reply to the commit is a success.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool EmptyReplyIsSuccess { get; init; }

	/// <summary>Finds out why a comment cannot be placed on the commit line.</summary>
	/// <param name="comment">The comment, or <see langword="null"/>.</param>
	/// <returns>A fixed sentence that states the rule and never quotes the comment; <see langword="null"/> when there is no comment or it can be used.</returns>
	public string? CommentProblem(string? comment)
	{
		if (string.IsNullOrEmpty(comment))
		{
			return null;
		}

		if (!Features.HasFlag(CommitFeatures.Comment))
		{
			return "The platform does not take a commit comment.";
		}

		if (!comment.Any(character => char.IsControl(character) || CommentRejectedCharacters.Contains(character, StringComparison.Ordinal)))
		{
			return null;
		}

		string rejected = CommentRejectedCharacters.Length > 0 ? $" or any of the characters {CommentRejectedCharacters}" : string.Empty;
		return $"The commit comment must not contain control characters{rejected}.";
	}

	/// <summary>Adds every problem with this part of the descriptor to a list.</summary>
	/// <param name="path">The path of this part.</param>
	/// <param name="violations">The list.</param>
	internal void Validate(string path, List<PlatformViolation> violations)
	{
		if (!Enum.IsDefined(Model) || !Enum.IsDefined(Lifetime) || !Enum.IsDefined(Reject) || !Enum.IsDefined(ConfirmUnit))
		{
			DescriptorChecks.Add(violations, path, "The model, lifetime, reject model, and confirm unit must be defined values.");
		}

		if (Model == CommitModel.Candidate)
		{
			ValidateCandidate(path, violations);
		}
		else
		{
			ValidateNoCandidate(path, violations);
		}

		ValidateFeatures(path, violations);

		DescriptorChecks.Command(violations, $"{path}.{nameof(CandidateDiffCommand)}", CandidateDiffCommand, required: false);
		DescriptorChecks.Pattern(violations, $"{path}.{nameof(DirtyPattern)}", DirtyPattern, DirtyPatternOptions, required: false);
		ValidatePatterns(path, nameof(SuccessPatterns), SuccessPatterns, violations);
		ValidatePatterns(path, nameof(ConfirmedSuccessPatterns), ConfirmedSuccessPatterns, violations);
		ValidatePatterns(path, nameof(CheckSuccessPatterns), CheckSuccessPatterns, violations);
		ValidateQuestions(path, violations);
		ValidateConfirmBounds(path, violations);
	}

	private static void ValidatePatterns(string path, string member, IReadOnlyList<string> patterns, List<PlatformViolation> violations)
	{
		for (int index = 0; index < patterns.Count; index++)
		{
			DescriptorChecks.Pattern(violations, $"{path}.{member}[{index}]", patterns[index], RegexOptions.None);
		}
	}

	private void ValidateQuestions(string path, List<PlatformViolation> violations)
	{
		DescriptorChecks.ValidateEach(violations, $"{path}.{nameof(Questions)}", Questions, "A question must not be null.", static (question, itemPath, found) => question.Validate(itemPath, found));
	}

	private void ValidateConfirmBounds(string path, List<PlatformViolation> violations)
	{
		if (ConfirmMinimum < 1)
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(ConfirmMinimum)}", "The smallest delay must be at least one unit.");
		}

		if (!Features.HasFlag(CommitFeatures.Confirmed) && (ConfirmMinimum != 1 || ConfirmedSuccessPatterns.Count > 0))
		{
			DescriptorChecks.Add(violations, path, "Only a platform with confirmed commits has a smallest delay or a marker for them.");
		}

		if (Features.HasFlag(CommitFeatures.Check) != (CheckSuccessPatterns.Count > 0))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(CheckSuccessPatterns)}", "The check markers are set exactly when the check feature is declared: a check is a success only when the device says so.");
		}
	}

	private void ValidateCandidate(string path, List<PlatformViolation> violations)
	{
		if (Lifetime == CandidateLifetime.None)
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(Lifetime)}", "A candidate platform must say how long uncommitted lines live.");
		}

		DescriptorChecks.Command(violations, $"{path}.{nameof(Command)}", Command);

		if (SuccessPatterns.Count == 0 && !EmptyReplyIsSuccess)
		{
			DescriptorChecks.Add(violations, path, "A candidate platform needs a positive success marker (a success pattern, or an empty reply that means success): the absence of an error is not a success.");
		}

		if ((DiscardOnEntry || DiscardOnExit) && Lifetime != CandidateLifetime.Session && string.IsNullOrWhiteSpace(DiscardCommand))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(DiscardCommand)}", "Discarding on entry or exit needs a discard command unless the candidate is private to the session.");
		}

		DescriptorChecks.Command(violations, $"{path}.{nameof(DiscardCommand)}", DiscardCommand, required: false);

		if (Reject == RejectModel.DiscardsAll && Lifetime != CandidateLifetime.Session && !DiscardOnExit)
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(Reject)}", "A platform whose rejected sends discard everything has a candidate private to the session, or discards on exit.");
		}

		if (AutomaticRollback && (Lifetime != CandidateLifetime.Shared || string.IsNullOrWhiteSpace(DiscardCommand) || (CandidateDiffCommand is null && DirtyPattern is null)))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(AutomaticRollback)}", "Automatic rollback needs a shared candidate with a discard command and a way to read the candidate.");
		}

		if (Reject == RejectModel.BlockAware)
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(Reject)}", "The block-aware reject model belongs to platforms whose lines take effect when a block ends, not to a candidate platform.");
		}
	}

	private void ValidateNoCandidate(string path, List<PlatformViolation> violations)
	{
		if (Lifetime != CandidateLifetime.None || DiscardOnEntry || DiscardOnExit || AutomaticRollback || DiscardCommand is not null || DirtyPattern is not null || CandidateDiffCommand is not null)
		{
			DescriptorChecks.Add(violations, path, "Only a candidate platform has a candidate lifetime, discard rules, a dirty marker, or a diff command.");
		}

		if (Command is not null || SuccessPatterns.Count > 0 || EmptyReplyIsSuccess || Features != CommitFeatures.None)
		{
			DescriptorChecks.Add(violations, path, "Only a candidate platform has a commit command, success markers, or commit features.");
		}

		if (ProbePromptFirst || LeavesModeAfterCommit || Questions.Count > 0)
		{
			DescriptorChecks.Add(violations, path, "Only a candidate platform has a commit to prepare, to answer questions of, or to leave the mode after.");
		}

		if (Reject == RejectModel.DiscardsAll)
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(Reject)}", "A platform without a candidate has nothing to discard.");
		}
	}

	private void ValidateFeatures(string path, List<PlatformViolation> violations)
	{
		bool comment = Features.HasFlag(CommitFeatures.Comment);
		bool confirmed = Features.HasFlag(CommitFeatures.Confirmed);
		bool check = Features.HasFlag(CommitFeatures.Check);

		if (comment != (CommentTemplate is not null))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(CommentTemplate)}", "The comment template is set exactly when the comment feature is declared.");
		}
		else if (comment && !CommentTemplate!.Contains(COMMENT_TOKEN, StringComparison.Ordinal))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(CommentTemplate)}", $"The template must contain {COMMENT_TOKEN}.");
		}

		if (confirmed != (ConfirmedTemplate is not null))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(ConfirmedTemplate)}", "The confirmed template is set exactly when the confirmed feature is declared.");
		}
		else if (confirmed && !ConfirmedTemplate!.Contains(DELAY_TOKEN, StringComparison.Ordinal))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(ConfirmedTemplate)}", $"The template must contain {DELAY_TOKEN}.");
		}

		if (confirmed != (ConfirmUnit != ConfirmUnit.None))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(ConfirmUnit)}", "The confirm unit is set exactly when the confirmed feature is declared.");
		}

		if (check != (CheckCommand is not null))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(CheckCommand)}", "The check command is set exactly when the check feature is declared.");
		}

		if (comment)
		{
			DescriptorChecks.Command(violations, $"{path}.{nameof(CommentTemplate)}", CommentTemplate);
		}

		if (confirmed)
		{
			DescriptorChecks.Command(violations, $"{path}.{nameof(ConfirmedTemplate)}", ConfirmedTemplate);
		}

		if (check)
		{
			DescriptorChecks.Command(violations, $"{path}.{nameof(CheckCommand)}", CheckCommand);
		}

		if (CommentRejectedCharacters is null || CommentRejectedCharacters.Any(char.IsControl))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(CommentRejectedCharacters)}", "The rejected characters must be a string of printable characters; control characters are always rejected.");
		}
	}
}
