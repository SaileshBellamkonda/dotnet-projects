// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Frr;

/// <summary>
/// The description of FRRouting, reached through its <c>vtysh</c> shell, as a platform.
/// </summary>
/// <remarks>
/// <para>
/// <b>Prompt.</b> <c>vtysh</c> is Cisco-like: the prompt is <c>host# </c>, <c>host(config)# </c> or <c>host(config-if)# </c> (a trailing space, never abbreviated), so the base prompt keeps the whole
/// host name. It starts in the privileged mode, so there is no enable mode. The prompt terminator is <c>#</c> only: the login banner contains a <c>&gt;</c> (<c>ssh root@&lt;node&gt;</c>), and a search for
/// the usual <c>#</c> or <c>&gt;</c> could stop inside it and take a line of the banner for the prompt.
/// </para>
/// <para>
/// <b>Session setup.</b> Login prints noise before the first prompt (a banner, then <c>% Can't open configuration file /etc/frr/vtysh.conf ...</c> and the version greeting), so preparation waits
/// for the first <c>#</c> that ends a line of text and reads nothing before it as a prompt. Paging is turned off with <c>terminal length 0</c>. <c>vtysh</c> has no <c>terminal width</c> command (it prints
/// <c>% Unknown command: terminal width 511</c>), so the platform has no width step; the pseudo-terminal of the SSH shell is already wide enough that nothing wraps.
/// </para>
/// <para>
/// <b>No commit model.</b> A line takes effect in the running configuration of the daemons as it is typed. There is no startup configuration to read back: <c>write memory</c> writes one file per daemon
/// and is the only save; an Enter is written first, so the prompt of the command before it cannot end the read of the reply. A save counts only when the reply holds the
/// <c>Configuration saved to</c> line that <c>vtysh</c> prints for each daemon it wrote; a reply without it is a failed save. Configuration mode is entered with <c>configure terminal</c> and left with
/// <c>end</c>, and its prompts end in <c>)#</c>. A router without a host name prompts <c>(null)# </c>, which is not one of them.
/// </para>
/// <para>
/// <b>Notes are not rejections.</b> Entering an interface that is already configured prints <c>% Configuration applied with notes:</c> and <c>No changes found to be committed!</c> before the prompt, and
/// the banner complains about <c>vtysh.conf</c> with a <c>%</c> line too. The rejection patterns name the texts a refused line prints and nothing broader, so a note is never an error: the four texts of a
/// line that does not parse or names no interface, <c>% Configuration failed.</c> and <c>% Refusing ...</c> of a daemon that does not take the change, <c>&lt;daemon&gt; is not running</c>, and
/// <c>Please specify ...</c>.
/// </para>
/// <para>
/// <b>A save can fail for one daemon.</b> <c>write memory</c> goes on with the other daemons and still prints their <c>Configuration saved to</c> lines, so a line that starts with <c>Can't</c>
/// (<c>Can't backup old configuration file ...</c>) fails the save. The complaint about <c>vtysh.conf</c> starts with <c>%</c> and does not.
/// </para>
/// </remarks>
internal static class FrrPlatform
{
	/// <summary>The line <c>write memory</c> prints for each daemon it wrote (<c>Configuration saved to /etc/frr/zebra.conf</c>), case-exactly apart from the first letter.</summary>
	internal const string SAVED_MARKER_PATTERN = "[Cc]onfiguration saved to";

	/// <summary>Gets the fingerprints of FRRouting.</summary>
	/// <value>Two signatures: the greeting of the routing shell printed at login, and the product name in the reply to <c>show version</c>.</value>
	internal static IReadOnlyList<DetectionSignature> Fingerprints { get; } =
	[
		new DetectionSignature
		{
			Source = DetectionSource.LoginText,
			Pattern = @"Hello, this is FRRouting",
			Priority = DetectionSignature.SPECIFIC_PRIORITY,
		},
		new DetectionSignature
		{
			Command = "show version",
			Pattern = @"^FRRouting\s+\d",
			Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline,
			Priority = DetectionSignature.SPECIFIC_PRIORITY,
		},
	];

	/// <summary>Gets the description of the platform.</summary>
	/// <value>An immutable descriptor that validates clean, with the port-state profile of the platform attached.</value>
	internal static PlatformDescriptor Descriptor { get; } = new PlatformDescriptor
	{
		Name = "frr",
		Detection = Fingerprints,
		Prompt = new PromptSpec
		{
			// The reply to a mode command ends at a prompt of one line that shows the mode, and a configuration line applies at once: the mode is taken from that prompt.
			TrustsReplyPrompt = true,
			Terminators = ["#"],
			Pattern = @"#[ \t]*\z",
			BasePromptAfterSetup = true,
			// "(null)# " is the prompt of a router without a host name.
			Modes = [new ModeRule { Mode = PlatformMode.Config, Pattern = @"(?<!\(null)\)#[ \t]*\z" }],
		},
		Setup = [new SetupStep { Command = "terminal length 0", Role = SetupStepRole.Paging }],

		// vtysh keeps no startup configuration that a read could return.
		Retrieval = new ConfigRetrievalSpec { RunningCommand = "show running-config" },
		Config = new ConfigSpec
		{
			EnterCommand = "configure terminal",
			ExitCommand = "end",
		},
		ErrorPatterns =
		[
			new ErrorPattern
			{
				Pattern = @"^[ \t]*%[ \t]*(?:Unknown[ \t]+command|Command[ \t]+incomplete|Ambiguous[ \t]+command|Can't[ \t]+find[ \t]+interface)(?![\w-])",
				Options = RegexOptions.Multiline,
				Origin = PatternOrigin.Capture,
				Source = "frr-10.7.1 vtysh lab: rejected commands",
			},
			new ErrorPattern
			{
				Pattern = @"^[ \t]*(?:%[ \t]*(?:Configuration[ \t]+failed\.|Refusing[ \t])|(?:zebra|[a-z0-9]+d)[ \t]+is[ \t]+not[ \t]+running\b|Please[ \t]+specify[ \t])",
				Options = RegexOptions.Multiline,
				Origin = PatternOrigin.Capture,
				Source = "frr-10.7.1 vtysh lab: refused changes and a daemon that does not run",
			},
			new ErrorPattern
			{
				Pattern = @"^Can't[ \t][^\r\n]*",
				Options = RegexOptions.Multiline,
				Scope = ErrorScope.Save,
				Origin = PatternOrigin.Capture,
				Source = "frr-10.7.1 vtysh lab: write memory with a file that a daemon cannot back up or write",
			},
		],
		Commit = new CommitSpec { Model = CommitModel.Immediate },
		Save = new SaveSpec { Command = "write memory", ProbePromptFirst = true, SuccessPatterns = [SAVED_MARKER_PATTERN] },
	}.WithExtension(FrrPortStateProfile.Value);
}
