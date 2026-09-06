// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers.Platforms;

/// <summary>
/// The description of a device whose platform is not known: a terminal server, or any device that has a prompt and nothing else the engine can rely on.
/// </summary>
/// <remarks>
/// <para>
/// The platform has no modes, no setup, no configuration mode, no save, and no commit. A descriptor cannot say "no prompt at all", so the prompt is any line that ends in a common terminator
/// (<c>#</c>, <c>&gt;</c>, <c>$</c>, <c>%</c>); a device with a prompt that ends differently sets <see cref="CommandOptions.ReplyEndPattern"/> for its commands. The session does not even look for
/// the first prompt (see <see cref="GenericDriver"/>), so a console that shows a login banner and waits is usable at once. There is no logout command: the session just closes the connection.
/// </para>
/// <para>
/// <b>Terminal servers.</b> A terminal server is the typical device of this platform: it forwards the console of another device and has no CLI of its own that the engine could rely on. The keys
/// <c>generic</c>, <c>generic_termserver</c> and <c>terminal_server</c> serve it, with a login that the transport authenticates or a login dialog in the session; all of them use this description and <see cref="TerminalServerDriver"/>.
/// The device needs no login exchange of its own, so a dialog needs nothing that a login of the transport does not.
/// </para>
/// </remarks>
internal static class GenericPlatform
{
	/// <summary>Gets the description of the platform.</summary>
	/// <value>An immutable descriptor that validates clean.</value>
	internal static PlatformDescriptor Descriptor { get; } = new()
	{
		Name = "generic",
		Aliases = ["generic_termserver", "terminal_server"],
		AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog],
		Terminal = new TerminalSpec { LogoutCommand = string.Empty },
		Prompt = new PromptSpec
		{
			Terminators = ["#", ">", "$", "%"],
			Pattern = @"[#>$%][ \t]*\z",
		},
	};
}

/// <summary>
/// The driver of a device whose platform is not known: it sends the first Enter and leaves everything else to the caller.
/// </summary>
/// <remarks>The registry serves it through <see cref="TerminalServerDriver"/>, which names the family the keys belong to.</remarks>
internal class GenericDriver : DeviceDriver
{
	/// <summary>Initializes a new instance of the <see cref="GenericDriver"/> class.</summary>
	internal GenericDriver()
		: base(GenericPlatform.Descriptor)
	{
	}

	/// <inheritdoc/>
	protected internal override ValueTask PrepareAsync(DriverContext context, CancellationToken cancellationToken) => ValueTask.CompletedTask;
}
