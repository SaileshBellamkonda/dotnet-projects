// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// The description of the Cisco ASA firewall as a platform (<c>cisco_asa</c>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Prompts.</b> The user prompt ends in <c>&gt;</c> and the privileged prompt in <c>#</c>. A configuration prompt names the mode in parentheses that open with <c>(config</c>
/// (<c>host(config)#</c>, <c>host(config-if)#</c>), and a security context adds its name to the host name (<c>host/ctx1#</c>, <c>host/ctx1(config)#</c>; the Multiple Context Mode chapter of the Cisco ASA Series
/// General Operations CLI Configuration Guide). The base prompt is the prompt without its terminator and without the mode, so it names the host and the context and nothing of the
/// mode, in every mode of every context. A host name that holds a slash (a failover pair prints <c>host/pri/act</c>) stays whole.
/// </para>
/// <para>
/// <b>Contexts.</b> <c>changeto context name</c> and <c>changeto system</c> move the session to another context, and the prompt changes with it. The word <c>changeto</c> inside another command does not make it a context switch.
/// </para>
/// <para>
/// <b>Preparation.</b> After the first prompt an empty line proves that the command line answers, and the prompt that answers it gives the base prompt; no show command is sent before privilege. Privileged mode is reached with
/// <c>enable</c> and the enable secret, or, for a session without a secret, with the <c>login</c> dialogue of the driver. Only then is the console widened, from configuration mode, and then paging turned off in privileged mode:
/// the firewall rejects both commands at the unprivileged prompt. A firewall without an enable password answers <c>enable</c> by asking to set one (<see cref="NO_ENABLE_PASSWORD_PATTERN"/>): nothing is typed there, and the mode change fails.
/// </para>
/// <para>
/// <b>Login.</b> The <c>login</c> dialogue types each credential once and is read at most <see cref="LOGIN_MAX_READS"/> times.
/// </para>
/// <para>
/// <b>Rejections.</b> A line the firewall does not accept is answered with <c>ERROR:</c> at the start of a line (<see cref="REJECTION_PATTERN"/>); the word inside a line of output is not a rejection. The same
/// pattern judges a configuration line and the reply to a save (<c>write mem</c>).
/// </para>
/// <para>
/// <b>Line ends.</b> The firewall ends lines with a carriage return and a line feed, and some output adds carriage returns to that pair: up to three in front of the line feed, or one behind it. A line feed that is
/// followed by a carriage return ends a line as well. Each of these combinations is one line end, and a carriage return that belongs to none is one too. No vendor document describes
/// the carriage returns beyond the pair; the rule is a requirement of this product.
/// </para>
/// <para>
/// <b>Configuration and save.</b> Lines take effect as they are typed (<see cref="CommitModel.Immediate"/>). <c>configure terminal</c> enters configuration mode and <c>end</c> leaves it. The configuration is
/// saved with <c>write mem</c> from privileged mode. The platform accepts only a login that the transport authenticates.
/// </para>
/// </remarks>
internal static class CiscoAsaPlatform
{
	/// <summary>The command that turns paging off.</summary>
	internal const string PAGING_COMMAND = "terminal pager 0";

	/// <summary>The command that saves the running configuration.</summary>
	internal const string SAVE_COMMAND = "write mem";

	/// <summary>The command that starts the dialogue which authenticates the session against the local user database.</summary>
	internal const string LOGIN_COMMAND = "login";

	/// <summary>The most reads the <c>login</c> dialogue takes before it gives up: the question for the user name, the question for the password, the prompt, and one spare for a notice line that ends like a prompt.</summary>
	internal const int LOGIN_MAX_READS = 4;

	/// <summary>
	/// The notice of a firewall that has no enable password: it answers <c>enable</c> by asking to set one, so nothing may be typed after it. It is evaluated with <see cref="RegexOptions.Multiline"/> and case-exactly.
	/// </summary>
	internal const string NO_ENABLE_PASSWORD_PATTERN = @"^[ \t]*The enable password is not set\.";

	/// <summary>The message of the failure of <c>enable</c> on a firewall that has no enable password.</summary>
	internal const string NO_ENABLE_PASSWORD_MESSAGE = "No enable password is set on the firewall, so privileged mode was not reached and no secret was typed.";

	/// <summary>A command that moves the session to another context: after any blanks or tabs, the case-exact word <c>changeto</c> and a blank or a tab.</summary>
	internal const string CONTEXT_SWITCH_PATTERN = @"^[ \t]*changeto[ \t]";

	/// <summary>The mode at the end of a configuration prompt, which the base prompt drops: <c>(config</c>, anything that holds no parenthesis, and <c>)</c>. The engine matches it at the end of the prompt without its terminator.</summary>
	internal const string BASE_PROMPT_STRIP_PATTERN = @"\(config[^()\r\n]*\)";

	/// <summary>The prompt of a configuration mode of any depth, at the end of the text: the mode of <see cref="BASE_PROMPT_STRIP_PATTERN"/> and the hash.</summary>
	internal const string CONFIG_PROMPT_PATTERN = BASE_PROMPT_STRIP_PATTERN + @"#[ \t]*\z";

	/// <summary>The rejection of a line: <c>ERROR:</c> at the start of a line, after any blanks. It is evaluated with <see cref="RegexOptions.Multiline"/> and case-exactly.</summary>
	internal const string REJECTION_PATTERN = @"^[ \t]*ERROR:";

	/// <summary>
	/// The character sequences the firewall ends a line with, each of which counts as one line end: a line feed with one to three carriage returns before it and the carriage return after it when there is one, or a
	/// line feed with one carriage return after it. The count before the line feed is bounded, so a long run of returns is not searched again from each of them.
	/// </summary>
	internal const string LINEFEED_PATTERN = @"\r{1,3}\n\r?|\n\r";

	/// <summary>The question for the user name of the <c>login</c> dialogue: a last line that is only the word and a colon, at the end of the text.</summary>
	internal const string USER_NAME_QUESTION_PATTERN = @"^Username:[ \t]*\z";

	/// <summary>The question for the password of the <c>login</c> dialogue: a last line that is only the word and a colon, at the end of the text. A line that holds the word and goes on is not the question.</summary>
	internal const string PASSWORD_QUESTION_PATTERN = @"^Password:[ \t]*\z";

	/// <summary>Gets the time each read of the <c>login</c> dialogue waits.</summary>
	/// <value>30 seconds: an authentication server that takes several seconds is waited for, and a firewall that says nothing still fails the open in a bounded time.</value>
	internal static TimeSpan LoginReadTimeout { get; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the pattern that recognises a rejected configuration line.</summary>
	/// <value>An error pattern for <see cref="ErrorScope.ConfigLine"/> built from <see cref="REJECTION_PATTERN"/>, with a transcript of the scripted firewall as the evidence.</value>
	internal static ErrorPattern Rejection { get; } = new()
	{
		Pattern = REJECTION_PATTERN,
		Options = RegexOptions.Multiline,
		Origin = PatternOrigin.Transcript,
		Source = "AsaScript transcript: the reply to a rejected configuration line",
	};

	/// <summary>Gets the pattern that recognises a rejected save.</summary>
	/// <value>The pattern of <see cref="Rejection"/> for <see cref="ErrorScope.Save"/>.</value>
	internal static ErrorPattern SavePattern { get; } = Rejection with { Scope = ErrorScope.Save };

	/// <summary>Gets the step that turns paging off.</summary>
	/// <value><c>terminal pager 0</c>, an ordinary step that reads to the prompt without a quiet window.</value>
	internal static SetupStep Paging { get; } = CiscoPlatform.Paging with
	{
		Command = PAGING_COMMAND,
		Settle = TimeSpan.Zero,
	};

	/// <summary>Gets the step that widens the console.</summary>
	/// <value><c>terminal width 511</c>, read up to a prompt on a line after it, without a check of its echo and without a quiet window. The firewall accepts it in configuration mode only.</value>
	internal static SetupStep TerminalWidth { get; } = CiscoPlatform.Width with
	{
		Settle = TimeSpan.Zero,
	};

	/// <summary>Gets the rules that map a prompt to a mode.</summary>
	/// <value>
	/// Configuration (<see cref="CONFIG_PROMPT_PATTERN"/>), privileged and user mode, in that order. The configuration rule asks for <c>(config</c>, so a host name that holds <c>(conf</c> and nothing more is not a
	/// configuration prompt.
	/// </value>
	internal static IReadOnlyList<ModeRule> Modes { get; } =
	[
		new ModeRule { Mode = PlatformMode.Config, Pattern = CONFIG_PROMPT_PATTERN },
		new ModeRule { Mode = PlatformMode.Enable, Pattern = CiscoPlatform.ENABLE_PROMPT_PATTERN },
		new ModeRule { Mode = PlatformMode.User, Pattern = CiscoPlatform.USER_PROMPT_PATTERN },
	];

	/// <summary>Gets the fingerprints of the Cisco ASA.</summary>
	/// <value>One signature: the long product name, or the vendor name followed by the short one as a word.</value>
	/// <remarks>The short name of the virtual appliance continues the word, so its banner does not match.</remarks>
	internal static IReadOnlyList<DetectionSignature> Fingerprints { get; } =
	[
		new DetectionSignature
		{
			Command = "show version",
			Pattern = @"Cisco Adaptive Security Appliance|\bCisco ASA\b",
			Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
			Priority = DetectionSignature.SPECIFIC_PRIORITY,
		},
	];

	/// <summary>Gets the description of the platform.</summary>
	/// <value>An immutable descriptor that validates clean.</value>
	internal static PlatformDescriptor Descriptor { get; } = (CiscoPlatform.Common with
	{
		Name = "cisco_asa",
		ConfigFamily = CiscoConfigData.AsaFamily,
		TemplatePlatform = "cisco_asa",
		Detection = Fingerprints,
		Terminal = new TerminalSpec { LinefeedPattern = LINEFEED_PATTERN },
		Prompt = CiscoPlatform.Prompt with
		{
			BasePromptAfterSetup = false,
			BasePromptStrip = BASE_PROMPT_STRIP_PATTERN,
			ContextSwitchPattern = CONTEXT_SWITCH_PATTERN,
			Modes = CiscoAsaPlatform.Modes,
		},
		Enable = CiscoPlatform.Enable with
		{
			NoticePattern = NO_ENABLE_PASSWORD_PATTERN,
			NoticePatternOptions = RegexOptions.Multiline,
			NoticeMessage = NO_ENABLE_PASSWORD_MESSAGE,
		},
		Setup = [Paging],
		ErrorPatterns = [Rejection, SavePattern],
		Save = CiscoPlatform.Save with { Command = SAVE_COMMAND },
	}).WithExtension(CiscoAsaPortStateProfile.Value);
}
