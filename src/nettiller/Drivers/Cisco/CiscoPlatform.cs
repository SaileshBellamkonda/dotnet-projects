// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// The pieces that the platforms with a Cisco-style command line share (IOS, IOS XR, NX-OS and the ASA firewall), and the description they are put together into.
/// </summary>
/// <remarks>
/// <para>
/// <b>Prompts.</b> The user prompt ends in <c>&gt;</c>, the privileged prompt in <c>#</c>, and a configuration prompt carries the mode in parentheses in front of the <c>#</c>: <c>host(config)#</c>,
/// <c>host(config-if)#</c>. The rule for the configuration mode needs a pair of parentheses that opens with <c>(conf</c>, so a privileged prompt that names a pending configuration session,
/// <c>host(s1)#</c>, stays the privileged mode. The rules are tried in the order configuration, privileged, user, and the first that matches decides. The base prompt is found after the setup, with one Enter.
/// </para>
/// <para>
/// <b>Mode after a mode command.</b> The shared prompt does not take the mode from the prompt that ends the reply to a command that enters or leaves a mode: the session writes an Enter and reads the prompt again,
/// as a platform with a candidate to commit must. IOS and NX-OS set <see cref="PromptSpec.TrustsReplyPrompt"/> themselves, because their prompt is one line that shows the mode and their lines take effect at once.
/// </para>
/// <para>
/// <b>Setup.</b> The terminal width is set before paging is turned off. Until the width is set the device may wrap or shorten the echo of the width command, so that step does not look for its echo: it reads to a prompt
/// on a line after the command (<see cref="Width"/>). The paging command is sent once the lines are wide, and its echo is checked.
/// </para>
/// <para>
/// <b>Enable.</b> <c>enable</c> asks for its secret with a line that holds the word <c>password</c> and ends in a colon at the very end of the text (<see cref="SECRET_QUESTION_PATTERN"/>), so a banner or a notice that
/// mentions a password and goes on is never taken for the question. <c>disable</c> leaves the mode.
/// </para>
/// <para>
/// <b>Rejections.</b> A line the CLI does not accept is answered with a percent sign and one of four texts at the start of a line (<see cref="REJECTION_PATTERN"/>). The same pattern judges a configuration line
/// and the reply to a save, and it is deliberately narrow: other percent-sign replies (an authorization failure, an unknown command) are not rejections of the family. The reply to a save is also judged by a second
/// pattern, a line that starts with the error word (<see cref="SAVE_ERROR_PATTERN"/>, <c>%Error opening nvram:/startup-config</c>), which a configuration line is not judged by.
/// </para>
/// <para>
/// <b>Configuration and save.</b> Lines take effect as they are typed (<see cref="CommitModel.Immediate"/>). <c>configure terminal</c> enters the configuration mode and <c>end</c> leaves it. The save is
/// <c>copy running-config startup-config</c> from the privileged mode, preceded by one Enter that reads the prompt the command before it left; a platform with another save command or a question after it changes the
/// <see cref="Save"/> step. The running and the startup configuration are read with <c>show running-config</c> and <c>show startup-config</c>.
/// </para>
/// </remarks>
internal static class CiscoPlatform
{
	/// <summary>The command that sets the terminal width.</summary>
	internal const string WIDTH_COMMAND = "terminal width 511";

	// The end of the reply to the width command: a line end, then a line that ends in either prompt character at the end of the text. The line end keeps a prompt that was drawn before the command from being taken
	// for the reply, and nothing of the echo is named, because the echo is what a narrow terminal changes.
	private const string WIDTH_REPLY_PATTERN = @"\n[^\r\n]*[#>][ \t]*\z";

	/// <summary>The command that turns paging off.</summary>
	internal const string PAGING_COMMAND = "terminal length 0";

	/// <summary>The command that saves the running configuration, in the form that needs no question.</summary>
	internal const string SAVE_COMMAND = "copy running-config startup-config";

	/// <summary>The command that displays the running configuration.</summary>
	internal const string RUNNING_CONFIG_COMMAND = "show running-config";

	/// <summary>The command that displays the startup configuration.</summary>
	internal const string STARTUP_CONFIG_COMMAND = "show startup-config";

	/// <summary>The prompt of a configuration mode of any depth, at the end of the text: <c>(conf</c>, anything that opens no parenthesis, <c>)</c>, and the hash.</summary>
	internal const string CONFIG_PROMPT_PATTERN = @"\(conf[^()\r\n]*\)#[ \t]*\z";

	/// <summary>The prompt of the privileged mode: a hash at the end of the text.</summary>
	internal const string ENABLE_PROMPT_PATTERN = @"#[ \t]*\z";

	/// <summary>The prompt of the user mode: an angle bracket at the end of the text.</summary>
	internal const string USER_PROMPT_PATTERN = @">[ \t]*\z";

	/// <summary>
	/// The question for the enable secret: a line that holds the word <c>password</c> (evaluated without regard to case) and ends in a colon, with at most blanks after it, at the end of the text.
	/// </summary>
	internal const string SECRET_QUESTION_PATTERN = @"password[^\r\n]*:[ \t]*\z";

	/// <summary>
	/// The rejection of a line: at the start of a line, after any blanks, a percent sign, any number of spaces, and one of <c>Invalid input</c>, <c>Invalid command</c>, <c>Incomplete</c> (as a word of its own) or
	/// <c>Ambiguous command</c>. It is evaluated with <see cref="RegexOptions.Multiline"/> and case-exactly.
	/// </summary>
	internal const string REJECTION_PATTERN = @"^[ \t]*% *(?:Invalid input|Invalid command|Incomplete\b|Ambiguous command)";

	/// <summary>
	/// The failure of a save: at the start of a line, after any blanks, a percent sign, any number of spaces, and the word <c>Error</c> as a word of its own (<c>%Error opening nvram:/startup-config (Permission denied)</c>).
	/// It is evaluated with <see cref="RegexOptions.Multiline"/> and case-exactly.
	/// </summary>
	internal const string SAVE_ERROR_PATTERN = @"^[ \t]*% *Error\b";

	/// <summary>The message of a device whose login asks for a password that was never configured: the words with their comma, anywhere in the text.</summary>
	internal const string NO_PASSWORD_PATTERN = @"password required, but none set";

	/// <summary>Gets the login dialog of the platforms of the family that log in with one.</summary>
	/// <value>The default dialog, with <see cref="NO_PASSWORD_PATTERN"/> as the message of a device that has no password.</value>
	internal static DialogLoginSpec DialogLogin { get; } = new() { NoPasswordPattern = NO_PASSWORD_PATTERN };

	/// <summary>Gets the pattern that recognises a rejected configuration line.</summary>
	/// <value>
	/// An error pattern for <see cref="ErrorScope.ConfigLine"/> built from <see cref="REJECTION_PATTERN"/>. The evidence is the transcript of rejected lines in the IOS script of the test kit; the other platforms of the
	/// family print the same percent-sign texts.
	/// </value>
	internal static ErrorPattern Rejection { get; } = new()
	{
		Pattern = REJECTION_PATTERN,
		Options = RegexOptions.Multiline,
		Origin = PatternOrigin.Transcript,
		Source = "Cisco IOS transcript in TestKit (CiscoIosScript::RejectedConfig)",
	};

	/// <summary>Gets the pattern that recognises a rejected save.</summary>
	/// <value>The pattern of <see cref="Rejection"/> for <see cref="ErrorScope.Save"/>.</value>
	internal static ErrorPattern SavePattern { get; } = Rejection with { Scope = ErrorScope.Save };

	/// <summary>Gets the pattern that recognises a save the device could not write.</summary>
	/// <value>
	/// An error pattern for <see cref="ErrorScope.Save"/> built from <see cref="SAVE_ERROR_PATTERN"/>. It names the error word only: <c>% Unknown command</c> and <c>% Authorization failed</c> are not judged. It is a
	/// pattern of its own and is not added to <see cref="Rejection"/>, because a configuration line is not rejected by a reply that starts with the error word. No device or image of the family was available, so the text is
	/// unverified: it is the line that users report for a failed save, not a line of the command reference.
	/// </value>
	internal static ErrorPattern SaveError { get; } = new()
	{
		Pattern = SAVE_ERROR_PATTERN,
		Options = RegexOptions.Multiline,
		Scope = ErrorScope.Save,
		Origin = PatternOrigin.Transcript,
		Source = "Cisco Community reports of a failed save of the startup configuration (%Error opening nvram:/startup-config); no capture",
	};

	/// <summary>Gets the step that sets the terminal width.</summary>
	/// <value>The step that runs <c>terminal width 511</c>, does not check its echo, and reads to a user or privileged prompt (a configuration prompt ends like the privileged one) on a later line.</value>
	internal static SetupStep Width { get; } = new()
	{
		Command = WIDTH_COMMAND,
		Expect = WIDTH_REPLY_PATTERN,
		VerifyEcho = false,
		Role = SetupStepRole.Width,
	};

	/// <summary>Gets the step that turns paging off.</summary>
	/// <value><c>terminal length 0</c>, an ordinary step that reads to the prompt.</value>
	internal static SetupStep Paging { get; } = new()
	{
		Command = PAGING_COMMAND,
		Role = SetupStepRole.Paging,
	};

	/// <summary>Gets the steps that prepare a session, in the order they run.</summary>
	/// <value>The width step, then the paging step.</value>
	internal static IReadOnlyList<SetupStep> Setup { get; } = [Width, Paging];

	/// <summary>Gets how a session enters and leaves the privileged mode.</summary>
	/// <value><c>enable</c> with the question of <see cref="SECRET_QUESTION_PATTERN"/>, and <c>disable</c>.</value>
	internal static EnableSpec Enable { get; } = new()
	{
		Command = "enable",
		SecretPattern = SECRET_QUESTION_PATTERN,
		ExitCommand = "disable",
	};

	/// <summary>Gets how a session enters and leaves the configuration mode.</summary>
	/// <value><c>configure terminal</c> and <c>end</c>; both read to the next prompt.</value>
	internal static ConfigSpec Config { get; } = new()
	{
		EnterCommand = "configure terminal",
		ExitCommand = "end",
	};

	/// <summary>Gets the commands that display the configurations.</summary>
	/// <value><c>show running-config</c> and <c>show startup-config</c>.</value>
	internal static ConfigRetrievalSpec Retrieval { get; } = new()
	{
		RunningCommand = RUNNING_CONFIG_COMMAND,
		StartupCommand = STARTUP_CONFIG_COMMAND,
	};

	/// <summary>Gets how the running configuration is saved.</summary>
	/// <value><c>copy running-config startup-config</c> from the privileged mode, after an Enter that reads the prompt; the device asks nothing, so nothing is answered.</value>
	internal static SaveSpec Save { get; } = new()
	{
		Command = SAVE_COMMAND,
		RunsIn = PlatformMode.Enable,
		ProbePromptFirst = true,
	};

	/// <summary>Gets the prompt of the family and the rules that map it to a mode.</summary>
	/// <value>
	/// The default terminators (<c>#</c> and <c>&gt;</c>), the base prompt found after the setup, and the rules of <see cref="CONFIG_PROMPT_PATTERN"/> (configuration mode),
	/// <see cref="ENABLE_PROMPT_PATTERN"/> (privileged mode) and <see cref="USER_PROMPT_PATTERN"/> (user mode), in that order.
	/// </value>
	internal static PromptSpec Prompt { get; } = new()
	{
		BasePromptAfterSetup = true,
		Modes =
		[
			new ModeRule { Mode = PlatformMode.Config, Pattern = CONFIG_PROMPT_PATTERN },
			new ModeRule { Mode = PlatformMode.Enable, Pattern = ENABLE_PROMPT_PATTERN },
			new ModeRule { Mode = PlatformMode.User, Pattern = USER_PROMPT_PATTERN },
		],
	};

	/// <summary>Gets the description the platforms of the family start from.</summary>
	/// <value>
	/// A descriptor named <c>cisco</c> that validates clean and accepts a login that the transport authenticates. A platform changes what differs (its name, its prompt, its save) with a <see langword="with"/> expression and adds the
	/// login dialog (the in-band dialog login style and the dialog login) and the detection itself.
	/// </value>
	internal static PlatformDescriptor Common { get; } = new()
	{
		Name = "cisco",
		Prompt = Prompt,
		Setup = Setup,
		Enable = Enable,
		Config = Config,
		ErrorPatterns = [Rejection, SavePattern, SaveError],
		Commit = new CommitSpec { Model = CommitModel.Immediate },
		Save = Save,
		Retrieval = Retrieval,
	};

	/// <summary>Gets the command that displays a configuration.</summary>
	/// <param name="source">The configuration.</param>
	/// <returns>The command, or <see langword="null"/> for a source the family cannot display.</returns>
	internal static string? ConfigCommand(ConfigSource source) => Retrieval.CommandFor(source);
}
