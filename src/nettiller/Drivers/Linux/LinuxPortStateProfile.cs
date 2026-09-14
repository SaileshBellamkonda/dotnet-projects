// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// The port-state profile of the Linux platform (<c>linux</c>).
/// </summary>
/// <remarks>
/// <para>
/// Port state: "ip link show &lt;if&gt;" reports the flag list of the interface: no "UP" flag means administratively down, and the "LOWER_UP" flag is the carrier (operational) state. A change takes
/// effect at once, and only on an interface that an allow pattern names (the interface may carry the session).
/// </para>
/// </remarks>
internal static class LinuxPortStateProfile
{
	/// <summary>The flag list of <c>ip link</c> with the <c>LOWER_UP</c> flag (the carrier): the link is up. Only the flag list counts, not a <c>LOWER_UP</c> in an alias or a description.</summary>
	/// <remarks>The router platforms that read <c>ip link</c> keep their own copies of this text and of the two below; the frozen port-state vectors hold the text of each profile, so a change to any copy is a change to a vector that fails there.</remarks>
	private const string LINK_OPER_UP = @"^(?:\d+:\s+)?\S+:\s+<(?:[^>]*,)?LOWER_UP(?:,[^>]*)?>";

	/// <summary>The flag list of <c>ip link</c> with no <c>UP</c> flag in it: the interface is administratively down (every flag differs from <c>UP</c> at some position, ends before it does, or goes on after it).</summary>
	private const string LINK_ADMIN_DOWN = @"^(?:\d+:\s+)?\S+:\s+<(?:(?:[^,<>\sU][^,<>\s]*|U[^,<>\sP][^,<>\s]*|U|UP[^,<>\s]+)(?:,(?:[^,<>\sU][^,<>\s]*|U[^,<>\sP][^,<>\s]*|U|UP[^,<>\s]+))*)?>";

	/// <summary>The flag list of <c>ip link</c> with the <c>UP</c> flag and without <c>LOWER_UP</c>: the interface is enabled and has no carrier. The pattern of the up state is the flag list with the <c>LOWER_UP</c> flag, so the two never match one flag list.</summary>
	private const string LINK_OPER_DOWN = @"^(?:\d+:\s+)?\S+:\s+<(?:(?:[^,<>\sL][^,<>\s]*|L[^,<>\sO][^,<>\s]*|L|LO[^,<>\sW][^,<>\s]*|LO|LOW[^,<>\sE][^,<>\s]*|LOW|LOWE[^,<>\sR][^,<>\s]*|LOWE|LOWER[^,<>\s\u005F][^,<>\s]*|LOWER|LOWER_[^,<>\sU][^,<>\s]*|LOWER_|LOWER_U[^,<>\sP][^,<>\s]*|LOWER_U|LOWER_UP[^,<>\s]+),)*UP(?:,(?:[^,<>\sL][^,<>\s]*|L[^,<>\sO][^,<>\s]*|L|LO[^,<>\sW][^,<>\s]*|LO|LOW[^,<>\sE][^,<>\s]*|LOW|LOWE[^,<>\sR][^,<>\s]*|LOWE|LOWER[^,<>\s\u005F][^,<>\s]*|LOWER|LOWER_[^,<>\sU][^,<>\s]*|LOWER_|LOWER_U[^,<>\sP][^,<>\s]*|LOWER_U|LOWER_UP[^,<>\s]+))*>";

	/// <summary>Gets the profile.</summary>
	/// <value>An immutable profile that validates clean.</value>
	internal static PortStateProfile Value { get; } = new()
	{
		StatusCommand = "ip link show {interface}",
		DiagnosticCommands =
		[
			"ip link show {interface}",
			"ip -s link show {interface}",
			"ethtool {interface}",
			"ethtool -S {interface}",
		],
		ShutdownCommands = ["ip link set dev {interface} down"],
		NoShutdownCommands = ["ip link set dev {interface} up"],
		AdminDownPatterns = [LINK_ADMIN_DOWN],
		OperUpPatterns = [LINK_OPER_UP],
		OperDownPatterns = [LINK_OPER_DOWN],
		NotFoundPatterns = ["does not exist", "Cannot find device", "can't find device"],
		RequiresExplicitAllow = true,
	};
}
