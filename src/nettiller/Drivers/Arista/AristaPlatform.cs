// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Arista;

/// <summary>
/// The description of Arista EOS as a platform (<c>arista_eos</c>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Family pieces.</b> <c>enable</c>, <c>configure terminal</c> and <c>end</c>, the rejections, the commit model and the save (<c>copy running-config startup-config</c>, which asks nothing) are the shared ones of a Cisco-style
/// command line (<see cref="ClassicCliPieces"/>). The host name is never abbreviated, so the base prompt is the whole host name, found after the setup. A dollar sign ends a prompt as the hash and the angle bracket do (the shell
/// prompt of the device), and the terminal removes escape sequences.
/// </para>
/// <para>
/// <b>Setup.</b> Paging is turned off first, and the width is set second. Both are ordinary steps: the echo of the command is checked and the prompt ends the reply. What the device says in the reply is not waited for.
/// </para>
/// <para>
/// <b>Configuration sessions.</b> A named configuration session has the prompt <c>host(config-s-name)#</c>, which is a configuration prompt. A session that was left without a commit or an abort stays pending, and
/// the privileged prompt then names it, <c>host(name)#</c>, which is not a configuration prompt (the rule of the family needs <c>(conf</c>). The entering command is read to a configuration prompt
/// (<see cref="ClassicCliPieces.CONFIG_PROMPT_PATTERN"/>) at the end of the text, so the pending-session prompt, which also ends in a hash, does not end that read.
/// </para>
/// <para>
/// <b>Detection.</b> One fingerprint, which belongs to the description and so exists only while the driver is registered: the reply to <c>show version</c> names the vendor or the virtual switch (<see cref="Fingerprints"/>).
/// </para>
/// <para>
/// <b>Logins.</b> The platform accepts a login that the transport authenticates and a login dialog in the session; the dialog is the default one of <see cref="DialogLoginSpec"/>.
/// </para>
/// </remarks>
internal static class AristaPlatform
{
	/// <summary>Gets the fingerprints of Arista EOS.</summary>
	/// <value>One signature: the vendor name or the name of the virtual switch, each as a word.</value>
	/// <remarks>The name of the container image is not a word of the physical or virtual switch, so a reply that holds only that name does not match.</remarks>
	internal static IReadOnlyList<DetectionSignature> Fingerprints { get; } =
	[
		new DetectionSignature
		{
			Command = "show version",
			Pattern = @"\b(?:Arista|vEOS)\b",
			Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
			Priority = DetectionSignature.SPECIFIC_PRIORITY,
		},
	];

	/// <summary>Gets the description of the platform.</summary>
	/// <value>An immutable descriptor that validates clean, with the port-state profile of the platform attached.</value>
	internal static PlatformDescriptor Descriptor { get; } = (ClassicCliPieces.Common with
	{
		Name = "arista_eos",
		ConfigFamily = AristaConfigData.Family,
		AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog],
		DialogLogin = new DialogLoginSpec(),
		Detection = Fingerprints,
		Terminal = new TerminalSpec { RemovesEscapeSequences = true },
		Prompt = ClassicCliPieces.Prompt with
		{
			TrustsReplyPrompt = true,
			Terminators = ["#", ">", "$"],
		},
		Setup = [ClassicCliPieces.Paging, ClassicCliPieces.Width with { Expect = null, VerifyEcho = true }],
		Config = ClassicCliPieces.Config with { EnterExpect = ClassicCliPieces.CONFIG_PROMPT_PATTERN },
	}).WithExtension(AristaPortStateProfile.Value);
}
