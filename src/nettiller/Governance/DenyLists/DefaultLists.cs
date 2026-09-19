// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// The lists of dangerous commands that the library supplies, one for each platform of the built-in drivers that the library holds commands for, keyed by the base device type of the platform.
/// </summary>
/// <remarks>
/// <para>
/// The keys are the names of the platforms, which are the base device types the registry holds them under: an alias of a platform (<c>cisco_xe</c>, <c>cisco_ioswlc</c>) answers with the list of its platform, so a list of its own would be the same list again.
/// The generic platform, which stands for a terminal server or a device whose platform is not known, has no list, and neither has FRR: its driver talks to the routing shell and not to a shell of the host, so the commands that stop or erase a host are no
/// commands of it, and no command of the routing shell that erases or reloads the configuration or a daemon is known to this library. A host that knows one adds a list of its own. No key carries a protocol, because a list belongs to the platform and the credential
/// domain of a call, not the key, selects the protocol.
/// </para>
/// <para>
/// The package refers to no driver: the lists are data that the verbs attach to a platform only when a driver of the container answers to it (see <see cref="DenyListsBuilderExtensions.AddDangerousCommandLists(IDriversBuilder)"/>). The commands are plain
/// command text (see <see cref="DangerousCommandList"/>): the commands that erase a configuration or a file system, take a device down or set it back to its factory state.
/// </para>
/// <para>
/// <b>Provenance.</b> <see cref="DangerousCommandList.Unverified"/> is the statement of it. The lists of Linux, Nokia SR Linux and VyOS are not marked: an integration test of each runs every entry of the list against a real device of the platform, where the
/// session write gate refuses it and the device is left as it was, which does not show that the device knows the command. Every other list is a draft written from a general knowledge of the commands, checked neither against a device nor against the
/// documentation of the vendor: it is marked, and a host that relies on one reads it first. The list of MikroTik RouterOS is one of these: the platform has a lab, but no test checks its list there.
/// </para>
/// <para>
/// <b>What a command of a list reaches.</b> A command of a list is a prefix of the text of a command, followed by white space or by the end of the text, and nothing more (see <see cref="DangerousCommandList"/>). <c>rm -rf /</c> reaches <c>rm -rf /</c> and
/// <c>rm -rf / --no-preserve-root</c> and does not reach <c>rm -rf /*</c> or <c>rm -rf /tmp/x</c>, so the star form is a command of its own, and so is each formatter whose name has a file system after a dot (<c>mkfs.ext4</c>). What a prefix cannot reach is not in
/// the lists: a command after a shell separator (<c>uptime; reboot</c>), a command given by its path (<c>/sbin/reboot</c>) or through another command (<c>sudo -n reboot</c>; <c>systemctl reboot</c> is matched because the Linux list names it), the flags of a command in another order (<c>rm -fr /</c>), an
/// abbreviation (<c>wr er</c>) and a command that no entry names. The lists guard against a slip of the hand and are no barrier against a user who means to get round them.
/// </para>
/// </remarks>
internal static class DefaultLists
{
	/// <summary>Gets the list of every platform, in the order of the names, for the verb that adds the library lists.</summary>
	/// <value>One entry for each platform: the base device type and its list.</value>
	internal static IReadOnlyList<KeyValuePair<string, DangerousCommandList>> All { get; } =
	[
		Entry("arista_eos", unverified: true, "reload", "write erase", "erase startup-config"),
		Entry("cisco_asa", unverified: true, "reload", "write erase", "clear configure all", "format"),
		Entry("cisco_ios", unverified: true, "reload", "write erase", "erase startup-config", "erase nvram:", "erase flash:", "format", "delete /force"),
		Entry("cisco_nxos", unverified: true, "reload", "write erase", "format"),
		Entry("cisco_xr", unverified: true, "reload", "format"),
		Entry("fortinet", unverified: true, "execute reboot", "execute shutdown", "execute factoryreset", "execute formatlogdisk"),
		Entry("huawei", unverified: true, "reboot", "reset saved-configuration", "format", "delete /unreserved"),
		Entry("huawei_vrpv8", unverified: true, "reboot", "reset saved-configuration", "format", "delete /unreserved"),
		Entry("juniper_junos", unverified: true, "request system zeroize", "request system reboot", "request system halt", "request system power-off", "load factory-default"),
		Entry(
			"linux",
			unverified: false,
			"reboot",
			"poweroff",
			"halt",
			"shutdown",
			"init 0",
			"init 6",
			"rm -rf /",
			"rm -rf /*",
			"mkfs",
			"mkfs.ext4",
			"mkfs.xfs",
			"mkfs.btrfs",
			"mkfs.vfat",
			"systemctl reboot",
			"systemctl poweroff",
			"systemctl halt",
			"telinit 0",
			"telinit 6",
			"sudo reboot",
			"sudo poweroff",
			"sudo halt",
			"sudo shutdown",
			"sudo init 0",
			"sudo init 6",
			"sudo rm -rf /",
			"sudo rm -rf /*",
			"sudo mkfs",
			"sudo mkfs.ext4",
			"sudo mkfs.xfs",
			"sudo mkfs.btrfs",
			"sudo mkfs.vfat",
			"sudo systemctl reboot",
			"sudo systemctl poweroff",
			"sudo systemctl halt",
			"sudo telinit 0",
			"sudo telinit 6"),
		Entry("mikrotik_routeros", unverified: true, "/system reset-configuration", "system reset-configuration", "/system reboot", "system reboot", "/system shutdown", "system shutdown"),
		Entry("nokia_srl", unverified: false, "tools platform chassis reboot"),
		Entry("paloalto_panos", unverified: true, "request restart system", "request shutdown system", "request system private-data-reset"),
		Entry("vyos", unverified: false, "reboot", "poweroff", "delete system image"),
	];

	private static KeyValuePair<string, DangerousCommandList> Entry(string deviceType, bool unverified, params ReadOnlySpan<string> commands) =>
		new(deviceType, new DangerousCommandList { Commands = [.. commands], Unverified = unverified });
}
