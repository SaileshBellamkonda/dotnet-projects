// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.MikroTik;

/// <summary>
/// The port-state profile of the MikroTik RouterOS platform (<c>mikrotik_routeros</c>).
/// </summary>
/// <remarks>
/// <para>
/// Port state, captured from RouterOS 7.23.8 (2026-10-31, Cloud Hosted Router) at the sized login. The status read filters the listing by the name of the interface, and says that it must not page
/// (<c>/interface print terse without-paging where name=&lt;name&gt;</c>): a terminal that is not sized pages a <c>print</c> by row, and the pager prompt swallows the keys that follow. The reply is one line, with the
/// item number, the flags and then <c>key=value</c> pairs: the flag <c>R</c> is running (<c>4 R name=vlan-lab ...</c>), <c>X</c> is disabled by an operator (<c>4 X name=vlan-lab ...</c>), and an interface that is enabled
/// and not running, such as an EoIP tunnel whose peer does not answer, has neither (<c>2 name=eoip-lab ...</c>). The flags column is as wide as the flags of the one line, so a line without flags has a single blank between
/// the number and the name. The patterns read the flags between the number and <c>name=</c> and nothing else, so a value that holds an <c>R</c> or an <c>X</c> (a comment) cannot change the state.
/// </para>
/// <para>
/// A name the device does not have prints nothing at all, no line and no error, so the empty reply is the one answer of a missing interface (<see cref="PortStateProfile.EmptyReplyIsNotFound"/>) and the profile lists no
/// not-found pattern. A rejected command prints a plain line of text that matches no state pattern, so it reads as unknown. The change is <c>/interface disable</c> and <c>/interface enable</c> by name, which take effect when
/// Enter is pressed (no commit, no candidate); the name of a missing interface is answered with <c>no such item</c>. The profile reads no name of its own: RouterOS accepts the exact name only. The loopback <c>lo</c> is in
/// the platform-independent deny list of the flow; no management interface is named, since RouterOS carries the session on whichever interface the operator reaches it by.
/// </para>
/// </remarks>
internal static class MikroTikPortStateProfile
{
	/// <summary>Gets the profile.</summary>
	/// <value>An immutable profile that validates clean.</value>
	internal static PortStateProfile Value { get; } = new()
	{
		StatusCommand = "/interface print terse without-paging where name={interface}",
		DiagnosticCommands =
		[
			"/interface print terse without-paging where name={interface}",
			"/interface print without-paging where name={interface}",
		],
		ShutdownCommands = ["/interface disable {interface}"],
		NoShutdownCommands = ["/interface enable {interface}"],
		AdminDownPatterns = [@"^[ \t]*\d+[ \t]+[A-Z]*X[A-Z]*[ \t]+name="],
		OperUpPatterns = [@"^[ \t]*\d+[ \t]+[A-Z]*R[A-Z]*[ \t]+name="],
		OperDownPatterns = [@"^[ \t]*\d+[ \t]+(?:[A-QS-WYZ]+[ \t]+)?name="],
		EmptyReplyIsNotFound = true,
	};
}
