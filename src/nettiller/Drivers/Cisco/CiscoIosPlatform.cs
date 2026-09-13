// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// The description of Cisco IOS as a platform (<c>cisco_ios</c>), which also serves IOS XE (<c>cisco_xe</c>) and the IOS-based wireless controller (<c>cisco_ioswlc</c>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Family pieces.</b> The prompts, the setup, <c>enable</c>, <c>configure terminal</c> and the rejections are the shared ones (<see cref="CiscoPlatform"/>). IOS differs in five places: the base prompt, the
/// questions before the first prompt, one more rejection, the save, and the logins.
/// </para>
/// <para>
/// <b>Base prompt.</b> A configuration prompt abbreviates a long host name, so the base prompt is cut at <see cref="BASE_PROMPT_LENGTH"/> characters and still starts every prompt of the session
/// (<c>CiscoIosScript</c> in the test kit prints the abbreviated host name in configuration mode).
/// </para>
/// <para>
/// <b>Setup dialog.</b> A router without a configuration offers its initial configuration dialog for the first Enter and, once that is declined, a line that waits for the Enter key before the prompt. The
/// first question is answered <c>no</c> and the second with the Enter key (<see cref="DIALOG_QUESTION_PATTERN"/>, <see cref="PRESS_RETURN_PATTERN"/>). Both patterns are anchored to the end of the text, so a banner
/// that quotes the words and goes on is not answered, and the second question is optional: a router that shows its prompt after the first answer is not sent a further Enter. Each wait for the prompt, or for the
/// second question, is the preparation time of the description (20 seconds). A question the description does not list (the autoinstall question, a second dialog) is not answered, and the opening then fails with a
/// read timeout. The dialog has never been seen on a router in this repository; its words are those of the Cisco 4400 Series Integrated Services Routers software configuration guide for IOS XE.
/// </para>
/// <para>
/// <b>Log messages.</b> A console session prints log messages into the exchange, also after the prompt it just drew and inside the echo of a command (<see cref="LOG_MESSAGE_PATTERN"/>). The reads of a prompt
/// and of an echo look past them. No setting of the device is changed, and nothing is taken out of the output of a command: a message that arrives within a reply stays in it.
/// </para>
/// <para>
/// <b>Rejections.</b> Besides the texts of the family, a configuration line is rejected by the hint that lists no error word, <c>% Type "... ?" for a list of subcommands</c> at the start of a line
/// (<see cref="SUBCOMMAND_HINT_PATTERN"/>). The quoted part is what was typed. The hint was seen in exec mode only; no configuration-mode sample exists.
/// </para>
/// <para>
/// <b>Save.</b> The save is <see cref="SAVE_COMMAND"/>, which asks for no file name. It runs from the privileged mode, after an Enter that reads the prompt. The router prints no marker of success that every release shares, so the reply is judged by the rejection words of the
/// family and by a line that starts with the error word (<c>%Error opening nvram:/startup-config</c>), and by nothing else: an empty reply, <c>[OK]</c> alone and <c>Building configuration...</c> alone all succeed, and so
/// does a percent-sign reply that is neither. The copy form of the save
/// (<c>copy running-config startup-config</c>), which a caller can name as its save command, asks for the destination file name; unless the caller says that the router does not ask, the question
/// <c>Destination filename [startup-config]?</c> is answered once with the Enter key (<see cref="DESTINATION_QUESTION_PATTERN"/>), and a question that comes back is not answered again. The wait for the reply of a
/// save is 100 seconds, whatever the read timeout of the session is.
/// </para>
/// <para>
/// <b>Logins.</b> The platform accepts a login that the transport authenticates and a login dialog in the session; the dialog is the one of the family (<see cref="CiscoPlatform.DialogLogin"/>).
/// </para>
/// </remarks>
internal static class CiscoIosPlatform
{
	/// <summary>The number of characters the base prompt is cut at.</summary>
	internal const int BASE_PROMPT_LENGTH = 20;

	/// <summary>The save command of IOS: the one of the two documented forms that asks no question, so no reply depends on whether the router confirms file names.</summary>
	internal const string SAVE_COMMAND = "write memory";

	/// <summary>
	/// The hint that rejects a line: at the start of a line, after any blanks, a percent sign, any number of spaces, <c>Type</c>, what was typed with its question mark in quotes, and <c>for a list of subcommands</c>.
	/// It is evaluated with <see cref="RegexOptions.Multiline"/> and case-exactly.
	/// </summary>
	internal const string SUBCOMMAND_HINT_PATTERN = @"^[ \t]*% *Type ""[^\r\n]*\?"" for a list of subcommands";

	/// <summary>The question of the initial configuration dialog: the sentence (the first letter of either case), then blanks or line breaks, at the end of the text.</summary>
	internal const string DIALOG_QUESTION_PATTERN = @"[Ww]ould you like to enter the initial configuration dialog\? \[yes/no\]:\s*\z";

	/// <summary>The line that waits for the Enter key: the words, an optional <c>!</c> or <c>.</c>, then blanks or line breaks, at the end of the text.</summary>
	internal const string PRESS_RETURN_PATTERN = @"Press RETURN to get started[!.]?\s*\z";

	/// <summary>The question for the destination of a copy: <c>Destination filename</c> and a file name in brackets, a question mark, and at most blanks, at the end of the text.</summary>
	internal const string DESTINATION_QUESTION_PATTERN = @"Destination filename \[[^\]\r\n]*\]\?[ \t]*\z";

	/// <summary>
	/// One log message as a console session prints it: at most a sequence number and a time stamp, which end in a colon and a blank, then <c>%FACILITY-SEVERITY-MNEMONIC:</c> (a facility can have a part more) and the
	/// text up to the end of the line. A rejection (<c>% Invalid input</c>) has a blank after its percent sign and no such name.
	/// </summary>
	internal const string LOG_MESSAGE_PATTERN = @"(?:[\w .:+*\-]{0,64}: )?%[A-Z0-9_]+(?:-[A-Z0-9_]+)?-[0-7]-[A-Z0-9_]+:[^\r\n]*";

	/// <summary>Gets the fingerprints of Cisco IOS and IOS XE.</summary>
	/// <value>One signature: any of the three software banners of the family.</value>
	/// <remarks>The banner of IOS XR is not among them, so an IOS XR reply is never reported as IOS.</remarks>
	internal static IReadOnlyList<DetectionSignature> Fingerprints { get; } =
	[
		new DetectionSignature
		{
			Command = "show version",
			Pattern = @"Cisco (?:Internetwork Operating System|IOS(?: XE)?) Software",
			Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
			Priority = DetectionSignature.SPECIFIC_PRIORITY,
		},
	];

	/// <summary>Gets the pattern that recognises a line answered by the hint for a list of subcommands.</summary>
	/// <value>An error pattern for <see cref="ErrorScope.ConfigLine"/> built from <see cref="SUBCOMMAND_HINT_PATTERN"/>.</value>
	internal static ErrorPattern SubcommandHint { get; } = new()
	{
		Pattern = SUBCOMMAND_HINT_PATTERN,
		Options = RegexOptions.Multiline,
		Origin = PatternOrigin.Capture,
		Source = "Console session of IOL-XE 17.15.1: the answer to an incomplete command in exec mode",
	};

	/// <summary>Gets the description of the platform.</summary>
	/// <value>An immutable descriptor that validates clean.</value>
	internal static PlatformDescriptor Descriptor { get; } = (CiscoPlatform.Common with
	{
		Name = "cisco_ios",
		ConfigFamily = CiscoConfigData.IosFamily,
		Aliases = ["cisco_xe", "cisco_ioswlc"],
		TemplateFallbackPlatforms = ["cisco_ios"],
		AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog],
		ErrorPatterns = [.. CiscoPlatform.Common.ErrorPatterns, SubcommandHint],
		DialogLogin = CiscoPlatform.DialogLogin,
		FileTransferPlatform = "cisco_ios",
		Detection = Fingerprints,
		Prompt = CiscoPlatform.Prompt with
		{
			TrustsReplyPrompt = true,
			LogMessagePattern = LOG_MESSAGE_PATTERN,
			BasePromptMaxLength = BASE_PROMPT_LENGTH,
			StartupQuestions =
			[
				new StartupQuestion { Pattern = DIALOG_QUESTION_PATTERN, Answer = "no" },
				new StartupQuestion { Pattern = PRESS_RETURN_PATTERN, Answer = string.Empty },
			],
		},
		Save = CiscoPlatform.Save with
		{
			Command = SAVE_COMMAND,
			Confirm = true,
			ConfirmPattern = DESTINATION_QUESTION_PATTERN,
			ConfirmResponse = string.Empty,
		},
	}).WithExtension(CiscoIosPortStateProfile.Value);
}
