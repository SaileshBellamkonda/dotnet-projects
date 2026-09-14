// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Frr;

/// <summary>
/// The port-state profile of the FRRouting platform (<c>frr</c>).
/// </summary>
/// <remarks>
/// <para>
/// Port state, captured from FRR 10.7.1 (quay.io/frrouting/frr:containerlab-10.7.1, 2026-10-09). Only the singular "show interface &lt;name&gt;" exists (the plural is "% Unknown command"). Its first
/// line is "Interface eth1 is up, line protocol is up"; a port whose peer is gone (no carrier) is "Interface eth1 is up, line protocol is down" (administratively up, so OperDown); an operator's
/// shutdown is "Interface eth1 is down", and FRR never prints "administratively". A missing interface is "% Can't find interface eth9". The admin-down pattern is anchored to the header so the
/// peer-down line never matches it. There is no commit model. eth0 is the management interface of a containerlab node (the SSH path), so it is protected on this platform only. Only the status command
/// is interface-scoped, so it is the only diagnostic.
/// </para>
/// </remarks>
internal static class FrrPortStateProfile
{
	/// <summary>The text of the answer to a command that is cut short or matches more than one command: <c>% Ambiguous command</c> or <c>% Incomplete command</c>.</summary>
	/// <remarks>The Cisco platforms read the same answer and keep their own copy of the text in the profiles package; the frozen port-state vectors hold the text of each profile, so a change to either copy is a change to a vector that fails there.</remarks>
	private const string AMBIGUOUS_COMMAND = @"%\s*(?:Ambiguous|Incomplete) command";

	/// <summary>Gets the profile.</summary>
	/// <value>An immutable profile that validates clean.</value>
	internal static PortStateProfile Value { get; } = new()
	{
		StatusCommand = "show interface {interface}",
		DiagnosticCommands = ["show interface {interface}"],
		ShutdownCommands = ["interface {interface}", "shutdown"],
		NoShutdownCommands = ["interface {interface}", "no shutdown"],
		AdminDownPatterns = [@"^Interface \S+ is down\b"],
		OperUpPatterns = ["line protocol is up"],
		OperDownPatterns = ["line protocol is down"],
		NotFoundPatterns = [@"%\s*Can't find interface", @"%\s*Unknown command", @"%\s*Command incomplete", AMBIGUOUS_COMMAND],
		NamePattern = @"^Interface (?<name>\S+) is ",
		ManagementInterfacePatterns = [@"^eth0(?:\.\d+)?$"],
	};
}
