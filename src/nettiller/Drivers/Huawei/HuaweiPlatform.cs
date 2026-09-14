// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

/// <summary>
/// The description of Huawei VRP as a platform (<c>huawei</c>, also served as <c>huawei_vrp</c>): a router or switch whose configuration lines take effect as they are typed.
/// </summary>
/// <remarks>
/// <para>
/// <b>Views and prompts.</b> The prompt is <c>&lt;name&gt;</c> in the user view and <c>[name]</c> in every other view, with the name of the view after the device name inside the brackets
/// (<c>[name-GigabitEthernet0/0/1]</c>); the default device name is <c>HUAWEI</c> ("Entering Command Views"). A firewall that runs as a hot-standby pair puts <c>HRP_M</c> or <c>HRP_S</c> in front of the
/// prompt, and a device with two-stage configuration puts <c>~</c> or <c>*</c> behind the opening bracket. The prompt pattern anchors the opening character to the start of a line and the closing
/// character to the end of the text, so a line of output that merely ends in a bracket (<c>Total [3]</c>) is never taken for a prompt, and a chunk that stops before the closing character is not a prompt yet.
/// The base prompt is the device name alone; the decoration is <see cref="PromptSpec.BasePromptLead"/>. A prompt in brackets means the configuration mode, whatever the view.
/// </para>
/// <para>
/// <b>Session setup.</b> <c>screen-length 0 temporary</c> turns paging off for the current terminal only ("screen-length"). The device may print a notice or an error for it, and neither stops the
/// session; a device that does not echo the command or does not show its prompt afterwards fails the open on the preparation time. Terminal escape sequences are removed from the output.
/// </para>
/// <para>
/// <b>Views, save and logout.</b> <c>system-view</c> enters the configuration mode and <c>return</c> leaves it from any sub-view ("Entering Command Views"). <c>save</c> asks to confirm
/// (<c>Continue? [Y/N]:</c>, or in older releases <c>Are you sure to continue?[Y/N]</c>) and is answered <c>y</c>; the question is recognised by the yes/no choice it ends in, <c>[Y/N]</c> or <c>(y/n)</c>
/// ("save"). The save runs in whatever view the session is in and leaves it as it was. The wait for the end of a save is <see cref="SAVE_TIMEOUT_SECONDS"/> seconds,
/// whatever the read timeout of the session is, because a device can take several minutes. The session ends with <c>quit</c>.
/// </para>
/// <para>
/// <b>Rejections.</b> A line the device refuses is answered with a line that starts with <c>Error:</c> (HuaweiScript transcript, <c>RejectedConfig</c>). Lines that start with <c>Info:</c> or <c>Warning:</c> are
/// notices and questions, and a line that holds <c>Error:</c> only after such a start, or <c>error:</c> in lower case, is no rejection.
/// </para>
/// <para>
/// <b>Logins.</b> In a dialog login (a Telnet session, for example) the platform logs in with a user name and a password, each written with the Enter key. No question a device may ask during or after a login is
/// answered, over SSH or in a dialog; over SSH nothing at all is written before the first prompt.
/// </para>
/// </remarks>
internal static class HuaweiPlatform
{
	/// <summary>The seconds the end of a save is waited for, five minutes. It is fixed and does not depend on the read timeout of the session.</summary>
	internal const int SAVE_TIMEOUT_SECONDS = 300;

	/// <summary>The command that turns paging off for the current terminal.</summary>
	internal const string PAGING_COMMAND = "screen-length 0 temporary";

	/// <summary>The characters a device name and the name of a view are made of: letters, digits, hyphens, underscores, dots and blanks.</summary>
	internal const string NAME_CLASS = "[A-Za-z0-9_. -]";

	/// <summary>
	/// The prompt at the end of the text, on a line of its own: an optional <c>HRP_M</c> or <c>HRP_S</c>, then either <c>&lt;name&gt;</c> or <c>[name]</c> with the view after the name, an optional <c>~</c> or <c>*</c>
	/// behind the opening bracket, and at most blanks after the closing character. It is evaluated with <see cref="RegexOptions.Multiline"/>.
	/// </summary>
	internal const string PROMPT_PATTERN = @"^(?:HRP_[MS])?(?:<[~*]?" + NAME_CLASS + @"+>|\[[~*]?" + NAME_CLASS + @"+(?:-[^\]\r\n]*)?\])[ \t]*\z";

	/// <summary>The prompt of the user view on a line of its own, whatever follows the line. It is evaluated case-exactly, with the line anchors inside the expression.</summary>
	internal const string USER_VIEW_PROMPT_PATTERN = @"(?m)^(?:HRP_[MS])?<[~*]?" + NAME_CLASS + @"+>[ \t]*\r?$";

	/// <summary>The decoration that stands in front of the device name in a prompt: the optional hot-standby marker, the opening bracket, and the optional state mark.</summary>
	internal const string PROMPT_LEAD_PATTERN = @"(?:HRP_[MS])?[<\[][~*]?";

	/// <summary>A prompt of a view in brackets, at the end of the text, on a line of its own. It is evaluated with <see cref="RegexOptions.Multiline"/>.</summary>
	internal const string CONFIG_PROMPT_PATTERN = @"^(?:HRP_[MS])?\[[^\r\n]*\][ \t]*\z";

	/// <summary>A line that starts, after any blanks, with <c>Error:</c>. It is evaluated with <see cref="RegexOptions.Multiline"/> and case-exactly.</summary>
	internal const string ERROR_LINE_PATTERN = @"^[ \t]*Error:";

	/// <summary>
	/// The question of a save, at the end of the text: a yes/no choice, <c>[Y/N]</c> or <c>(y/n)</c> in either letter case, that ends the line. Behind the choice stand at most the default answer in brackets
	/// (<c>[n]</c>), blanks and a colon. The words in front of the choice are not looked at.
	/// </summary>
	internal const string SAVE_QUESTION_PATTERN = @"(?:\[[Yy]/[Nn]\]|\([Yy]/[Nn]\))(?:\[[YyNn]\])?[ \t]*:?[ \t]*\z";

	/// <summary>The prompt for the user name of a dialog login: <c>username</c>, <c>user name</c> or <c>login</c> and a colon, at the end of the text. It is evaluated without regard to case.</summary>
	internal const string DIALOG_USER_NAME_PATTERN = @"(?:username|user name|login):[ \t]*\z";

	/// <summary>The prompt for the password of a dialog login: <c>password</c> and a colon, at the end of the text. It is evaluated without regard to case.</summary>
	internal const string DIALOG_PASSWORD_PATTERN = @"password:[ \t]*\z";

	/// <summary>Gets the fingerprints of Huawei VRP, of every release.</summary>
	/// <value>One signature: the long form of the software banner, or the short form with the registered-mark sign spelled <c>(R)</c>.</value>
	/// <remarks>
	/// The banner is printed by every VRP release, including the releases that a more specific platform describes, so the accuracy is <see cref="DetectionSignature.SHARED_PRIORITY"/>: a device that matches both is reported as
	/// the more specific platform.
	/// </remarks>
	internal static IReadOnlyList<DetectionSignature> Fingerprints { get; } =
	[
		new DetectionSignature
		{
			Command = "display version",
			Pattern = @"Huawei Versatile Routing Platform Software|VRP \(R\) software",
			Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
			Priority = DetectionSignature.SHARED_PRIORITY,
		},
	];

	/// <summary>Gets how the platform enters and leaves the system view.</summary>
	/// <value><c>system-view</c> and <c>return</c>.</value>
	internal static ConfigSpec Config { get; } = new()
	{
		EnterCommand = "system-view",
		ExitCommand = "return",
	};

	/// <summary>Gets the description of the platform.</summary>
	/// <value>An immutable descriptor that validates clean, with the port-state profile of the platform attached (the two Huawei platforms hold the same profile).</value>
	internal static PlatformDescriptor Descriptor { get; } = new PlatformDescriptor
	{
		Name = "huawei",
		ConfigFamily = HuaweiConfigData.Family,
		Aliases = ["huawei_vrp"],
		Detection = Fingerprints,
		AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog],
		DialogLogin = new DialogLoginSpec
		{
			UserNamePattern = DIALOG_USER_NAME_PATTERN,
			PasswordPattern = DIALOG_PASSWORD_PATTERN,
			UserNameTerminator = null,
			PasswordTerminator = null,
		},
		TemplatePlatform = "huawei_vrp",
		Terminal = new TerminalSpec
		{
			RemovesEscapeSequences = true,
			LogoutCommand = "quit",
		},
		Prompt = new PromptSpec
		{
			// The prompt is drawn whole on a line of its own and shows the view, so the reply to a mode command ends at the prompt that tells the mode.
			TrustsReplyPrompt = true,
			Terminators = [">", "]"],
			Pattern = PROMPT_PATTERN,
			PatternOptions = RegexOptions.Multiline,
			BasePromptLead = PROMPT_LEAD_PATTERN,
			Modes = [new ModeRule { Mode = PlatformMode.Config, Pattern = CONFIG_PROMPT_PATTERN, Options = RegexOptions.Multiline }],
		},
		Setup = [new SetupStep { Command = PAGING_COMMAND, Role = SetupStepRole.Paging }],
		Retrieval = new ConfigRetrievalSpec
		{
			RunningCommand = "display current-configuration",
			StartupCommand = "display saved-configuration",
		},
		Config = Config,
		ErrorPatterns =
		[
			new ErrorPattern
			{
				Pattern = ERROR_LINE_PATTERN,
				Options = RegexOptions.Multiline,
				Origin = PatternOrigin.Transcript,
				Source = "HuaweiScript transcript (RejectedConfig)",
			},
		],
		Commit = new CommitSpec { Model = CommitModel.Immediate },
		Save = new SaveSpec
		{
			Command = "save",
			Confirm = true,
			ConfirmPattern = SAVE_QUESTION_PATTERN,
			ConfirmResponse = "y",
		},
		Timing = new TimingSpec { SaveTimeout = TimeSpan.FromSeconds(SAVE_TIMEOUT_SECONDS) },
	}.WithExtension(HuaweiPortStateProfile.Value);
}
