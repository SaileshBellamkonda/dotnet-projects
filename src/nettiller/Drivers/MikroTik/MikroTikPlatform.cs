// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.MikroTik;

/// <summary>
/// The description of MikroTik RouterOS 7 as a platform.
/// </summary>
/// <remarks>
/// <para>
/// <b>Prompt.</b> The prompt is one line that carries the account and the identity of the router, <c>[admin@CHR] &gt; </c>; the identity may hold spaces (<c>[admin@my router] &gt; </c>), and in Safe Mode the
/// terminator is <c>&lt;SAFE&gt; </c> (<c>[admin@CHR] &lt;SAFE&gt; </c>, followed by the sequence <c>ESC [ c</c>, which the engine removes). The device draws a cursor movement before each prompt, so the escape sequences are
/// removed from everything it prints. No identity is assumed, and the base prompt is the account and the identity without the terminator and without the Safe Mode marker, so it is the same in both modes. A login without the
/// terminal options draws the prompt padded and redraws it, so every line of an output that begins with the prompt is taken off.
/// The identity changes the prompt the moment <c>/system identity set</c> runs, so that command is read like a context switch (<see cref="PromptSpec.ContextSwitchPattern"/>): its reply ends at any prompt and the base prompt
/// is found again. Only the absolute form of the command is recognized (<c>/system identity set</c>, also with slashes between the words); the same change made through an abbreviation or from inside a menu is not.
/// </para>
/// <para>
/// <b>The terminal is sized by the login name.</b> RouterOS ignores the size of the pseudo-terminal and pages <c>print</c> by row (24) when it is not told otherwise. The options after a plus sign in the login name
/// (<c>admin+ct512w1000h</c>: no colours, no terminal detection, 512 columns, 1000 rows) fix that, so the platform carries them as the login name suffix of its terminal (<see cref="TerminalSpec.LoginNameSuffix"/>) and the
/// session factory appends them to the account name, unless the name already holds a plus sign. There is therefore no setup step: no <c>terminal</c> command exists, and the session reaches the prompt with Enter keys alone.
/// The session ends with <c>/quit</c>.
/// </para>
/// <para>
/// <b>Enter.</b> A line ends with a carriage return, which is what a terminal sends for the key. A line feed is not enough everywhere: a RouterOS <c>7.23.8</c> Cloud Hosted Router takes either one for Enter and a pair for
/// two, and a router of <c>7.17</c> drew no new prompt after a line feed. A detection session is generic and ends its lines with a line feed.
/// </para>
/// <para>
/// <b>No modes, no commit, no save.</b> A command takes effect when Enter is pressed: there is no enable mode, no configuration mode, no candidate and nothing to save. The platform therefore has no configuration part, and the
/// rejection pattern of a configuration line comes from the driver class (<see cref="MikroTikDriver"/>), as it does for FortiOS. The running configuration is displayed by <c>/export</c>, which hides secrets unless
/// <c>show-sensitive</c> is added; RouterOS keeps no separate startup configuration. A log message that the router prints into the session while the export runs is left out of the configuration
/// (<see cref="LOG_LINE_PATTERN"/>).
/// </para>
/// <para>
/// <b>The pager and the question of a missing argument.</b> A <c>print</c> at the default terminal stops after a screenful with <c>-- [Q quit|D dump|right]</c>, ending in a carriage return, and waits for a key; the keys typed
/// into the pager are consumed by it. A command that lacks a required argument (<c>/ip address add address=1.2.3.4</c>) prints the name of the argument and a colon (<c>interface: </c>) and waits on that line: no command prompt
/// is drawn, and the next line that is written is taken as the value. The session answers neither as the user would: it writes the quit key after the pager prompt (and never before it was seen, since a <c>q</c> at the
/// command prompt lands on the command line and spoils the next line), writes Ctrl-C after the question, and reports the command as failed.
/// </para>
/// <para>
/// <b>First login.</b> The platform answers no question of a fresh router. The forced password change (<c>Change your password (Ctrl-C to skip)</c>, <c>new password&gt; </c>) is one of the engine's expired-password markers, so
/// the open ends with a <see cref="DeviceAuthenticationException"/> instead of running out of time.
/// </para>
/// <para>
/// <b>Detection.</b> <c>/system resource print without-paging</c> lists the version of the router and the platform name; both lines are needed, since the version line alone is not evidence. The listing is longer than a screenful
/// at the default terminal, which is why the probe names <c>without-paging</c>.
/// </para>
/// <para>
/// <b>Error patterns come from captures only.</b> A rejected command is a plain line of text with the prompt after it and no code (an exec channel reports exit status 0 for it as well). The texts are those of
/// RouterOS <c>7.23.8</c> on a Cloud Hosted Router, and the answer to a write the account has no right to is that of a recorded <c>7.26rc1</c> session; see <see cref="REJECTION_PATTERN"/>.
/// </para>
/// </remarks>
internal static class MikroTikPlatform
{
	/// <summary>
	/// The texts RouterOS prints for a command it rejects, each at the start of a line: <c>bad command name</c>, <c>bad parameter</c>, <c>no such item</c>, <c>expected end of command</c>, <c>Script Error:</c> (the end of a
	/// command whose question was cancelled), <c>failure:</c>, <c>input does not match any value of</c>, <c>invalid value for argument</c> and <c>not enough permissions (9)</c> (a write the account has no right to). A listing, an export and the log print none of them at the start of a line, and
	/// the words inside a line (a comment of a rule in an export) are not a rejection. The match runs to the end of the line, so it names what the device complained about (the argument, the interface, the column).
	/// </summary>
	internal const string REJECTION_PATTERN =
		@"^[ \t]*(?:bad[ \t]+command[ \t]+name|bad[ \t]+parameter|no[ \t]+such[ \t]+item|expected[ \t]+end[ \t]+of[ \t]+command|Script[ \t]+Error:|failure:|input[ \t]+does[ \t]+not[ \t]+match[ \t]+any[ \t]+value[ \t]+of|invalid[ \t]+value[ \t]+for[ \t]+argument|not[ \t]+enough[ \t]+permissions[ \t]+\(9\))(?![\w-])[^\r\n]*";

	/// <summary>
	/// A log line that the router prints into the session by itself, as the console echo of the log does it: the time, <c>echo:</c>, the topics with their commas and the message
	/// (<c>18:57:49 echo: system,error,critical login failure ...</c>). No line of an export starts with a time: a section starts with a slash, an entry with its command, a comment with <c>#</c> and a continuation with blanks.
	/// </summary>
	internal const string LOG_LINE_PATTERN = @"^\r*[0-9]{2}:[0-9]{2}:[0-9]{2} echo: [a-z0-9-]+(?:,[a-z0-9-]+)+(?: |\z)";

	/// <summary>The options the login name carries: no colours, no terminal detection, 512 columns, 1000 rows.</summary>
	internal const string LOGIN_NAME_SUFFIX = "+ct512w1000h";

	/// <summary>
	/// The prompt line, the end of every reply: the account and the identity in brackets at the start of a line, one space, and <c>&gt;</c> or <c>&lt;SAFE&gt;</c>. It must end the text, so bracketed text inside output is no prompt.
	/// The identity is any text of the line, since it may hold spaces and brackets and is not known in advance. At most one blank may follow: the device draws one, while the first drawing of a padded prompt is followed by many
	/// and is drawn again, so it does not end a reply early.
	/// </summary>
	internal const string PROMPT_PATTERN = @"^\r*\[[^\r\n]+@[^\r\n]*\] (?:<SAFE>|>)[ \t]?\z";

	/// <summary>
	/// What is left of a prompt after its terminator <c>&gt;</c> and is no part of the base prompt: the blank after the closing bracket, and in Safe Mode the <c>&lt;SAFE</c> that the terminator was cut from.
	/// Without it the base prompt is the account and the identity in brackets in both modes.
	/// </summary>
	private const string BASE_PROMPT_STRIP_PATTERN = @"[ \t]+(?:<SAFE)?";

	/// <summary>Gets the fingerprints of MikroTik RouterOS 7.</summary>
	/// <value>One signature: the listing of <c>/system resource print without-paging</c>, a <c>version:</c> line of the 7 series followed, within the listing, by a <c>platform: MikroTik</c> line.</value>
	/// <remarks>
	/// <para>
	/// The version line alone is no evidence (other systems print one), and neither is the platform line alone, so the pattern needs both, in the order the router prints them, within at most 40 lines of each other
	/// (the listing has about twenty). The fields are padded on the left, so each may follow blanks. The command names <c>without-paging</c> because a default terminal pages the listing at 24 rows; the sized
	/// terminal of the platform never pages, but a detection session logs in without its login options. A Linux host or any other system answers the command with an error, which is not matched.
	/// </para>
	/// <para>The series is part of the pattern because the captures this platform was written from are RouterOS 7 (<c>7.23.8</c>); a router of the 6 series is not reported as this platform.</para>
	/// </remarks>
	internal static IReadOnlyList<DetectionSignature> Fingerprints { get; } =
	[
		new DetectionSignature
		{
			Command = "/system resource print without-paging",
			Pattern = @"^[ \t]*version:[ \t]*7\.[^\r\n]*(?:\r?\n[^\r\n]*){0,40}?\r?\n[ \t]*platform:[ \t]*MikroTik\b",
			Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline,
			Priority = DetectionSignature.SPECIFIC_PRIORITY,
		},
	];

	/// <summary>Gets the description of the platform.</summary>
	/// <value>An immutable descriptor that validates clean, with the port-state profile of the platform attached.</value>
	internal static PlatformDescriptor Descriptor { get; } = new PlatformDescriptor
	{
		Name = "mikrotik_routeros",
		ConfigFamily = MikroTikConfigData.Family,
		TemplatePlatform = "mikrotik_routeros",
		Terminal = new TerminalSpec { EnterSequence = "\r", RemovesEscapeSequences = true, LoginNameSuffix = LOGIN_NAME_SUFFIX, LogoutCommand = "/quit" },
		Prompt = new PromptSpec
		{
			Terminators = [">"],
			Pattern = PROMPT_PATTERN,
			PatternOptions = RegexOptions.Multiline,
			BasePromptStrip = BASE_PROMPT_STRIP_PATTERN,
			StripsEveryPromptLine = true,
			ContextSwitchPattern = @"^[ \t]*/system[ \t/]+identity[ \t/]+set\b",
			ArgumentQuestionPattern = @"^[a-z][a-z0-9-]*: \z",
			ArgumentQuestionPatternOptions = RegexOptions.Multiline,
			PagerPattern = @"^-- \[Q quit\|D dump\|right\]\s*\z",
			PagerPatternOptions = RegexOptions.Multiline,
			PagerQuitKey = "q",
		},
		Retrieval = new ConfigRetrievalSpec { RunningCommand = "/export", OmittedLinePattern = LOG_LINE_PATTERN },
		ErrorPatterns =
		[
			new ErrorPattern
			{
				Pattern = REJECTION_PATTERN,
				Options = RegexOptions.Multiline,
				Scope = ErrorScope.Retrieval,
				Origin = PatternOrigin.Capture,
				Source = "routeros-7.23.8 CHR: bad command name, bad parameter, no such item, expected end of command, Script Error, failure:, input does not match any value of, invalid value for argument; recorded routeros-7.26rc1 session: not enough permissions (9)",
			},
		],
		Detection = Fingerprints,
	}.WithExtension(MikroTikPortStateProfile.Value);
}
