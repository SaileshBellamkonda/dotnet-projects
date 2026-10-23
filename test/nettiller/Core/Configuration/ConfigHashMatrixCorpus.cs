// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// The configuration texts and the device types of the configuration hash matrix (<see cref="ConfigHashMatrixTests"/>).
/// </summary>
/// <remarks>
/// <para>
/// Every text is written for this repository in the shapes the devices print. The texts of one platform family hold the volatile lines of that family (one line of each built-in pattern) between stable lines, so the
/// hash of a text under a device type shows which family the device type resolved to. <see cref="SENTINEL"/> holds the volatile lines of every family at once, so one hash tells every family apart.
/// </para>
/// <para>
/// Changing a text, or the order of <see cref="Samples"/>, changes every pinned hash of <see cref="ConfigHashMatrixData"/>: do it only together with a deliberate regeneration of the data.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static class ConfigHashMatrixCorpus
{
	/// <summary>The name of the text that holds the volatile lines of every family.</summary>
	internal const string SENTINEL = "sentinel";

	/// <summary>The name that stands for the device type <see langword="null"/> in the pinned data.</summary>
	internal const string NULL_DEVICE_TYPE = "<null>";

	private static readonly string[] _iosLines =
	[
		"Building configuration...",
		"Current configuration : 19796 bytes",
		"Using 12345 out of 262136 bytes",
		"! Last configuration change at 00:00:00 UTC Tue Jan  1 2030 by backupsvc",
		"! No configuration change since last restart",
		"! NVRAM config last updated at 00:00:00 UTC Tue Jan  1 2030 by backupsvc",
		"ntp clock-period 17179869",
	];

	private static readonly string[] _iosXrLines =
	[
		"Building configuration...",
		"Mon Jan  1 00:00:00.000 UTC",
		"!! Last configuration change at 00:00:00 UTC Tue Jan 01 2030 by backupsvc",
	];

	private static readonly string[] _nxOsLines =
	[
		"!Command: show running-config",
		"!Time: Tue Jan  1 00:00:00 2030",
		"!Running configuration last done at: Tue Jan  1 00:00:00 2030",
		"!Startup config saved at: Tue Jan  1 00:00:00 2030",
	];

	private static readonly string[] _eosLines =
	[
		"! Time: Tue Jan  1 00:00:00 2030",
		"! Command: show running-config",
		"! Startup-config last modified at  Tue Jan  1 00:00:00 2030 by backupsvc",
	];

	private static readonly string[] _junosLines =
	[
		"## Last commit: 2030-01-01 00:00:00 UTC by backupsvc",
		"## last changed: 2030-01-01 00:00:00 UTC",
	];

	private static readonly string[] _fortiOsLines =
	[
		"#config-version=FGT00X-7.0.0-FW-build0000-300101:opmode=1:vdom=0:user=backupsvc",
		"#conf_file_ver=100000000000001",
	];

	private static readonly string[] _vrpLines =
	[
		"!Last configuration was updated at 2030-01-01 00:00:00+00:00",
		"!Last configuration was saved at 2030-01-01 00:00:00+00:00",
		"2030-01-01 00:00:00.123+00:00",
		"2030-01-01 00:00:00",
	];

	private static readonly string[] _asaLines =
	[
		": Saved",
		": Written by backupsvc at 00:00:00.000 UTC Tue Jan  1 2030",
		"Cryptochecksum:0123456789abcdef0123456789abcdef",
	];

	private static readonly string[] _routerOsLines =
	[
		"# jan/01/2030 00:00:00 by RouterOS 6.49",
		"# 2026-10-31 06:25:31 by RouterOS 7.23.8",
	];

	private static readonly string[] _commonLines =
	[
		"# uptime 12 days",
		"! System uptime is 3 weeks, 1 day",
		"; system uptime 5",
	];

	/// <summary>Gets the texts, in the order of the pinned hashes of every row.</summary>
	/// <value>Thirteen texts.</value>
	internal static IReadOnlyList<(string Name, string Text)> Samples { get; } =
	[
		("ios", Wrap(_iosLines)),
		("iosxr", Wrap(_iosXrLines)),
		("nxos", Wrap(_nxOsLines)),
		("eos", Wrap(_eosLines)),
		("junos", Wrap(_junosLines)),
		("fortios", Wrap(_fortiOsLines)),
		("vrp", Wrap(_vrpLines)),
		("asa", Wrap(_asaLines)),
		("routeros", Wrap(_routerOsLines)),
		("common", Wrap(_commonLines)),
		(SENTINEL, Wrap([.. _iosLines, .. _iosXrLines, .. _nxOsLines, .. _eosLines, .. _junosLines, .. _fortiOsLines, .. _vrpLines, .. _asaLines, .. _routerOsLines, .. _commonLines])),
		("layout", "\r\n\r\nhostname r1  \r\ninterface Gi0/1\t\r\n description uplink \r\n\r\n\r\nntp server 10.0.0.1\rend  \r\n\r\n\r\n"),
		("empty", string.Empty),
	];

	/// <summary>Gets the names of the texts, in the order of the pinned hashes of every row.</summary>
	/// <value>Thirteen names; <see cref="SENTINEL"/> is one of them.</value>
	internal static IReadOnlyList<string> Names { get; } = [.. Samples.Select(static sample => sample.Name)];

	/// <summary>Converts the name used in the pinned data to the device type the library is asked for.</summary>
	/// <param name="name">A key of the pinned data.</param>
	/// <returns><see langword="null"/> for <see cref="NULL_DEVICE_TYPE"/>, otherwise <paramref name="name"/> itself.</returns>
	internal static string? DeviceTypeOf(string name) => name == NULL_DEVICE_TYPE ? null : name;

	private static string Wrap(string[] volatileLines) =>
		string.Join("\n", ["version 17.6", "hostname edge-r1", .. volatileLines, "interface GigabitEthernet0/1", " description uplink", " ip address 10.0.0.1 255.255.255.0", "!", "end"]);
}
