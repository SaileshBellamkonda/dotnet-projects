// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The descriptions of a Cisco platform for the tests of the core that need a device with an IOS-style CLI as the base of a driver of their own making: the one a host with the default drivers holds, and the shared
/// description that the Cisco platforms are put together from.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Ios"/> is the description the registry of every driver (<see cref="AllDrivers"/>) answers, read through its public members: the Cisco package keeps its platform classes to itself, and the core must not need them.
/// </para>
/// <para>
/// <see cref="Common"/> is the description that the platforms with a Cisco-style command line start from (a prompt that ends in <c>&gt;</c> or <c>#</c> with the mode in parentheses in front of the <c>#</c>, the terminal width and paging
/// steps, <c>enable</c>, <c>configure terminal</c>, the percent-sign rejections, the save, and the commands that display the configurations). It is written out here from the public descriptor model, so a test of a login flow, of a
/// prompt rule or of a context switch has a platform to start from that names no type of the Cisco package and does not move when that package changes its own platforms.
/// </para>
/// </remarks>
internal static class CiscoDescriptors
{
	private const string REJECTION_PATTERN = @"^[ \t]*% *(?:Invalid input|Invalid command|Incomplete\b|Ambiguous command)";

	private const string SAVE_ERROR_PATTERN = @"^[ \t]*% *Error\b";

	private static readonly ConfigRetrievalSpec _retrieval = new()
	{
		RunningCommand = "show running-config",
		StartupCommand = "show startup-config",
	};

	/// <summary>Gets the description of Cisco IOS.</summary>
	/// <value>The description that the registry of every driver holds for <c>cisco_ios</c>.</value>
	internal static PlatformDescriptor Ios => AllDrivers.Registry.Resolve("cisco_ios").Platform;

	/// <summary>Gets the pattern that recognises a rejected configuration line.</summary>
	/// <value>An error pattern for <see cref="ErrorScope.ConfigLine"/>: at the start of a line, a percent sign, and one of <c>Invalid input</c>, <c>Invalid command</c>, <c>Incomplete</c> or <c>Ambiguous command</c>.</value>
	internal static ErrorPattern Rejection { get; } = new()
	{
		Pattern = REJECTION_PATTERN,
		Options = RegexOptions.Multiline,
		Origin = PatternOrigin.Transcript,
		Source = "Cisco IOS transcript in TestKit (CiscoIosScript::RejectedConfig)",
	};

	/// <summary>Gets the prompt of the Cisco family and the rules that map it to a mode.</summary>
	/// <value>The default terminators, the base prompt found after the setup, and the rules for the configuration mode, the privileged mode and the user mode, in that order.</value>
	internal static PromptSpec Prompt { get; } = new()
	{
		BasePromptAfterSetup = true,
		Modes =
		[
			new ModeRule { Mode = PlatformMode.Config, Pattern = @"\(conf[^()\r\n]*\)#[ \t]*\z" },
			new ModeRule { Mode = PlatformMode.Enable, Pattern = @"#[ \t]*\z" },
			new ModeRule { Mode = PlatformMode.User, Pattern = @">[ \t]*\z" },
		],
	};

	/// <summary>Gets the description that the platforms with a Cisco-style command line start from.</summary>
	/// <value>
	/// A descriptor named <c>cisco</c> that validates clean and accepts a login that the transport authenticates. A test changes what it needs (the name, the accepted logins, the dialog login, the prompt) with a
	/// <see langword="with"/> expression.
	/// </value>
	internal static PlatformDescriptor Common { get; } = new()
	{
		Name = "cisco",
		Prompt = Prompt,
		Setup =
		[
			new SetupStep { Command = "terminal width 511", Expect = "terminal width 511", VerifyEcho = false, Role = SetupStepRole.Width },
			new SetupStep { Command = "terminal length 0", Role = SetupStepRole.Paging },
		],
		Enable = new EnableSpec
		{
			Command = "enable",
			SecretPattern = @"password[^\r\n]*:[ \t]*\z",
			ExitCommand = "disable",
		},
		Config = new ConfigSpec
		{
			EnterCommand = "configure terminal",
			ExitCommand = "end",
		},
		ErrorPatterns =
		[
			Rejection,
			Rejection with { Scope = ErrorScope.Save },
			new ErrorPattern
			{
				Pattern = SAVE_ERROR_PATTERN,
				Options = RegexOptions.Multiline,
				Scope = ErrorScope.Save,
				Origin = PatternOrigin.Transcript,
				Source = "Cisco Community reports of a failed save of the startup configuration (%Error opening nvram:/startup-config); no capture",
			},
		],
		Commit = new CommitSpec { Model = CommitModel.Immediate },
		Save = new SaveSpec
		{
			Command = "copy running-config startup-config",
			RunsIn = PlatformMode.Enable,
			ProbePromptFirst = true,
		},
		Retrieval = _retrieval,
	};

	/// <summary>Gets the command that displays a configuration.</summary>
	/// <param name="source">The configuration.</param>
	/// <returns>The command, or <see langword="null"/> for a source the family cannot display.</returns>
	internal static string? ConfigCommand(ConfigSource source) => _retrieval.CommandFor(source);
}
