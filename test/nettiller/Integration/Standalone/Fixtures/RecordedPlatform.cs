// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>One command of the recorded scenario of a platform, and the template that parses its output.</summary>
/// <param name="Command">The text of the command.</param>
/// <param name="Template">The name of the template that parses the output, or <see langword="null"/> for a command whose output is kept as text only.</param>
internal sealed record RecordedCommand(string Command, string? Template = null);

/// <summary>
/// A platform whose live session is recorded as a fixture and replayed by the hermetic tier: the device type, the commands of its scenario (read-only commands whose output holds no state of the host that the scrub rules cannot take out), and the secrets of its lab login.
/// </summary>
/// <param name="Name">The name of the platform, which names its fixture files.</param>
/// <param name="DeviceType">The NetTiller device type of the platform.</param>
/// <param name="Commands">The commands of the scenario, in the order they are run on one session.</param>
/// <param name="HostNameCommand">The command whose output is the name the host prints in its prompt, or <see langword="null"/> when the name is fixed by the lab; the recorder replaces that name with <see cref="FixtureScrubber.HOST_PLACEHOLDER"/>.</param>
/// <param name="KnownSecrets">The passwords of the lab login that are constants of the live classes: the scan of the fixtures looks for them (the other logins are random for each run and are masked by the recorder as it writes).</param>
/// <param name="Committed">Whether the fixture of the platform is committed: a platform that is marked committed and has no fixture file fails the tests, one that is not marked skips them with the reason.</param>
internal sealed record RecordedPlatform(string Name, string DeviceType, IReadOnlyList<RecordedCommand> Commands, string? HostNameCommand = null, IReadOnlyList<string>? KnownSecrets = null, bool Committed = false)
{
	/// <summary>Gets the passwords of the lab login that the scan looks for.</summary>
	public IReadOnlyList<string> Secrets => KnownSecrets ?? [];
}

/// <summary>The platforms whose live sessions are recorded: the Linux host, FRRouting, Nokia SR Linux, VyOS and MikroTik RouterOS.</summary>
internal static class RecordedPlatforms
{
	/// <summary>Gets the Linux host: the user id and the kernel name, an echo, and the loopback interface parsed by the Linux template.</summary>
	public static RecordedPlatform Linux { get; } = new(
		"linux",
		"linux",
		[
			new("hostname"),
			new("uname"),
			new("echo live-tier"),
			new("ip address show lo", "linux_ip_address_show"),
		],
		HostNameCommand: "hostname",
		Committed: true);

	/// <summary>Gets FRRouting: the running configuration and the forwarding state of the node.</summary>
	public static RecordedPlatform Frr { get; } = new(
		"frr",
		"frr",
		[
			new("show running-config"),
			new("show ip forwarding"),
		],
		Committed: true);

	/// <summary>Gets Nokia SR Linux: the host name of the state, and the logging section of the running configuration (a long reply that holds no key material and no address).</summary>
	public static RecordedPlatform NokiaSrl { get; } = new(
		"nokia-srl",
		"nokia_srl",
		[
			new("info from state / system name"),
			new("info from running / system logging"),
		],
		KnownSecrets: [SrlRouterLab.PASSWORD],
		Committed: true);

	/// <summary>Gets VyOS: the host name, and the offload and syslog lines of the configuration as commands. The whole configuration is not shown: it holds the key and the certificates of the HTTPS service and the addresses of the lab.</summary>
	public static RecordedPlatform Vyos { get; } = new(
		"vyos",
		"vyos",
		[
			new("show host name"),
			new("show configuration commands | match offload"),
			new("show configuration commands | match syslog"),
		],
		KnownSecrets: [VyosRouterLab.PASSWORD],
		Committed: true);

	/// <summary>Gets MikroTik RouterOS: the identity parsed by its template, and the licence (which prints the system id).</summary>
	public static RecordedPlatform MikroTik { get; } = new(
		"mikrotik",
		MikroTikRouterLab.DEVICE_TYPE,
		[
			new("/system identity print", "mikrotik_routeros_system_identity_print"),
			new("/system license print"),
		],
		Committed: true);

	/// <summary>Gets every recorded platform, in the order of this class.</summary>
	public static IReadOnlyList<RecordedPlatform> All { get; } = [Linux, Frr, NokiaSrl, Vyos, MikroTik];

	/// <summary>Finds a platform by its name.</summary>
	/// <param name="name">The name.</param>
	/// <returns>The platform.</returns>
	/// <exception cref="ArgumentException">No platform has the name.</exception>
	public static RecordedPlatform Named(string name) =>
		All.FirstOrDefault(platform => string.Equals(platform.Name, name, StringComparison.Ordinal)) ?? throw new ArgumentException("No recorded platform has the name " + name + ".", nameof(name));
}
