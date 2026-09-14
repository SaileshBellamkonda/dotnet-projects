// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Nokia;

/// <summary>
/// The description of Nokia SR Linux as a platform.
/// </summary>
/// <remarks>
/// <para>
/// <b>Prompt.</b> The prompt has two lines: a context line such as <c>--{ + running }--[  ]--</c> or <c>--{ * candidate private private-admin }--[  ]--</c>, then <c>A:admin@host# </c>. The flags in the
/// context line come first: <c>+</c> marks running configuration that is not saved to the startup configuration, <c>*</c> marks uncommitted lines in the candidate, and a word in brackets such as
/// <c>[FACTORY]</c> (no startup configuration) can precede them. The prompt pattern covers both lines,
/// so a reply is read to the end of the pair; the base prompt is the second line without its <c>#</c>, and the engine strips both lines and the blank line above them from the output of a command
/// (<see cref="PromptSpec.BlankLineBeforePrompt"/>). The pattern names no host, so a host name that a commit changes does not matter, and a <c>#</c> inside a reply (the options a parse error lists include
/// <c>'#'</c>) cannot end a read, because the context line must come before it.
/// </para>
/// <para>
/// <b>Session setup.</b> Until the CLI engine is switched to the plain one, the device redraws its prompt with cursor movements and asks the terminal for the cursor position, so the escape sequences
/// are removed from everything the device prints. The two steps turn off complete-on-space and switch to <c>environment cli-engine type basic</c>; the device prints a warning that the terminal cannot answer
/// the cursor position request, and the base prompt is read after both steps because the plain engine draws it differently. Output is not paged, and <c>terminal length 0</c> is a parse error, so there is no
/// paging step. Commands need absolute paths (<c>set / ...</c>, <c>show /version</c>): from another context they fail with <c>Parsing error</c>.
/// </para>
/// <para>
/// <b>The candidate outlives the session.</b> The candidate of <c>enter candidate private</c> is named after the account, so every session of the account shares it and survives it. The driver
/// therefore enters a named candidate of its own (<see cref="NokiaSrlDriver"/>). A candidate that holds lines still survives the session, so the engine
/// discards when it enters the mode from outside it and when it leaves it (<see cref="CommitSpec.DiscardOnEntry"/>, <see cref="CommitSpec.DiscardOnExit"/>, <c>discard stay</c>), reading the <c>*</c> flag of
/// the context line to tell. A rejected line leaves the session in the mode and the engine discards, so the device holds none of the lines of the send (<see cref="RejectModel.DiscardsAll"/>).
/// </para>
/// <para>
/// <b>Commit.</b> <c>commit stay</c> applies the candidate and keeps the session in it; the device starts a new transaction. Success is the device's own text, <c>All changes have been committed.</c>, or
/// <c>Nothing to commit.</c>, a successful no-op; a reply with neither is a failure. The comment syntax of the commit is not verified against a device, so a comment is refused before anything is sent.
/// </para>
/// <para>
/// <b>Save.</b> <c>save startup</c> works from the running datastore and from the candidate, saves the running configuration, and prints <c>Saved current running configuration</c>; an Enter is written
/// first, so the prompt of the command before it cannot end the read of the reply. The session logs out with <c>quit</c>: <c>exit</c> inside a candidate that holds changes does nothing.
/// </para>
/// <para>
/// <b>Detection.</b> Two fingerprints, each one only this platform prints: the welcome line of the CLI, which is printed at login (the CLI starts after the line of the last login, so the line can arrive after a pause), and the operating system line in the reply to
/// <c>show version</c>.
/// </para>
/// <para>
/// <b>Error patterns come from captures only.</b> A line the CLI does not parse prints <c>Parsing error: Unknown token ...</c>; a commit the device rejects prints <c>Error in &lt;path&gt;:</c> and
/// <c>Error: Commit failed</c>. The text of a rejected commit is also a rejection of a configuration line for the engine that reads it, so the configuration-line pattern covers both.
/// </para>
/// </remarks>
internal static class NokiaSrlPlatform
{
	/// <summary>The context line, a line break, and the prompt line up to its terminator: the end of every reply.</summary>
	internal const string PROMPT_BLOCK = @"--\{[^}\n]*\}--\[[^\n]*\]--\n[^\n]*#[ \t]*";

	/// <summary>Gets the fingerprints of Nokia SR Linux.</summary>
	/// <value>Two signatures: the welcome line of the CLI printed at login, and the operating system name in the reply to <c>show version</c>.</value>
	/// <remarks>The CLI starts after the line of the last login, so the welcome line can arrive after a pause.</remarks>
	internal static IReadOnlyList<DetectionSignature> Fingerprints { get; } =
	[
		new DetectionSignature
		{
			Source = DetectionSource.LoginText,
			Pattern = @"Welcome to the Nokia SR Linux CLI",
			Priority = DetectionSignature.SPECIFIC_PRIORITY,
		},
		new DetectionSignature
		{
			Command = "show version",
			Pattern = @"^OS\s*:\s*SR Linux",
			Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline,
			Priority = DetectionSignature.SPECIFIC_PRIORITY,
		},
	];

	/// <summary>Gets the description of the platform.</summary>
	/// <value>An immutable descriptor that validates clean, with the port-state profile of the platform attached.</value>
	internal static PlatformDescriptor Descriptor { get; } = new PlatformDescriptor
	{
		Name = "nokia_srl",
		Detection = Fingerprints,
		Terminal = new TerminalSpec { RemovesEscapeSequences = true, LogoutCommand = "quit" },
		Prompt = new PromptSpec
		{
			Terminators = ["#"],
			Pattern = PROMPT_BLOCK + @"\z",
			BlankLineBeforePrompt = true,
			BasePromptAfterSetup = true,
			TrustsReplyPrompt = true,
			// Flags such as "[FACTORY]" and "+" come before the mode word.
			Modes = [new ModeRule { Mode = PlatformMode.Candidate, Pattern = @"--\{[^}\n]*\bcandidate\b" }],
		},
		Setup =
		[
			new SetupStep { Command = "environment complete-on-space false" },
			new SetupStep { Command = "environment cli-engine type basic" },
		],
		Retrieval = new ConfigRetrievalSpec { RunningCommand = "info from running /" },
		Config = new ConfigSpec
		{
			TargetMode = PlatformMode.Candidate,
			EnterCommand = "enter candidate private",
			ExitCommand = "enter running",
		},
		ErrorPatterns =
		[
			new ErrorPattern
			{
				Pattern = @"^[ \t]*(?:Parsing[ \t]+error:|Error(?:[ \t]+in[ \t][^\r\n]*)?:)",
				Options = RegexOptions.Multiline,
				Origin = PatternOrigin.Capture,
				Source = "nokia_srl-26.7.2 lab: a set with an unknown token, a rejected commit",
			},
			new ErrorPattern
			{
				Pattern = @"Commit failed",
				Scope = ErrorScope.Commit,
				Origin = PatternOrigin.Capture,
				Source = "nokia_srl-26.7.2 lab: commit of a candidate the device rejects",
			},
		],
		Commit = new CommitSpec
		{
			Model = CommitModel.Candidate,
			Lifetime = CandidateLifetime.Persistent,
			Reject = RejectModel.DiscardsAll,
			DiscardOnEntry = true,
			DiscardOnExit = true,
			DiscardCommand = "discard stay",
			// Any "*" among the flags inside the braces, so that no other flag can hide it.
			DirtyPattern = @"--\{[^}\n]*\*",
			Command = "commit stay",
			SuccessPatterns = [@"All changes have been committed\.", @"Nothing to commit\."],
		},
		Save = new SaveSpec
		{
			Command = "save startup",
			ProbePromptFirst = true,
			SuccessPatterns = ["Saved current running configuration"],
		},
	}.WithExtension(NokiaSrlPortStateProfile.Value);
}
