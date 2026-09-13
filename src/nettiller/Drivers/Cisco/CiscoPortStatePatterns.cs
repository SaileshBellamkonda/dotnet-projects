// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// The patterns that the four port-state profiles of the Cisco platforms share. They are written for the linear-time engine (<see cref="RegexOptions.NonBacktracking"/>): no backreference, lookaround, atomic group, balancing group or conditional.
/// </summary>
internal static class CiscoPortStatePatterns
{
	/// <summary>An abbreviation the device cannot resolve to one command: never read as a link that is down, so a bounce is never attempted on it.</summary>
	internal const string AMBIGUOUS_COMMAND = @"%\s*(?:Ambiguous|Incomplete) command";

	/// <summary>The rejection of a command by the IOS-style CLI.</summary>
	internal const string INVALID_INPUT = @"%\s*Invalid input detected";

	/// <summary>The leading <c>&lt;name&gt; is ...</c> line of the IOS-style <c>show interfaces</c> output (IOS, IOS-XE, IOS-XR).</summary>
	internal const string HEADER_NAME = @"^(?<name>\S+) is ";

	/// <summary>The leading <c>&lt;name&gt; is up|down</c> line, flush left: Cisco NX-OS (<c>Ethernet1/1 is up</c>).</summary>
	internal const string UP_DOWN_HEADER_NAME = @"^(?<name>\S+) is (?:up|down)\b";
}
