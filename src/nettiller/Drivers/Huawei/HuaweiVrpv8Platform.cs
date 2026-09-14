// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

/// <summary>
/// The description of Huawei VRPv8 as a platform (<c>huawei_vrpv8</c>): the views, prompts, paging, save and logout of <see cref="HuaweiPlatform"/> with a candidate configuration that a commit activates.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two-stage configuration.</b> A line typed in the system view goes to a candidate and takes effect when the session commits ("Why Do Command Configurations Fail to Take Effect"). The prompt shows the
/// state: <c>~</c> behind the opening bracket when nothing is pending and <c>*</c> when something is. The candidate belongs to the session, so leaving the system view without a commit drops the lines
/// (<see cref="CommitSpec.DiscardOnExit"/>), and a send that is rejected and leaves the view leaves none of its lines on the device. A send that stays in the system view keeps the lines before the rejected one.
/// Unlike the VRP description, this one reads the prompt again after a command that changes the view, because a prompt that shows the state of the candidate is the answer to the command and not a proof of the view.
/// </para>
/// <para>
/// <b>Commit.</b> <c>commit</c> activates the candidate ("commit"); with a comment the line is <c>commit description "text"</c>. The comment is written between quotes, so the quote and the backslash are refused in it, as is the question mark, which the device reads as a request for help,
/// together with the control characters; a space, an apostrophe, a bracket, a bar, a dollar sign, text beyond ASCII and the Unicode line separator are written as they are. The commit leaves the system view as part of
/// the commit (<c>return</c>), and the reply is judged together with what leaving prints. The wait for the prompt after the commit line is <see cref="COMMIT_TIMEOUT_SECONDS"/> seconds from the line, whatever the read
/// timeout of the session is; a device that stops answering after the line, or a pattern that runs out of match time on its reply, leaves the outcome unknown.
/// </para>
/// <para>
/// <b>Leaving with uncommitted lines.</b> <c>return</c> then asks whether to commit them first, in one of two wordings (<see cref="EXIT_QUESTION_PATTERN"/>), and is answered <c>N</c>: the lines are dropped and the
/// user view is shown. Behind a commit line the same question says that the commit did not take the lines, so the commit fails.
/// </para>
/// <para>
/// <b>Judging the reply.</b> The commit is refused when any line of the reply starts, after optional blanks, with <c>Error:</c>. The wording after it is not read, and the
/// start of the line is what the exception reports as the matched text (HuaweiScript transcript, <c>FailCommits</c>). Apart from the question of <c>return</c> above, nothing else is a refusal. The word in lower case, or after other text on its line, does not refuse the commit, and
/// neither do warnings, notes or the kind of prompt that follows the commit line. The commit is a success when the user view is shown after the commit and the way out of the system view, and no refusal was found.
/// </para>
/// </remarks>
internal static class HuaweiVrpv8Platform
{
	/// <summary>The seconds the prompt after a commit line is waited for. It is fixed and does not depend on the read timeout of the session.</summary>
	internal const int COMMIT_TIMEOUT_SECONDS = 120;

	/// <summary>The commit command.</summary>
	internal const string COMMIT_COMMAND = "commit";

	/// <summary>The words of the question that <c>return</c> asks when the candidate holds uncommitted lines.</summary>
	internal const string UNCOMMITTED_PATTERN = "Uncommitted configurations found";

	/// <summary>That question at the end of the text: the words, the rest of either wording, and the three choices.</summary>
	internal const string EXIT_QUESTION_PATTERN = UNCOMMITTED_PATTERN + @"[^\r\n]*\[Y\(yes\)/N\(no\)/C\(cancel\)\]:[ \t]*\z";

	/// <summary>Gets the fingerprints of Huawei VRP version 8.</summary>
	/// <value>One signature: the short software banner with a version whose number is 8, optionally followed by a point and more digits, and not by another digit.</value>
	/// <remarks>
	/// The version numbers 80 and 18 are other releases, and so is a banner with two blanks before the number. The accuracy is <see cref="DetectionSignature.SPECIFIC_PRIORITY"/>, strictly above that of the platform
	/// it refines (<see cref="HuaweiPlatform.Fingerprints"/>).
	/// </remarks>
	internal static IReadOnlyList<DetectionSignature> Fingerprints { get; } =
	[
		new DetectionSignature
		{
			Command = "display version",
			Pattern = @"VRP \(R\) software, Version 8(?![0-9])",
			Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
			Priority = DetectionSignature.SPECIFIC_PRIORITY,
		},
	];

	/// <summary>Gets the description of the platform.</summary>
	/// <value>An immutable descriptor that validates clean; it holds the port-state profile of <see cref="HuaweiPlatform"/>, which it is derived from.</value>
	internal static PlatformDescriptor Descriptor { get; } = HuaweiPlatform.Descriptor with
	{
		Name = "huawei_vrpv8",
		Aliases = [],
		ConfigFamily = ConfigFamilyId.All,
		Detection = Fingerprints,
		AcceptedLogins = [TransportLoginStyle.TransportAuthenticated],
		DialogLogin = null,
		TemplatePlatform = "huawei_vrpv8",
		TemplateFallbackPlatforms = ["huawei_vrp"],
		Prompt = HuaweiPlatform.Descriptor.Prompt with { TrustsReplyPrompt = false },
		Config = HuaweiPlatform.Config with
		{
			ExitRefusalPattern = EXIT_QUESTION_PATTERN,
			ExitRefusalCommand = "N",
		},
		ErrorPatterns =
		[
			.. HuaweiPlatform.Descriptor.ErrorPatterns,

			// The text of a failed commit is the text of a rejected line: only the reply it is looked for in, and the transcript it comes from, differ.
			HuaweiPlatform.Descriptor.ErrorPatterns[0] with { Scope = ErrorScope.Commit, Source = "HuaweiScript transcript (FailCommits)" },
			new ErrorPattern
			{
				Pattern = UNCOMMITTED_PATTERN,
				Scope = ErrorScope.Commit,
				Origin = PatternOrigin.Capture,
				Source = "VRP 8.180 CE12800 and NE40E lab recordings (return with uncommitted lines)",
			},
		],
		Commit = new CommitSpec
		{
			Model = CommitModel.Candidate,
			Lifetime = CandidateLifetime.Session,
			Reject = RejectModel.DiscardsAll,
			DiscardOnExit = true,
			Command = COMMIT_COMMAND,
			Features = CommitFeatures.Comment,
			CommentTemplate = COMMIT_COMMAND + " description \"" + CommitSpec.COMMENT_TOKEN + "\"",
			CommentRejectedCharacters = "\"\\?",
			LeavesModeAfterCommit = true,
			SuccessPatterns = [HuaweiPlatform.USER_VIEW_PROMPT_PATTERN],
		},
		Timing = HuaweiPlatform.Descriptor.Timing with { CommitTimeout = TimeSpan.FromSeconds(COMMIT_TIMEOUT_SECONDS) },
	};
}
