// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers.Platforms;

/// <summary>
/// The driver of the terminal-server device types: the generic platform under the name the registry and its callers give the family.
/// </summary>
/// <remarks>
/// <para>
/// A terminal server forwards the console of another device, so there is nothing to prepare, no mode to track, and no command to send beyond what the caller types: the session sends the first Enter and leaves
/// everything else to the caller (see <see cref="GenericDriver"/>). The class adds nothing to that. It exists because the keys <c>generic</c>, <c>generic_termserver</c>, <c>terminal_server</c> and their Telnet
/// variants are one family of the registry, and a caller or a test that asks which family a device type belongs to asks for this type.
/// </para>
/// </remarks>
internal sealed class TerminalServerDriver : GenericDriver
{
	/// <summary>Initializes a new instance of the <see cref="TerminalServerDriver"/> class.</summary>
	internal TerminalServerDriver()
	{
	}
}
