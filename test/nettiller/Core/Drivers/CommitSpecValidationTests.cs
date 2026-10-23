// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the validation of the commit part of a platform description: every rule of <see cref="CommitSpec"/> fires on its own member and with its own sentence, and a part that
/// keeps the rules is not reported.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommitSpecValidationTests
{
	private const string DEFINED_VALUES = "The model, lifetime, reject model, and confirm unit must be defined values.";

	private const string ONLY_CANDIDATE_COMMAND = "Only a candidate platform has a commit command, success markers, or commit features.";

	private const string ONLY_CANDIDATE_PREPARES = "Only a candidate platform has a commit to prepare, to answer questions of, or to leave the mode after.";

	private const string ONLY_CONFIRMED_DELAY = "Only a platform with confirmed commits has a smallest delay or a marker for them.";

	/// <summary>A candidate part with nothing but what a candidate needs; each row below changes one thing about it.</summary>
	private static readonly CommitSpec _candidate = new() { Model = CommitModel.Candidate, Lifetime = CandidateLifetime.Session, Command = "commit", EmptyReplyIsSuccess = true };

	/// <summary>A candidate part with the confirmed feature declared completely.</summary>
	private static readonly CommitSpec _confirmedCandidate = _candidate with { Features = CommitFeatures.Confirmed, ConfirmedTemplate = "commit confirmed {delay}", ConfirmUnit = ConfirmUnit.Seconds };

	private static readonly Dictionary<string, (CommitSpec Spec, string Path, string Message)> _broken = new(StringComparer.Ordinal)
	{
		["model-undefined"] = (new CommitSpec { Model = (CommitModel)99 }, "Commit", DEFINED_VALUES),
		["lifetime-undefined"] = (_candidate with { Lifetime = (CandidateLifetime)99 }, "Commit", DEFINED_VALUES),
		["reject-undefined"] = (_candidate with { Reject = (RejectModel)99 }, "Commit", DEFINED_VALUES),
		["confirm-unit-undefined"] = (_confirmedCandidate with { ConfirmUnit = (ConfirmUnit)99 }, "Commit", DEFINED_VALUES),
		["confirm-minimum-zero"] = (_confirmedCandidate with { ConfirmMinimum = 0 }, "Commit.ConfirmMinimum", "The smallest delay must be at least one unit."),
		["confirm-minimum-without-confirmed"] = (_candidate with { ConfirmMinimum = 2 }, "Commit", ONLY_CONFIRMED_DELAY),
		["confirmed-markers-without-confirmed"] = (_candidate with { ConfirmedSuccessPatterns = ["confirmed"] }, "Commit", ONLY_CONFIRMED_DELAY),
		["check-markers-without-check"] = (
			_candidate with { CheckSuccessPatterns = ["check passed"] },
			"Commit.CheckSuccessPatterns",
			"The check markers are set exactly when the check feature is declared: a check is a success only when the device says so."),
		["check-feature-without-markers"] = (
			_candidate with { Features = CommitFeatures.Check, CheckCommand = "commit check" },
			"Commit.CheckSuccessPatterns",
			"The check markers are set exactly when the check feature is declared: a check is a success only when the device says so."),
		["discard-all-without-session-or-exit"] = (
			_candidate with { Lifetime = CandidateLifetime.Persistent, Reject = RejectModel.DiscardsAll },
			"Commit.Reject",
			"A platform whose rejected sends discard everything has a candidate private to the session, or discards on exit."),
		["discard-all-shared-without-exit"] = (
			_candidate with { Lifetime = CandidateLifetime.Shared, Reject = RejectModel.DiscardsAll },
			"Commit.Reject",
			"A platform whose rejected sends discard everything has a candidate private to the session, or discards on exit."),
		["block-aware-on-a-candidate"] = (
			_candidate with { Reject = RejectModel.BlockAware },
			"Commit.Reject",
			"The block-aware reject model belongs to platforms whose lines take effect when a block ends, not to a candidate platform."),
		["immediate-with-command"] = (new CommitSpec { Model = CommitModel.Immediate, Command = "commit" }, "Commit", ONLY_CANDIDATE_COMMAND),
		["immediate-with-success-markers"] = (new CommitSpec { Model = CommitModel.Immediate, SuccessPatterns = ["saved"] }, "Commit", ONLY_CANDIDATE_COMMAND),
		["immediate-with-empty-reply-success"] = (new CommitSpec { Model = CommitModel.Immediate, EmptyReplyIsSuccess = true }, "Commit", ONLY_CANDIDATE_COMMAND),
		["immediate-with-features"] = (
			new CommitSpec { Model = CommitModel.Immediate, Features = CommitFeatures.Comment, CommentTemplate = "save " + CommitSpec.COMMENT_TOKEN },
			"Commit",
			ONLY_CANDIDATE_COMMAND),
		["immediate-with-prompt-probe"] = (new CommitSpec { Model = CommitModel.Immediate, ProbePromptFirst = true }, "Commit", ONLY_CANDIDATE_PREPARES),
		["immediate-leaving-the-mode"] = (new CommitSpec { Model = CommitModel.Immediate, LeavesModeAfterCommit = true }, "Commit", ONLY_CANDIDATE_PREPARES),
		["immediate-with-questions"] = (
			new CommitSpec { Model = CommitModel.Immediate, Questions = [new CommitQuestion { Pattern = "Proceed", Answer = "y" }] },
			"Commit",
			ONLY_CANDIDATE_PREPARES),
		["immediate-discarding-all"] = (new CommitSpec { Model = CommitModel.Immediate, Reject = RejectModel.DiscardsAll }, "Commit.Reject", "A platform without a candidate has nothing to discard."),
		["comment-template-without-token"] = (
			_candidate with { Features = CommitFeatures.Comment, CommentTemplate = "commit comment" },
			"Commit.CommentTemplate",
			"The template must contain {comment}."),
		["confirmed-template-without-feature"] = (
			_candidate with { ConfirmedTemplate = "commit confirmed {delay}" },
			"Commit.ConfirmedTemplate",
			"The confirmed template is set exactly when the confirmed feature is declared."),
		["confirmed-template-without-token"] = (
			_confirmedCandidate with { ConfirmedTemplate = "commit confirmed" },
			"Commit.ConfirmedTemplate",
			"The template must contain {delay}."),
		["check-command-without-feature"] = (
			_candidate with { CheckCommand = "commit check" },
			"Commit.CheckCommand",
			"The check command is set exactly when the check feature is declared."),
		["rejected-characters-with-a-control-character"] = (
			_candidate with { CommentRejectedCharacters = "\t" },
			"Commit.CommentRejectedCharacters",
			"The rejected characters must be a string of printable characters; control characters are always rejected."),
		["rejected-characters-null"] = (
			_candidate with { CommentRejectedCharacters = null! },
			"Commit.CommentRejectedCharacters",
			"The rejected characters must be a string of printable characters; control characters are always rejected."),
	};

	private static readonly Dictionary<string, CommitSpec> _valid = new(StringComparer.Ordinal)
	{
		["no-commit"] = new CommitSpec(),
		["immediate"] = new CommitSpec { Model = CommitModel.Immediate },
		["candidate-minimal"] = _candidate,
		["candidate-keeping-accepted-lines"] = _candidate with { Reject = RejectModel.KeepsAccepted },
		["discard-all-private-to-the-session"] = _candidate with { Reject = RejectModel.DiscardsAll },
		["discard-all-persistent-discarding-on-exit"] = _candidate with
		{
			Lifetime = CandidateLifetime.Persistent,
			Reject = RejectModel.DiscardsAll,
			DiscardOnExit = true,
			DiscardCommand = "discard",
		},
		["discard-all-shared-discarding-on-exit"] = _candidate with
		{
			Lifetime = CandidateLifetime.Shared,
			Reject = RejectModel.DiscardsAll,
			DiscardOnExit = true,
			DiscardCommand = "discard",
		},
		["comment-rejecting-a-space"] = _candidate with { Features = CommitFeatures.Comment, CommentTemplate = "commit comment " + CommitSpec.COMMENT_TOKEN, CommentRejectedCharacters = " " },
		["comment-rejecting-letters"] = _candidate with { Features = CommitFeatures.Comment, CommentTemplate = "commit comment " + CommitSpec.COMMENT_TOKEN, CommentRejectedCharacters = "ab" },
		["comment-declared-completely"] = _candidate with { Features = CommitFeatures.Comment, CommentTemplate = "commit comment " + CommitSpec.COMMENT_TOKEN, CommentRejectedCharacters = "\"" },
		["confirmed-declared-completely"] = _confirmedCandidate with { ConfirmMinimum = 2, ConfirmedSuccessPatterns = ["confirmed"] },
		["check-declared-completely"] = _candidate with { Features = CommitFeatures.Check, CheckCommand = "commit check", CheckSuccessPatterns = ["check passed"] },
	};

	/// <summary>Gets the name of every rule row; a row that is added to the table is run without a second list.</summary>
	public static TheoryData<string> BrokenRows => [.. _broken.Keys];

	/// <summary>Gets the name of every part that keeps the rules.</summary>
	public static TheoryData<string> ValidRows => [.. _valid.Keys];

	private static List<PlatformViolation> Validate(CommitSpec spec)
	{
		List<PlatformViolation> violations = [];
		spec.Validate("Commit", violations);
		return violations;
	}

	/// <summary>
	/// Verifies that a part which breaks exactly one rule is reported once, at the member of the rule and with the sentence of the rule.
	/// </summary>
	/// <param name="row">The name of the row.</param>
	[Theory]
	[MemberData(nameof(BrokenRows))]
	public void Validate_WithOneBrokenRule_ReportsThatRuleOnce(string row)
	{
		// Arrange
		(CommitSpec spec, string path, string message) = _broken[row];

		// Act
		List<PlatformViolation> violations = Validate(spec);

		// Assert
		PlatformViolation violation = Assert.Single(violations);
		Assert.Equal(path, violation.Path);
		Assert.Equal(message, violation.Message);
	}

	/// <summary>
	/// Verifies that a part that keeps every rule is not reported, so a rule cannot fire on a combination the platforms legitimately use.
	/// </summary>
	/// <param name="row">The name of the row.</param>
	[Theory]
	[MemberData(nameof(ValidRows))]
	public void Validate_WithAPartThatKeepsTheRules_FindsNoProblem(string row)
	{
		// Act
		List<PlatformViolation> violations = Validate(_valid[row]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a zero delay on a platform without the confirmed feature breaks both rules that apply to it, in the order of the validation: the bound of the delay and the missing feature.
	/// </summary>
	[Fact]
	public void Validate_WithAZeroDelayAndNoConfirmedFeature_ReportsTheBoundAndTheMissingFeature()
	{
		// Act
		List<PlatformViolation> violations = Validate(_candidate with { ConfirmMinimum = 0 });

		// Assert
		Assert.Equal(["Commit.ConfirmMinimum", "Commit"], violations.Select(static violation => violation.Path));
		Assert.Equal(["The smallest delay must be at least one unit.", ONLY_CONFIRMED_DELAY], violations.Select(static violation => violation.Message));
	}
}
