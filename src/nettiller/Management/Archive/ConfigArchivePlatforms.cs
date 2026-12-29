// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;

namespace GoldBull.NetTiller.Management.Archive;

// Which device types the archive can mask: those the built-in redaction rules cover, and those for which the host names patterns. A capture and an intended
// configuration are judged by the same answer.
internal sealed class ConfigArchivePlatforms
{
	// Each is a name or an alias of a driver, and the built-in redaction rules mask the secrets of its configuration.
	private static readonly FrozenSet<string> _covered = FrozenSet.Create(
		StringComparer.OrdinalIgnoreCase,
		"cisco_ios",
		"cisco_xe",
		"cisco_xr",
		"cisco_nxos",
		"cisco_asa",
		"arista_eos",
		"juniper",
		"juniper_junos",
		"paloalto_panos",
		"fortinet",
		"huawei",
		"huawei_vrp",
		"huawei_vrpv8",
		"vyos");

	// The patterns that the host named, by device type, without the blank ones: a blank pattern would match every line and protect nothing in particular.
	private readonly FrozenDictionary<string, string[]> _named;

	public ConfigArchivePlatforms(ConfigArchiveOptions options) =>
		_named = options.UncoveredPlatforms.ToFrozenDictionary(
			static platform => platform.Key,
			static platform => platform.Value.Where(static pattern => !string.IsNullOrWhiteSpace(pattern)).ToArray(),
			StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets the patterns that the host named for a device type; none when it named none.</summary>
	public string[] NamedPatterns(string deviceType) => _named.TryGetValue(deviceType, out string[]? patterns) ? patterns : [];

	/// <summary>Gets whether the secrets of a configuration of the device type can be masked.</summary>
	public bool CanMask(string deviceType) => _covered.Contains(deviceType) || NamedPatterns(deviceType).Length > 0;
}
