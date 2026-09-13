// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// The description of Cisco IOS XR as a platform (<c>cisco_xr</c>): a router with a candidate configuration that a commit installs.
/// </summary>
/// <remarks>
/// <para>
/// <b>Family pieces.</b> The setup (width, then paging), <c>configure terminal</c>, <c>end</c>, the retrieval of the running configuration and the rejection of a configuration line are the shared ones
/// (<see cref="CiscoPlatform"/>). IOS XR has no privileged mode (the login lands in the exec mode, which is already privileged) and no save command: a commit makes the configuration permanent.
/// </para>
/// <para>
/// <b>Prompts.</b> The prompt starts with the location of the card (<c>RP/0/RP0/CPU0:</c>). The only mode the description recognises is the configuration mode, which is the prompt of any configuration depth
/// and of the configuration of the administration plane (<c>(admin-config)#</c>); the exec prompt of the administration plane, <c>(admin)#</c>, also ends in <c>)#</c> and is not a configuration prompt. A
/// router shows a long host name whole in the privileged and the configuration prompts (recorded on IOS XR 25.3.1 with a host name of 44 characters), so the base prompt is used whole. A platform with
/// a candidate to commit reads the prompt again after a command that enters or leaves a mode, so the description does not take the mode from the prompt that ends the reply.
/// </para>
/// <para>
/// <b>The candidate.</b> Lines typed in the configuration mode are held in a candidate that belongs to the session and is dropped when the session leaves the mode without a commit
/// (<see cref="CandidateLifetime.Session"/>, <see cref="CommitSpec.DiscardOnExit"/>), so a send that is rejected and leaves the mode leaves no line behind (<see cref="RejectModel.DiscardsAll"/>). Leaving the mode
/// with lines in the candidate makes the router ask whether to commit them (<see cref="EXIT_QUESTION_PATTERN"/>); the answer is <c>no</c>. An unanswered question ends in a read timeout, and the read waits for the
/// read timeout of the session.
/// </para>
/// <para>
/// <b>Commit line.</b> <c>commit</c>, with a comment (<c>commit comment text</c>, the text unquoted), a trial that the router rolls back unless it is confirmed (<c>commit confirmed seconds</c>), or both. The options
/// of <c>CiscoXrCommitOptions</c> add <c>replace</c> and a label; the driver composes those lines, and the line of a trial with a comment, as <c>commit [replace] [label L] [confirmed N] [comment C]</c>. The comment
/// comes last, because everything after <c>comment</c> is its text. A <c>?</c> is refused in a comment (<see cref="HELP_KEY"/>): typed on a router (IOS XR 25.3.1) it shows the command help and the line is drawn
/// again without it. The vendor range of a trial is 30 to 300 seconds; the description enforces none, and the router decides. The sources are the Cisco 8000 Series system management command reference
/// (configuration management commands), the command help of IOS XR 25.3.1 and the commit dialogue in the IOS XR script of the test kit.
/// </para>
/// <para>
/// <b>Judging the reply.</b> The commit is a success if the reply is empty or holds only blank lines, if it holds exactly one line with the time and nothing else (<see cref="TIME_LINE_PATTERN"/>): the
/// router prints the time before the output of a command, and a commit that worked prints nothing else; or if it is the reply of a commit that confirms a running trial commit, the line with the time, a blank line
/// and <c>% Confirming commit for trial session.</c> (<see cref="TRIAL_CONFIRMED_PATTERN"/>, recorded on IOS XR 25.3.1). The patterns check the shape of the time and no range, so a month that is not a month passes. This
/// definition is the design of this product. Everything else is a failure that carries the device text in its output. Three markers name the failure when they occur (<see cref="FAILURE_MARKER_PATTERN"/>):
/// an <c>ERROR</c> that starts a line, <c>% Invalid input</c>, and the phrase <c>Failed to</c> anywhere in the reply; a failure without one of them names no marker.
/// </para>
/// <para>
/// <b>Questions during a commit.</b> The router may ask three questions while it commits. Each is answered when its text has arrived completely, which is when it is the last text received: a question that is
/// followed by more text, or that is cut short, is not answered. A commit for a large configuration asks for a confirmation (<see cref="LargeConfiguration"/>, answer <c>y</c>); a commit that finds that other
/// sessions committed in the meantime asks whether to go on (<see cref="OtherCommits"/>, answer <c>n</c>, which declines the commit and fails it); a commit that replaces the running configuration asks for a
/// confirmation (<see cref="Replace"/>, answer <c>yes</c>). The third question belongs to the replace option and is not part of the description: <c>CiscoXrDriver</c> adds it to the plan of a commit that
/// replaces. The questions may come in any order. The texts of the first two have no vendor document and no capture; the evidence is the IOS XR script of the test kit (<c>XrScript</c>:
/// <c>RequireLargeConfigConfirmation</c>, <c>OtherCommitsOccurred</c> and the reply to <c>commit replace</c>).
/// </para>
/// </remarks>
internal static class CiscoXrPlatform
{
	/// <summary>
	/// The prompt of a configuration mode, at the end of the text: <c>(conf</c> or <c>(admin-conf</c> and anything that opens no parenthesis, <c>)</c>, and the hash. The exec prompt of the administration plane,
	/// <c>(admin)#</c>, does not match.
	/// </summary>
	internal const string CONFIG_PROMPT_PATTERN = @"\((?:admin-)?conf[^()\r\n]*\)#[ \t]*\z";

	/// <summary>The key that asks the router for help while a line is typed, so a comment or a label cannot carry it.</summary>
	internal const string HELP_KEY = "?";

	/// <summary>
	/// The reply of a commit that worked: one line with the time and nothing else. It is a weekday of three letters (<c>Mon</c> to <c>Sun</c>), a month of any three letters, a day of one or two digits, the hour,
	/// minute and second as two digits each, an optional point with any number of digits, and a time zone of any characters but blanks. No number is checked against a range.
	/// </summary>
	internal const string TIME_LINE_PATTERN = @"\A" + TIME + @"\z";

	/// <summary>The reply of a commit that confirms a running trial commit: the line with the time, any blank lines, and the line that says the trial is confirmed.</summary>
	internal const string TRIAL_CONFIRMED_PATTERN = @"\A" + TIME + @"[ \t]*(?:\r?\n[ \t]*)+% Confirming commit for trial session\.\z";

	private const string TIME = @"(?:Mon|Tue|Wed|Thu|Fri|Sat|Sun) +[A-Za-z]{3} +[0-9]{1,2} +[0-9]{2}:[0-9]{2}:[0-9]{2}(?:\.[0-9]*)? +\S+";

	/// <summary>The question for a large configuration: the sentence, one or two spaces, <c>Confirm? [y/n][confirm]</c>, and at most blanks, at the end of the text.</summary>
	internal const string LARGE_CONFIGURATION_PATTERN = @"This could be a few minutes if your config is large\. {1,2}Confirm\? \[y/n\]\[confirm\][ \t]*\z";

	/// <summary>
	/// The question about commits from other sessions: the text that says one or more commits occurred, over any number of lines, up to the last line
	/// <c>Do you wish to proceed with this commit anyway? [no]:</c> at the end of the text.
	/// </summary>
	internal const string OTHER_COMMITS_PATTERN = @"One or more commits have occurred[\s\S]*?Do you wish to proceed with this commit anyway\? \[no\]:[ \t]*\z";

	/// <summary>
	/// The question for a commit that replaces the running configuration: the sentence that the commit replaces or removes it, over any number of lines, up to <c>Proceed? [no]:</c> or
	/// <c>Do you wish to proceed? [no]:</c> at the end of the text.
	/// </summary>
	internal const string REPLACE_PATTERN = @"This commit will replace or remove the entire running configuration\.[\s\S]*?(?:Do you wish to proceed|Proceed)\? \[no\]:[ \t]*\z";

	/// <summary>The question that leaving the configuration mode asks when the candidate holds lines: <c>Uncommitted changes found</c> and anything up to a colon that ends the text.</summary>
	internal const string EXIT_QUESTION_PATTERN = @"Uncommitted changes found[^\r\n]*:[ \t]*\z";

	/// <summary>
	/// The markers of a failed commit, in one expression: an <c>ERROR</c> that starts a line after any blanks (the match is the word, without the blanks), <c>% Invalid input</c>, and <c>Failed to</c> anywhere.
	/// It is evaluated with <see cref="RegexOptions.Multiline"/> and case-exactly.
	/// </summary>
	internal const string FAILURE_MARKER_PATTERN = @"ERROR(?<=^[ \t]*ERROR)|% Invalid input|Failed to";

	/// <summary>Gets the question for a large configuration.</summary>
	/// <value>The question of <see cref="LARGE_CONFIGURATION_PATTERN"/>, answered <c>y</c>.</value>
	internal static CommitQuestion LargeConfiguration { get; } = new()
	{
		Pattern = LARGE_CONFIGURATION_PATTERN,
		Answer = "y",
	};

	/// <summary>Gets the question about commits from other sessions.</summary>
	/// <value>The question of <see cref="OTHER_COMMITS_PATTERN"/>, answered <c>n</c>; the answer declines the commit, which then fails.</value>
	internal static CommitQuestion OtherCommits { get; } = new()
	{
		Pattern = OTHER_COMMITS_PATTERN,
		Answer = "n",
		Aborts = true,
	};

	/// <summary>Gets the question for a commit that replaces the running configuration.</summary>
	/// <value>The question of <see cref="REPLACE_PATTERN"/>, answered <c>yes</c>. It is not part of <see cref="Descriptor"/>: only a commit that replaces is meant to answer it.</value>
	internal static CommitQuestion Replace { get; } = new()
	{
		Pattern = REPLACE_PATTERN,
		Answer = "yes",
	};

	/// <summary>Gets the fingerprints of Cisco IOS XR.</summary>
	/// <value>One signature: the product name, which also starts the name of the virtual router.</value>
	internal static IReadOnlyList<DetectionSignature> Fingerprints { get; } =
	[
		new DetectionSignature
		{
			Command = "show version",
			Pattern = @"Cisco IOS XR",
			Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
			Priority = DetectionSignature.SPECIFIC_PRIORITY,
		},
	];

	/// <summary>Gets the description of the platform.</summary>
	/// <value>An immutable descriptor that validates clean.</value>
	internal static PlatformDescriptor Descriptor { get; } = (CiscoPlatform.Common with
	{
		Name = "cisco_xr",
		ConfigFamily = CiscoConfigData.IosXrFamily,
		AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog],
		DialogLogin = CiscoPlatform.DialogLogin,
		Detection = Fingerprints,
		Prompt = CiscoPlatform.Prompt with
		{
			Modes = [new ModeRule { Mode = PlatformMode.Config, Pattern = CONFIG_PROMPT_PATTERN }],
		},
		Enable = null,
		Save = null,
		Retrieval = new ConfigRetrievalSpec { RunningCommand = CiscoPlatform.RUNNING_CONFIG_COMMAND },
		Config = CiscoPlatform.Config with
		{
			ExitRefusalPattern = EXIT_QUESTION_PATTERN,
			ExitRefusalCommand = "no",
		},
		ErrorPatterns =
		[
			CiscoPlatform.Rejection,
			new ErrorPattern
			{
				Pattern = FAILURE_MARKER_PATTERN,
				Options = RegexOptions.Multiline,
				Scope = ErrorScope.Commit,
				Origin = PatternOrigin.Transcript,
				Source = "Cisco IOS XR transcript in TestKit (XrScript::FailCommits, XrScript::RejectCommits)",
			},
		],
		Commit = new CommitSpec
		{
			Model = CommitModel.Candidate,
			Lifetime = CandidateLifetime.Session,
			Reject = RejectModel.DiscardsAll,
			DiscardOnExit = true,
			Command = "commit",
			Features = CommitFeatures.Comment | CommitFeatures.Confirmed,
			CommentTemplate = "commit comment " + CommitSpec.COMMENT_TOKEN,
			CommentRejectedCharacters = HELP_KEY,
			ConfirmedTemplate = "commit confirmed " + CommitSpec.DELAY_TOKEN,
			ConfirmUnit = ConfirmUnit.Seconds,
			SuccessPatterns = [TIME_LINE_PATTERN, TRIAL_CONFIRMED_PATTERN],
			EmptyReplyIsSuccess = true,
			Questions = [LargeConfiguration, OtherCommits],
		},
	}).WithExtension(CiscoXrPortStateProfile.Value);
}
