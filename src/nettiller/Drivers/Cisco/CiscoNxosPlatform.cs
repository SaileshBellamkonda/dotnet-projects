// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// The description of Cisco NX-OS as a platform (<c>cisco_nxos</c>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Family pieces.</b> The prompt modes, the setup (width, then paging), <c>enable</c>, <c>configure terminal</c>, the rejections and the save (<c>copy running-config startup-config</c>, which shows a progress bar and
/// asks nothing) are the shared ones (<see cref="CiscoPlatform"/>). The host name is never abbreviated, so the base prompt is the whole host name.
/// </para>
/// <para>
/// <b>Progress bar.</b> The save draws a bar of <c>#</c> characters between square brackets, and it can arrive in pieces. A read ends at any piece that ends like a prompt, so the prompt of this platform is its own
/// pattern (<see cref="PROMPT_PATTERN"/>): a <c>#</c> behind an opening bracket on its line is not one. A host name holds no bracket. A recording of NX-OSv 7.3(0)D1(1) on its console shows the finished bar, followed by <c>Copy complete.</c>.
/// </para>
/// <para>
/// <b>Initial dialog.</b> A switch without a configuration offers its basic configuration dialog before the first prompt; the question is declined with <c>no</c>. The question is evaluated without regard to case and
/// is anchored to the end of the text, so a line that quotes it and goes on is not answered (<see cref="DIALOG_QUESTION_PATTERN"/>). The words are those of the Cisco Nexus 9000 Series NX-OS fundamentals
/// configuration guide, chapter on the setup utility.
/// </para>
/// <para>
/// <b>Escape sequences.</b> The terminal removes the control sequences that begin with <c>ESC [</c> (cursor movement, erasing, colours) from what the device prints.
/// </para>
/// <para>
/// <b>Line ends.</b> A line feed has one or two carriage returns in front of it and may have one more behind it; all of them stand for a single line end (<see cref="LINEFEED_PATTERN"/>). A recording of
/// NX-OSv 7.3(0)D1(1) on its console shows each of these forms. A return behind the line feed that begins another line end belongs to that one.
/// </para>
/// <para>
/// <b>Rejections.</b> Besides the rejections of the family, a configuration line is rejected by a line that starts, after any blanks, with <c>Error:</c> (<see cref="ERROR_LINE_PATTERN"/>): the recording answers an
/// interface the switch does not have with <c>Error: Invalid range: Ethernet1/1</c>. Output of a command is not judged.
/// </para>
/// <para>
/// <b>Logins.</b> The platform accepts a login that the transport authenticates and a login dialog in the session; the dialog is the one of the family (<see cref="CiscoPlatform.DialogLogin"/>).
/// </para>
/// </remarks>
internal static class CiscoNxosPlatform
{
	/// <summary>
	/// The end of a prompt at the end of the text: <c>&gt;</c>, or a <c>#</c> with no opening square bracket in front of it on its line, then at most blanks. A bracket that begins an escape sequence does not count,
	/// because a sequence that is split between two arrivals is not removed and can stand in front of a prompt.
	/// </summary>
	internal const string PROMPT_PATTERN = @"(?:(?<!(?<!\x1B)\[[^\r\n]*)#|>)[ \t]*\z";

	/// <summary>The question of the basic configuration dialog, evaluated without regard to case: the sentence, with the answer in round brackets, and at most blanks, at the end of the text.</summary>
	internal const string DIALOG_QUESTION_PATTERN = @"would you like to enter the basic configuration dialog \(yes/no\):[ \t]*\z";

	/// <summary>The runs of characters that end a line: a line feed with one or two carriage returns before it, together with the carriage return after it when there is one and no line feed follows that.</summary>
	internal const string LINEFEED_PATTERN = @"\r{1,2}\n(?:\r(?!\n))?";

	/// <summary>A line that starts, after any blanks, with <c>Error:</c>. It is evaluated with <see cref="RegexOptions.Multiline"/> and case-exactly.</summary>
	internal const string ERROR_LINE_PATTERN = @"^[ \t]*Error:";

	/// <summary>Gets the fingerprints of Cisco NX-OS.</summary>
	/// <value>One signature: the full name of the operating system, or its short name as a word.</value>
	internal static IReadOnlyList<DetectionSignature> Fingerprints { get; } =
	[
		new DetectionSignature
		{
			Command = "show version",
			Pattern = @"Cisco Nexus Operating System|\bNX-OS\b",
			Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
			Priority = DetectionSignature.SPECIFIC_PRIORITY,
		},
	];

	/// <summary>Gets the description of the platform.</summary>
	/// <value>An immutable descriptor that validates clean.</value>
	internal static PlatformDescriptor Descriptor { get; } = (CiscoPlatform.Common with
	{
		Name = "cisco_nxos",
		ConfigFamily = CiscoConfigData.NxOsFamily,
		AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog],
		DialogLogin = CiscoPlatform.DialogLogin,
		Detection = Fingerprints,
		ErrorPatterns =
		[
			.. CiscoPlatform.Common.ErrorPatterns,
			new ErrorPattern
			{
				Pattern = ERROR_LINE_PATTERN,
				Options = RegexOptions.Multiline,
				Origin = PatternOrigin.Capture,
				Source = "NX-OSv 7.3(0)D1(1) console recording (an interface the switch does not have)",
			},
		],
		Terminal = new TerminalSpec
		{
			RemovesEscapeSequences = true,
			LinefeedPattern = LINEFEED_PATTERN,
		},
		Prompt = CiscoPlatform.Prompt with
		{
			Pattern = PROMPT_PATTERN,
			TrustsReplyPrompt = true,
			StartupQuestions =
			[
				new StartupQuestion { Pattern = DIALOG_QUESTION_PATTERN, Options = RegexOptions.IgnoreCase, Answer = "no" },
			],
		},
	}).WithExtension(CiscoNxosPortStateProfile.Value);
}
