// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// The description of a Linux shell as a platform.
/// </summary>
/// <remarks>
/// <para>
/// A shell has two prompts, <c>$</c> for a user and <c>#</c> for root. The privileged mode is entered with <c>sudo -s</c>, and it is also the configuration mode: a configuration "session" on a
/// host is a root shell, left with <c>exit</c>. The prompt changes shape with the privilege (<c>user@host:~$</c> becomes <c>root@host:~#</c>), so the base prompt is found again after each change.
/// </para>
/// <para>
/// <b>Prompt versus text.</b> The lecture that <c>sudo</c> prints the first time lists points that start with <c>#</c>, and it can arrive in pieces; no part of it is a root prompt or the request for the password.
/// </para>
/// <para>
/// <b>No error patterns.</b> A shell's replies vary too much to bind a rejection reliably, so the platform declares none and the caller opts in with <see cref="ConfigOptions.ErrorPattern"/>.
/// There is no save and no commit: configuration takes effect as the lines are entered.
/// </para>
/// </remarks>
internal static class LinuxPlatform
{
	/// <summary>The password request of <c>sudo</c>: the word and a colon on the last line of the text, with nothing but blanks behind the colon.</summary>
	/// <remarks>
	/// The wording between them varies with the host (<c>[sudo] password for name:</c>, <c>Password:</c>), so any text on the same line is allowed, and the platform ignores letter case. The end of the text is required because only
	/// a line that waits for input ends it: an earlier line that ends in a colon is a notice.
	/// </remarks>
	internal static string PASSWORD_PROMPT_PATTERN => @"password[^\r\n]*:[ \t]*\z";

	/// <summary>Gets the fingerprints of a Linux shell.</summary>
	/// <value>One signature for what <c>uname</c> reports.</value>
	/// <remarks>
	/// The accuracy is <see cref="DetectionSignature.SHARED_PRIORITY"/>: every system that is built on Linux reports the same, including the router platforms that run on it, which are reported instead because their own
	/// fingerprints rank higher.
	/// </remarks>
	internal static IReadOnlyList<DetectionSignature> Fingerprints { get; } =
	[
		new DetectionSignature
		{
			Command = "uname -a",
			// The name at the very start of a line, then the host name and a release, which begins with a digit; blanks and tabs only between them, so the three are on one line.
			Pattern = @"^Linux[ \t]+\S+[ \t]+[0-9]",
			Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline,
			Priority = DetectionSignature.SHARED_PRIORITY,
		},
	];

	/// <summary>Gets the description of the platform.</summary>
	/// <value>An immutable descriptor that validates clean, with the port-state profile of the platform attached.</value>
	internal static PlatformDescriptor Descriptor { get; } = new PlatformDescriptor
	{
		Name = "linux",
		ConfigFamily = ConfigFamilyId.None,
		TemplatePlatform = "linux",
		FileTransferPlatform = "linux",
		SupportsMultipleChannels = true,
		Terminal = new TerminalSpec { RemovesEscapeSequences = true },
		Prompt = new PromptSpec
		{
			// The prompt of the login user first, as it is the one a session starts with.
			Terminators = ["$", "#"],
			Pattern = @"[\$#][ \t]*\z",
			RebaseOnModeChange = true,
			// Only root needs a rule, every other prompt being a user's. A "#" that nothing but blanks precede is an indented list in a notice, such as the sudo lecture, unless it starts its line.
			Modes = [new ModeRule { Mode = PlatformMode.Enable, Pattern = @"(?<=^\r*|[^ \t\r\n][ \t]*)#[ \t]*\z", Options = RegexOptions.Multiline }],
		},
		Enable = new EnableSpec
		{
			Command = "sudo -s",
			SecretPattern = PASSWORD_PROMPT_PATTERN,
			SecretPatternOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
			ExitCommand = "exit",
		},
		Config = new ConfigSpec { IsEnableMode = true },
		Commit = new CommitSpec { Model = CommitModel.Immediate },
		Detection = Fingerprints,
	}.WithExtension(LinuxPortStateProfile.Value);
}
