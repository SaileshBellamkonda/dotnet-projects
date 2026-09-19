// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

/// <summary>
/// The description of VyOS as a platform.
/// </summary>
/// <remarks>
/// <para>
/// <b>Prompts.</b> The operational prompt is <c>user@host:~$ </c>; the configuration prompt is <c>user@host# </c> below a context line, <c>[edit]</c>, that ends in <c>\r\r\n</c>. The prompt pattern
/// covers the context line, so the reply to a configuration line never carries it. The base prompt is <c>user@host</c> in both modes: everything from the first colon on, the working directory, is stripped.
/// </para>
/// <para>
/// <b>Terminal.</b> Current releases wrap their replies in bracketed-paste sequences, so escape sequences are removed from everything the device prints; a commit or a save that printed nothing is then
/// read as an empty reply.
/// </para>
/// <para>
/// <b>Session setup.</b> The terminal width is set first and paging is turned off second, and neither step checks its echo, which can be wrapped while the width is not set yet. The width step ends at the
/// operational prompt. VyOS can repaint the line it was given a moment after the echo, with no prompt behind it, so the paging step ends at the text of its command and not at a prompt, and then waits for the
/// channel to be quiet.
/// </para>
/// <para>
/// <b>The candidate belongs to the session.</b> Lines typed after <c>configure</c> are private to the CLI session and are dropped with it (<see cref="CandidateLifetime.Session"/>), so leaving the mode
/// with uncommitted lines is refused with <c>Cannot exit: configuration modified</c> and answered with <c>exit discard</c>. A send that does not commit therefore stays in the mode
/// (<see cref="CommitSpec.DiscardOnExit"/>). The device prints a rejected line and nothing else, so a line that was accepted before it is still staged (<see cref="RejectModel.DiscardsAll"/> applies to
/// leaving the mode, which drops everything). The reply to <c>exit</c> ends at the operational prompt, which a device that ignores the command never prints, so a reply that does not end there is
/// left to the check of the mode (<see cref="ConfigSpec.ExitTimeoutDefersToModeCheck"/>).
/// </para>
/// <para>
/// <b>Commit.</b> The prompt of a commit arrives late (after more than two seconds, in a later chunk), so the reply is read to the prompt and not to a pause. A commit that worked prints nothing, or
/// <c>WARNING:</c> lines, or <c>No configuration changes to commit</c> when nothing was staged (a second identical send is a commit like any other); one that did not prints the validation report and <c>Commit failed</c>. The comment is double-quoted, and the CLI is a shell, so a character that would still expand inside the
/// quotes (<c>$</c>, the backtick, <c>!</c>) is refused together with the quote and the backslash. A bare Enter is written before the commit line, because the stale prompt of the previous command would
/// otherwise be read as the end of the reply.
/// </para>
/// <para>
/// <b>Save.</b> <c>save</c> runs in the configuration mode and prints nothing when it worked (older releases print <c>Done</c>); the session leaves the mode afterwards. A bare Enter is written before the
/// command, so that a prompt left over from the previous one is not read as the reply. The warning that <c>exit</c> prints about unsaved changes is no evidence either way, which is why the save is judged
/// from its own reply.
/// </para>
/// <para>
/// <b>Error patterns.</b> A rejected <c>set</c> prints <c>Configuration path: [x] is not valid</c> and <c>Set failed</c>; a commit the device rejects ends in
/// <c>Commit failed</c> or <c>Failed to generate committed config</c>. An operational command that the shell does not know prints
/// <c>Invalid command: ...</c>. A line that is only invalid at commit time is accepted silently, so it has no pattern of its own. Those texts were captured. A commit refused because another
/// commit holds the configuration prints <c>Configuration system temporarily locked due to another commit in progress</c> and no <c>Commit failed</c>; a third pattern names it. That text comes from a
/// public forum post, not from a capture.
/// </para>
/// </remarks>
internal static class VyosPlatform
{
	/// <summary>The text VyOS prints when it refuses to leave the configuration mode with uncommitted lines.</summary>
	internal const string EXIT_REFUSAL_PATTERN = @"Cannot exit: configuration modified[\s\S]*#[ \t]*\z";

	/// <summary>Gets the fingerprints of VyOS.</summary>
	/// <value>Two signatures: the greeting printed at login, and the product name in the reply to <c>show version</c>.</value>
	/// <remarks>The greeting makes a probe unnecessary. A VyOS login shell answers <c>uname -a</c> with a Linux kernel line as well, which is why the platform is recognized before that command is asked.</remarks>
	internal static IReadOnlyList<DetectionSignature> Fingerprints { get; } =
	[
		new DetectionSignature
		{
			Source = DetectionSource.LoginText,
			Pattern = @"Welcome to VyOS!",
			Priority = DetectionSignature.SPECIFIC_PRIORITY,
		},
		new DetectionSignature
		{
			Command = "show version",
			Pattern = @"^Version:[ \t]+VyOS\b",
			Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline,
			Priority = DetectionSignature.SPECIFIC_PRIORITY,
		},
	];

	/// <summary>Gets the description of the platform.</summary>
	/// <value>An immutable descriptor that validates clean, with the port-state profile of the platform attached.</value>
	internal static PlatformDescriptor Descriptor { get; } = new PlatformDescriptor
	{
		Name = "vyos",
		ConfigFamily = ConfigFamilyId.None,
		Aliases = ["vyatta_vyos", "brocade_vyos"],
		// Current releases wrap replies in bracketed-paste sequences, which would turn an empty reply to commit or save into output.
		Terminal = new TerminalSpec { RemovesEscapeSequences = true },
		Prompt = new PromptSpec
		{
			// The characters the pattern below ends a prompt at, so that every text it takes for a prompt can be read as one.
			Terminators = ["$", "#", ">"],
			Pattern = @"(?:^\[edit\][ \t\r]*\n)?[^\n]*?[\$#>][ \t]*\z",
			PatternOptions = RegexOptions.Multiline,
			// A user or host name holds no colon, so the first one starts the working directory of the operational prompt.
			BasePromptStrip = ":.*",
			Modes = [new ModeRule { Mode = PlatformMode.Config, Pattern = @"#[ \t]*\z" }],
		},
		Setup =
		[
			// The echo may be wrapped before the width is set, so the prompt ends this step.
			new SetupStep { Command = "set terminal width 512", Expect = @"\$[ \t]*\z", VerifyEcho = false, Role = SetupStepRole.Width },

			// Ends at the command text: a repaint with no prompt behind it would make a read to the prompt time out.
			new SetupStep { Command = "set terminal length 0", Expect = "terminal length", VerifyEcho = false, Settle = TimeSpan.FromMilliseconds(300), Role = SetupStepRole.Paging },
		],
		Retrieval = new ConfigRetrievalSpec { RunningCommand = "show configuration" },
		Config = new ConfigSpec
		{
			EnterCommand = "configure",
			EnterExpect = @"\[edit\]",
			ExitCommand = "exit",
			ExitExpect = @"\$[ \t]*\z",
			ExitRefusalPattern = EXIT_REFUSAL_PATTERN,
			ExitRefusalCommand = "exit discard",
			ExitTimeoutDefersToModeCheck = true,
		},
		ErrorPatterns =
		[
			new ErrorPattern
			{
				Pattern = @"^[ \t]*(?:Configuration[ \t]+path:(?=[^\r\n]*\bis[ \t]+not[ \t]+valid)|Set[ \t]+failed)(?![\w-])",
				Options = RegexOptions.Multiline,
				Origin = PatternOrigin.Capture,
				Source = "vyos-2026.03 lab: set with an invalid path",
			},
			new ErrorPattern
			{
				Pattern = @"Failed to generate committed config|Commit failed",
				Scope = ErrorScope.Commit,
				Origin = PatternOrigin.Capture,
				Source = "vyos-2026.03 lab: commit of a candidate the device rejects",
			},

			// A commit refused by the lock prints no "Commit failed"; this names it even beside a warning, which marks a reply as a success.
			new ErrorPattern
			{
				Pattern = @"^[ \t]*Configuration system temporarily locked due to another commit in progress",
				Options = RegexOptions.Multiline,
				Scope = ErrorScope.Commit,
				Origin = PatternOrigin.Documentation,
				Source = "https://forum.vyos.io/t/configuration-system-temporarily-locked-due-to-another-commit-in-progress-with-container-environment/9235",
			},

			// The reply to an operational command the shell does not know, for example one run from the configuration mode.
			new ErrorPattern
			{
				Pattern = @"^[ \t]*Invalid[ \t]+command:",
				Options = RegexOptions.Multiline,
				Origin = PatternOrigin.Capture,
				Source = "recorded VyOS session: an operational command with a misspelled word",
			},
		],
		Commit = new CommitSpec
		{
			Model = CommitModel.Candidate,
			Lifetime = CandidateLifetime.Session,
			Reject = RejectModel.DiscardsAll,
			DiscardOnExit = true,
			Command = "commit",
			Features = CommitFeatures.Comment,
			CommentTemplate = "commit comment \"" + CommitSpec.COMMENT_TOKEN + "\"",
			CommentRejectedCharacters = "\"\\$`!",
			SuccessPatterns = [@"(?m)^[ \t]*WARNING:", @"(?m)^[ \t]*No configuration changes to commit"],
			EmptyReplyIsSuccess = true,
			ProbePromptFirst = true,
		},
		Save = new SaveSpec
		{
			Command = "save",
			RunsIn = PlatformMode.Config,
			// A line of its own that ends the reply; any other text is the report of a failed save.
			SuccessPatterns = [@"(?:\A|\n)[ \t]*Done\s*\z"],
			EmptyReplyIsSuccess = true,
			ProbePromptFirst = true,
			LeavesMode = true,
		},
		Detection = Fingerprints,
	}.WithExtension(VyosPortStateProfile.Value);
}
