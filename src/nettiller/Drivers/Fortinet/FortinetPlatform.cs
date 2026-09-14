// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// The description of Fortinet FortiOS as a platform.
/// </summary>
/// <remarks>
/// <para>
/// <b>Prompts.</b> The prompt ends in <c>#</c> (or <c>$</c>) and starts with the host name, <c>FGT-01 # </c>. Inside a block of configuration lines the prompt shows the block in parentheses,
/// <c>FGT-01 (system) # </c>, and with virtual domains the global scope shows <c>FGT-01 (global) # </c> (the prompts of the FortinetScript device). The platform has no enable mode and no configuration mode:
/// every administrator account lands in the CLI with the rights of its profile, and configuration lines are typed at the prompt, inside <c>config</c> and <c>edit</c> blocks.
/// </para>
/// <para>
/// <b>No commit, no save, no setup as data.</b> The lines of a block are applied when the block ends, so there is no candidate configuration to commit and no command to save. The session setup turns the
/// pager off, which depends on virtual domains and is therefore written in code (see the Fortinet driver). A rejected line is recognised by the error pattern the driver gives, not by
/// the description.
/// </para>
/// <para>
/// <b>Configuration.</b> <c>show full-configuration</c> prints the whole running configuration, defaults included (the reply of the FortinetScript device). The configuration is persistent, so there is
/// no startup configuration to display. The session ends with <c>exit</c>.
/// </para>
/// <para>
/// <b>Questions.</b> The device can stop in the middle of a line and wait: for the password of the administrator who is logged in (after <c>set password</c>, <c>end</c>, or <c>delete</c> on an administrator), or
/// for a <c>y</c> or <c>n</c> on a line that ends in <c>(y/n)</c>. The description names both as a confirmation that the session never gives: it writes only the interrupt sequence of the terminal and reports the line as
/// failed (<see cref="PromptSpec.ArgumentQuestionAsksConfirmation"/>).
/// </para>
/// <para>
/// <b>Detection.</b> One fingerprint, which belongs to the description and so exists only while the driver is registered: the reply to <c>get system status</c> names the firewall or the operating system (<see cref="Fingerprints"/>).
/// </para>
/// <para>
/// <b>Config family.</b> The platform names the family <c>fortios</c> (<see cref="FortinetConfigData.Family"/>), whose two rules drop the header comments with the model and firmware build and with the version of the configuration file (<see cref="FortinetConfigData"/>).
/// </para>
/// </remarks>
internal static class FortinetPlatform
{
	/// <summary>The command that ends a session on the device.</summary>
	internal const string LOGOUT_COMMAND = "exit";

	/// <summary>Gets the fingerprints of FortiOS.</summary>
	/// <value>One signature: the name of the firewall or the name of the operating system.</value>
	/// <remarks>The names of the other Fortinet products are not among them.</remarks>
	internal static IReadOnlyList<DetectionSignature> Fingerprints { get; } =
	[
		new DetectionSignature
		{
			Command = "get system status",
			Pattern = @"FortiGate|FortiOS",
			Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
			Priority = DetectionSignature.SPECIFIC_PRIORITY,
		},
	];

	/// <summary>Gets the description of the platform.</summary>
	/// <value>An immutable descriptor that validates clean, with the port-state profile of the platform attached.</value>
	internal static PlatformDescriptor Descriptor { get; } = new PlatformDescriptor
	{
		Name = "fortinet",
		ConfigFamily = FortinetConfigData.Family,
		Prompt = new PromptSpec
		{
			Terminators = ["#", "$"],

			// A whole line that ends the text: the engine counts it only when nothing follows, so the same words in a listing are output.
			ArgumentQuestionPattern = @"^(?:Please enter current administrator password: |[^\r\n]*\(y/n\))[ \t]*\z",
			ArgumentQuestionPatternOptions = RegexOptions.Multiline | RegexOptions.CultureInvariant,
			ArgumentQuestionAsksConfirmation = true,
		},
		Terminal = new TerminalSpec { LogoutCommand = LOGOUT_COMMAND },
		Retrieval = new ConfigRetrievalSpec { RunningCommand = "show full-configuration" },
		Detection = Fingerprints,
	}.WithExtension(FortinetPortStateProfile.Value);
}
