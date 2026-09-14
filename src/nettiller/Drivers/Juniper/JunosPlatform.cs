// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

/// <summary>
/// The description of Juniper Junos as a platform (<c>juniper_junos</c>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Prompts.</b> The CLI prompt is <c>user@host&gt; </c> in operational mode and <c>user@host# </c> in configuration mode. The pattern asks for the <c>user@host</c> form, so a shell prompt of any other shape and
/// a line of command output are never taken for the CLI prompt. Two kinds of line come before the prompt and belong to it, not to the output above: <c>[edit]</c>, with the place in the hierarchy when there is one, in
/// configuration mode, and a line in braces such as <c>{master:0}</c> or <c>{primary:node0}</c> on a chassis with more than one routing engine or a cluster ("Entering and Exiting Configuration Mode" and the chassis cluster
/// topics of Juniper). The <c>[edit]</c> line is part of the prompt pattern, so the reply to a command ends above it. Either line is also taken off the end of an output (<see cref="PromptSpec.ContextLinePattern"/>), but only when it
/// stands directly above the prompt line, and every line that is made of one pair of braces counts, whatever stands between them.
/// </para>
/// <para>
/// <b>A login can land in a shell.</b> A login of the root user can land in a shell whose prompt ends in <c>%</c> (<c>root@host%</c>, "start shell" of Juniper), a shell can show a bare <c>%</c>, and the shell of
/// Junos OS Evolved ends in <c>$</c>. The platform therefore names a wider prompt for the first read of a session and of a dialog login (<see cref="LOGIN_PROMPT_PATTERN"/>), and
/// <see cref="JuniperJunosDriver"/> decides from the prompt that answers an Enter whether <c>cli</c> is to be sent, and writes no setup command before it has left the shell. The CLI prompt pattern stays narrow, so a shell prompt never ends the reply to a setup command.
/// </para>
/// <para>
/// <b>Session setup.</b> Three settings of the CLI environment are changed, one command each and in this order: paging is switched off, completion on the space key is switched off, and the screen width is set to 511
/// columns ("CLI environment settings" of Juniper). The next command is written only after the CLI prompt has ended the reply to the one before it. An error text from the device still ends at that prompt, so a setting
/// the device refuses does not stop the open. The base prompt is found once the reply to the last command is in.
/// </para>
/// <para>
/// <b>The candidate is shared.</b> Lines typed after <c>configure</c> stay in the one candidate every administrator sees. Leaving the configuration mode with <c>exit configuration-mode</c> while the candidate holds
/// lines asks <c>Exit with uncommitted changes?</c> with the answer choices <c>[yes,no] (yes)</c>. The question is recognised by those first words alone, case-exactly, and the platform answers <c>yes</c>, which leaves the
/// mode and keeps the lines pending. The reply to <c>configure</c> prints <c>Entering configuration mode</c> before the prompt, and the read waits for those words, so a <c>configure</c> that the device refuses (the configuration is locked, the command is not
/// understood) is a read timeout and not a mode that was entered. A rejected line leaves the lines before it in the candidate. <c>show | compare</c> prints nothing when the candidate holds no change and
/// <c>rollback 0</c> discards the lines; the replies to the two commands come from the scripted transcript of the platform and have not been checked against a device.
/// </para>
/// <para>
/// <b>Commit.</b> <c>commit</c> prints <c>commit complete</c> when it worked, with a comment (<c>commit comment "..."</c>), as a check (<c>commit check</c>, which prints <c>configuration check succeeds</c> and applies
/// nothing), and as a trial that the device rolls back after a number of minutes unless it is confirmed (<c>commit confirmed</c>, which prints that the commit will be automatically rolled back in a number of
/// minutes). Each form is judged by its own text, as a case-exact piece of the reply, wherever it stands: a text of another form is no evidence, a trial commit is not done until the device says that it will be rolled back,
/// and an error line in the same reply does not change the verdict. The texts of the check and of the trial come from the scripted transcript of the platform. The comment is quoted, so the quote and the backslash are
/// refused in it together with the control characters.
/// The platform has no save command: a commit makes the configuration permanent.
/// </para>
/// <para>
/// <b>Detection.</b> One fingerprint, which belongs to the description and so exists only while the driver is registered: the reply to <c>show version</c>, with a line that starts with <c>Junos:</c>, one of the package lines of the
/// software, or a line on which the word <c>JUNOS</c> is followed by some text and later by the word <c>Software</c> (<see cref="Fingerprints"/>).
/// </para>
/// <para>
/// <b>Config family.</b> The platform and its alias name the family <c>junos</c> (<see cref="JunosConfigData.Family"/>), whose two rules drop the comments of the last commit and of the last change from a configuration (<see cref="JunosConfigData"/>).
/// </para>
/// <para>
/// <b>Error patterns.</b> A rejected line prints <c>syntax error</c> or <c>unknown command.</c>, and a failed check prints a line that starts with <c>error:</c>. They come from the scripted transcript of the platform,
/// not from a capture of a device (<see cref="PatternOrigin.Transcript"/>).
/// </para>
/// </remarks>
internal static class JunosPlatform
{
	/// <summary>The word every commit line starts with.</summary>
	internal const string COMMIT_COMMAND = "commit";

	/// <summary>The word that makes a commit a check.</summary>
	internal const string CHECK_WORD = "check";

	/// <summary>The word that makes a commit a trial commit.</summary>
	internal const string CONFIRMED_WORD = "confirmed";

	/// <summary>The word that introduces the comment of a commit.</summary>
	internal const string COMMENT_WORD = "comment";

	/// <summary>The word that ends the configuration mode when the commit succeeds.</summary>
	internal const string AND_QUIT_WORD = "and-quit";

	/// <summary>The command that enters the CLI from a shell.</summary>
	internal const string CLI_COMMAND = "cli";

	/// <summary>The command that opens a shell from the CLI.</summary>
	internal const string SHELL_COMMAND = "start shell sh";

	/// <summary>The command that leaves a shell that <see cref="SHELL_COMMAND"/> opened.</summary>
	internal const string SHELL_EXIT_COMMAND = "exit";

	/// <summary>The CLI prompt at the end of the text: the <c>user@host</c> form on a line of its own, then a <c>#</c> or a <c>&gt;</c>, with the <c>[edit]</c> line above it when there is one.</summary>
	internal const string CLI_PROMPT_PATTERN = @"(?:^\[edit[^\]\r\n]*\][ \t\r]*\n)?^[^\s@]+@[^\r\n]*[#>][ \t]*\z";

	/// <summary>The end of any prompt a login can land at: the CLI's or a shell's.</summary>
	internal const string LOGIN_PROMPT_PATTERN = @"[%#$>][ \t]*\z";

	/// <summary>The end of the prompt of a shell.</summary>
	internal const string SHELL_PROMPT_PATTERN = @"[%#$][ \t]*\z";

	/// <summary>A line that belongs to the prompt below it: <c>[edit]</c> with an optional place, or one pair of braces with anything but braces between them.</summary>
	internal const string CONTEXT_LINE_PATTERN = @"^[ \t]*(?:\[edit[^\]\r\n]*\]|\{[^{}\r\n]*\})[ \t\r]*$";

	/// <summary>The words of the reply to <c>configure</c> that say the configuration mode was entered.</summary>
	internal const string ENTER_CONFIG_REPLY = "Entering configuration mode";

	/// <summary>The words of the question that leaving the configuration mode asks while the candidate holds lines.</summary>
	internal const string EXIT_QUESTION_PATTERN = "Exit with uncommitted changes";

	/// <summary>The answer to the question that leaving the configuration mode asks: leave, and keep the lines pending.</summary>
	internal const string EXIT_ANSWER = "yes";

	/// <summary>The text of a successful commit.</summary>
	internal const string COMMIT_SUCCESS_PATTERN = "commit complete";

	/// <summary>The text of a successful check.</summary>
	internal const string CHECK_SUCCESS_PATTERN = "configuration check succeeds";

	/// <summary>The text of a successful trial commit: the device says when it will roll the commit back.</summary>
	internal const string CONFIRMED_SUCCESS_PATTERN = @"commit confirmed will be automatically rolled back in \d+ minutes";

	/// <summary>The rejections at the start of a line: a syntax error, an unknown command, and an error line.</summary>
	internal const string REJECTION_PATTERN = @"^[ \t]*(?:syntax error|unknown command\.|error:)";

	/// <summary>Gets the fingerprints of Junos.</summary>
	/// <value>One signature with four alternatives, matched per line.</value>
	/// <remarks>
	/// <para>
	/// The alternatives are: a line that starts with <c>Junos:</c>; the package lines <c>JUNOS OS Kernel</c> and <c>JUNOS Software Release</c>; and a line on which the word
	/// <c>JUNOS</c> is followed by some text and later by the word <c>Software</c>. A package line that names neither (<c>JUNOS Base OS boot</c>), the two words next to each other
	/// (<c>JUNOS Software</c>) and the name of the Evolved operating system do not match, and neither does <c>Junos:</c> in the middle of a line or after a blank.
	/// </para>
	/// <para>
	/// The last alternative looks for the first <c>JUNOS</c> of a line only: any <c>Software</c> after it counts, so a later <c>JUNOS</c> on the same line cannot decide anything the first did not, and the
	/// line is scanned once however many times the word occurs.
	/// </para>
	/// </remarks>
	internal static IReadOnlyList<DetectionSignature> Fingerprints { get; } =
	[
		new DetectionSignature
		{
			Command = "show version",
			Pattern = @"^Junos:|JUNOS (?:OS Kernel|Software Release)|(?<![^\r\n])(?>[^\r\n]*?\bJUNOS )[^\r\n]* Software\b",
			Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline,
			Priority = DetectionSignature.SPECIFIC_PRIORITY,
		},
	];

	/// <summary>Gets the description of the platform.</summary>
	/// <value>An immutable descriptor that validates clean, with the port-state profile of the platform attached.</value>
	internal static PlatformDescriptor Descriptor { get; } = new PlatformDescriptor
	{
		Name = "juniper_junos",
		ConfigFamily = JunosConfigData.Family,
		Aliases = ["juniper"],
		Detection = Fingerprints,
		AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog],
		DialogLogin = new DialogLoginSpec { PromptPattern = LOGIN_PROMPT_PATTERN },
		TemplatePlatform = "juniper_junos",
		Prompt = new PromptSpec
		{
			Terminators = ["#", ">"],
			Pattern = CLI_PROMPT_PATTERN,
			PatternOptions = RegexOptions.Multiline,
			BasePromptAfterSetup = true,
			ContextLinePattern = CONTEXT_LINE_PATTERN,
			ContextLinePatternOptions = RegexOptions.IgnoreCase,
			Modes = [new ModeRule { Mode = PlatformMode.Config, Pattern = @"#[ \t]*\z" }],
		},
		Setup =
		[
			new SetupStep { Command = "set cli screen-length 0", Role = SetupStepRole.Paging },
			new SetupStep { Command = "set cli complete-on-space off" },
			new SetupStep { Command = "set cli screen-width 511", Role = SetupStepRole.Width },
		],
		Retrieval = new ConfigRetrievalSpec { RunningCommand = "show configuration" },
		Config = new ConfigSpec
		{
			EnterCommand = "configure",
			EnterExpect = ENTER_CONFIG_REPLY,
			ExitCommand = "exit configuration-mode",
			ExitRefusalPattern = EXIT_QUESTION_PATTERN,
			ExitRefusalCommand = EXIT_ANSWER,
		},
		ErrorPatterns =
		[
			new ErrorPattern
			{
				Pattern = REJECTION_PATTERN,
				Options = RegexOptions.Multiline,
				Origin = PatternOrigin.Transcript,
				Source = "juniper_junos scripted transcript: a syntax error, an unknown command, and the error line of a failed commit check-out",
			},
		],
		Commit = new CommitSpec
		{
			Model = CommitModel.Candidate,
			Lifetime = CandidateLifetime.Shared,
			AutomaticRollback = true,
			DiscardCommand = "rollback 0",
			CandidateDiffCommand = "show | compare",
			Command = COMMIT_COMMAND,
			Features = CommitFeatures.Comment | CommitFeatures.Confirmed | CommitFeatures.Check,
			CommentTemplate = COMMIT_COMMAND + " " + COMMENT_WORD + " \"" + CommitSpec.COMMENT_TOKEN + "\"",
			CommentRejectedCharacters = "\"\\",
			ConfirmedTemplate = COMMIT_COMMAND + " " + CONFIRMED_WORD + " " + CommitSpec.DELAY_TOKEN,
			ConfirmUnit = ConfirmUnit.Minutes,
			CheckCommand = COMMIT_COMMAND + " " + CHECK_WORD,
			SuccessPatterns = [COMMIT_SUCCESS_PATTERN],
			ConfirmedSuccessPatterns = [CONFIRMED_SUCCESS_PATTERN],
			CheckSuccessPatterns = [CHECK_SUCCESS_PATTERN],
		},
	}.WithExtension(JunosPortStateProfile.Value);
}
