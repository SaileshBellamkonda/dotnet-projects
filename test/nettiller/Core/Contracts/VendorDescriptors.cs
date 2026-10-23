// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Descriptors of five platforms, written from the behaviour of the vendor drivers, to prove that <see cref="PlatformDescriptor"/> can express them.
/// </summary>
/// <remarks>
/// <para>
/// These are fixtures, not the platform definitions that the library ships (<c>Drivers/Platforms/*.cs</c> of <c>NetTiller.Core</c>), which may differ. They exist so that the contract
/// is tested against real shapes (a shell with sudo, a brace-and-commit CLI with a session candidate, a two-line prompt with a persistent candidate, a Cisco-like vtysh, and IOS itself).
/// The error patterns carry the origin the drivers document for them; the source names are labels for this test, not captured evidence.
/// </para>
/// </remarks>
internal static class VendorDescriptors
{
	/// <summary>The two-line prompt block of Nokia SR Linux: the context line, a line break, and the prompt line up to its terminator.</summary>
	internal const string SRL_PROMPT_BLOCK = @"--\{[^}\n]*\}--\[[^\n]*\]--\n[^\n]*#[ \t]*";

	/// <summary>Creates the descriptor of a Linux shell: the shell is the CLI, and configuring means being root.</summary>
	/// <returns>The descriptor.</returns>
	internal static PlatformDescriptor Linux() => new()
	{
		Name = "linux",
		TemplatePlatform = "linux",
		FileTransferPlatform = "linux",
		SupportsMultipleChannels = true,
		Terminal = new TerminalSpec { RemovesEscapeSequences = true },
		Prompt = new PromptSpec
		{
			Terminators = ["$", "#"],
			Pattern = @"[\$#][ \t]*\z",
			RebaseOnModeChange = true,
			Modes =
			[
				new ModeRule { Mode = PlatformMode.Enable, Pattern = @"(?:^|\S[ \t]*)#[ \t]*\z", Options = RegexOptions.Multiline },
				new ModeRule { Mode = PlatformMode.User, Pattern = @"\$[ \t]*\z" },
			],
		},
		Enable = new EnableSpec
		{
			Command = "sudo -s",
			SecretPattern = @"ssword[^\r\n]*:[ \t]*$",
			SecretPatternOptions = RegexOptions.IgnoreCase | RegexOptions.Multiline,
			ExitCommand = "exit",
		},
		Config = new ConfigSpec { IsEnableMode = true },
		Commit = new CommitSpec { Model = CommitModel.Immediate },
		Detection = [new DetectionSignature { Command = "uname -a", Pattern = "Linux", Priority = 95 }],
	};

	/// <summary>Creates the descriptor of VyOS: a candidate that lives as long as the session, and error patterns taken from captures only.</summary>
	/// <returns>The descriptor.</returns>
	internal static PlatformDescriptor Vyos() => new()
	{
		Name = "vyos",
		Aliases = ["vyatta_vyos", "brocade_vyos"],
		TemplatePlatform = "vyos",
		Prompt = new PromptSpec
		{
			Terminators = ["$", "#", ">"],
			Pattern = @"[\$#>][ \t]*\z",
			Modes = [new ModeRule { Mode = PlatformMode.Config, Pattern = @"#[ \t]*\z" }],
		},
		Setup =
		[
			new SetupStep { Command = "set terminal width 512", Expect = "terminal", VerifyEcho = false, Role = SetupStepRole.Width },
			new SetupStep { Command = "set terminal length 0", Role = SetupStepRole.Paging },
		],
		Config = new ConfigSpec
		{
			EnterCommand = "configure",
			EnterExpect = @"\[edit\]",
			ExitCommand = "exit",
			ExitRefusalPattern = "Cannot exit: configuration modified",
			ExitRefusalCommand = "exit discard",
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
			SuccessPatterns = [@"(?m)^[ \t]*WARNING:"],
			EmptyReplyIsSuccess = true,
		},
		Save = new SaveSpec
		{
			Command = "save",
			RunsIn = PlatformMode.Config,
			SuccessPatterns = [@"Done[ \t]*\z"],
			EmptyReplyIsSuccess = true,
		},
		Detection = [new DetectionSignature { Command = "show version", Pattern = @"Version:[ \t]+VyOS\b", Priority = 99 }],
	};

	/// <summary>Creates the descriptor of Nokia SR Linux: a two-line prompt, a private candidate that outlives the session, and a prompt that marks a dirty candidate.</summary>
	/// <returns>The descriptor.</returns>
	internal static PlatformDescriptor NokiaSrl() => new()
	{
		Name = "nokia_srl",
		TemplatePlatform = "nokia_srl",
		Terminal = new TerminalSpec { RemovesEscapeSequences = true },
		Prompt = new PromptSpec
		{
			Terminators = ["#"],
			Pattern = SRL_PROMPT_BLOCK,
			BlankLineBeforePrompt = true,
			Modes = [new ModeRule { Mode = PlatformMode.Candidate, Pattern = @"--\{[ !+*]*candidate\b" }],
		},
		Setup =
		[
			new SetupStep { Command = "environment complete-on-space false", Expect = SRL_PROMPT_BLOCK },
			new SetupStep { Command = "environment cli-engine type basic", Expect = SRL_PROMPT_BLOCK, RefreshPrompt = true },
		],
		Config = new ConfigSpec
		{
			TargetMode = PlatformMode.Candidate,
			EnterCommand = "enter candidate private",
			EnterExpect = SRL_PROMPT_BLOCK,
			ExitCommand = "enter running",
			ExitExpect = SRL_PROMPT_BLOCK,
		},
		ErrorPatterns =
		[
			new ErrorPattern
			{
				Pattern = @"^[ \t]*(?:Parsing[ \t]+error:|Error(?:[ \t]+in[ \t][^\r\n]*)?:)",
				Options = RegexOptions.Multiline,
				Origin = PatternOrigin.Capture,
				Source = "nokia_srl-26.7.2 lab: parse error and rejected commit",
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
			DirtyPattern = @"--\{[ !+]*\*",
			Command = "commit stay",
			SuccessPatterns = [@"All changes have been committed\.", @"Nothing to commit\."],
		},
		Save = new SaveSpec { Command = "save startup", SuccessPatterns = ["Saved current running configuration"] },
	};

	/// <summary>Creates the descriptor of FRR's <c>vtysh</c>: Cisco-like, no enable mode, lines take effect at once, and a banner that contains a greater-than sign.</summary>
	/// <returns>The descriptor.</returns>
	internal static PlatformDescriptor Frr() => new()
	{
		Name = "frr",
		Prompt = new PromptSpec
		{
			Terminators = ["#"],
			Pattern = @"#[ \t]*\z",
			Modes = [new ModeRule { Mode = PlatformMode.Config, Pattern = @"\)#[ \t]*\z" }],
		},
		Setup = [new SetupStep { Command = "terminal length 0", Role = SetupStepRole.Paging }],
		Config = new ConfigSpec { EnterCommand = "configure terminal", ExitCommand = "end" },
		ErrorPatterns =
		[
			new ErrorPattern
			{
				Pattern = @"^[ \t]*%[ \t]*(?:Unknown[ \t]+command|Command[ \t]+incomplete|Ambiguous[ \t]+command|Can't[ \t]+find[ \t]+interface)(?![\w-])",
				Options = RegexOptions.Multiline,
				Origin = PatternOrigin.Capture,
				Source = "frr-10.7.1 vtysh lab: rejected commands",
			},
		],
		Commit = new CommitSpec { Model = CommitModel.Immediate },
		Save = new SaveSpec { Command = "write memory" },
	};

	/// <summary>Creates the descriptor of Cisco IOS: user and enable modes, a shortened base prompt, and a save that runs in enable mode. Not verified against a live device.</summary>
	/// <returns>The descriptor.</returns>
	internal static PlatformDescriptor CiscoIos() => new()
	{
		Name = "cisco_ios",
		AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog],
		TemplatePlatform = "cisco_ios",
		FileTransferPlatform = "cisco_ios",
		Prompt = new PromptSpec
		{
			Terminators = ["#", ">"],
			BasePromptMaxLength = 16,
			Modes =
			[
				new ModeRule { Mode = PlatformMode.Config, Pattern = @"\)#[ \t]*\z" },
				new ModeRule { Mode = PlatformMode.Enable, Pattern = @"#[ \t]*\z" },
				new ModeRule { Mode = PlatformMode.User, Pattern = @">[ \t]*\z" },
			],
		},
		Setup =
		[
			new SetupStep { Command = "terminal width 511", Expect = "terminal width 511", VerifyEcho = false, Role = SetupStepRole.Width },
			new SetupStep { Command = "terminal length 0", Role = SetupStepRole.Paging },
		],
		Enable = new EnableSpec { Command = "enable", SecretPattern = @"ssword[^\r\n]*:[ \t]*\z", ExitCommand = "disable" },
		Config = new ConfigSpec { EnterCommand = "configure terminal", ExitCommand = "end" },
		ErrorPatterns =
		[
			new ErrorPattern
			{
				Pattern = @"^[ \t]*%[ \t]*(?:Invalid[ \t]+(?:input|command)|Incomplete|Ambiguous[ \t]+command)(?![\w-])",
				Options = RegexOptions.Multiline,
				Origin = PatternOrigin.Transcript,
				Source = "cisco_ios transcript: rejected lines",
			},
		],
		Commit = new CommitSpec { Model = CommitModel.Immediate },
		Save = new SaveSpec { Command = "write mem", RunsIn = PlatformMode.Enable, SuccessPatterns = [@"\[OK\]"] },
		Detection =
		[
			new DetectionSignature { Command = "show version", Pattern = "Cisco IOS Software", Priority = 95 },
			new DetectionSignature { Command = "show version", Pattern = "Cisco Internetwork Operating System Software", Priority = 95 },
		],
	};

	/// <summary>Creates every fixture.</summary>
	/// <returns>The five descriptors.</returns>
	internal static IReadOnlyList<PlatformDescriptor> All() => [Linux(), Vyos(), NokiaSrl(), Frr(), CiscoIos()];

	/// <summary>Finds the mode a prompt means, the way the contract defines it: the first matching rule wins, and no match is the user mode.</summary>
	/// <param name="descriptor">The descriptor.</param>
	/// <param name="prompt">The prompt text.</param>
	/// <returns>The mode.</returns>
	internal static PlatformMode ModeOf(PlatformDescriptor descriptor, string prompt)
	{
		foreach (ModeRule rule in descriptor.Prompt.Modes)
		{
			if (Regex.IsMatch(prompt, rule.Pattern, rule.Options, TimeSpan.FromSeconds(1)))
			{
				return rule.Mode;
			}
		}

		return PlatformMode.User;
	}
}
