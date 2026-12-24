// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>How a platform writes the text of a banner.</summary>
internal enum ConfigBannerStyle
{
	/// <summary>No delimited banner text, or a platform whose banners are not known.</summary>
	None,

	/// <summary><c>banner motd ^C</c>, then the text up to the same delimiter.</summary>
	Delimited,

	/// <summary><c>banner motd</c>, then the text up to a line that says <c>EOF</c>.</summary>
	EndWord,

	/// <summary><c>header login information "</c>, then the text up to the same delimiter.</summary>
	Header,

	/// <summary>A quoted value that may run over several lines.</summary>
	Quoted,
}

/// <summary>
/// The platforms the evaluator can read: those for which the built-in redaction rules mask a configuration, so that both the masks and the layout of the text
/// are known.
/// </summary>
/// <remarks>The list is the one by which the archive decides what it can mask, without the platforms a host names patterns for.</remarks>
internal static class ConfigPlatforms
{
	private static readonly FrozenDictionary<string, ConfigBannerStyle> _known = new Dictionary<string, ConfigBannerStyle>(StringComparer.OrdinalIgnoreCase)
	{
		["cisco_ios"] = ConfigBannerStyle.Delimited,
		["cisco_xe"] = ConfigBannerStyle.Delimited,
		["cisco_xr"] = ConfigBannerStyle.Delimited,
		["cisco_nxos"] = ConfigBannerStyle.Delimited,
		["cisco_asa"] = ConfigBannerStyle.None,
		["arista_eos"] = ConfigBannerStyle.EndWord,
		["juniper"] = ConfigBannerStyle.Quoted,
		["juniper_junos"] = ConfigBannerStyle.Quoted,
		["paloalto_panos"] = ConfigBannerStyle.Quoted,
		["fortinet"] = ConfigBannerStyle.Quoted,
		["huawei"] = ConfigBannerStyle.Header,
		["huawei_vrp"] = ConfigBannerStyle.Header,
		["huawei_vrpv8"] = ConfigBannerStyle.Header,
		["vyos"] = ConfigBannerStyle.Quoted,
	}.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

	/// <summary>Tests whether the evaluator can read the configuration of a device type.</summary>
	/// <param name="deviceType">The device type.</param>
	/// <returns><see langword="true"/> for a covered platform.</returns>
	internal static bool IsKnown(string deviceType) => _known.ContainsKey(deviceType);

	/// <summary>Tests whether a device type writes its configuration as Junos does.</summary>
	/// <param name="deviceType">The device type, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> for Junos.</returns>
	internal static bool IsJunos(string? deviceType) =>
		string.Equals(deviceType, "juniper", StringComparison.OrdinalIgnoreCase) || string.Equals(deviceType, "juniper_junos", StringComparison.OrdinalIgnoreCase);

	/// <summary>Gets how a device type writes banners.</summary>
	/// <param name="deviceType">The device type, or <see langword="null"/>.</param>
	/// <returns>The style; <see cref="ConfigBannerStyle.None"/> for a type that is not known.</returns>
	internal static ConfigBannerStyle BannerStyleOf(string? deviceType) =>
		deviceType is not null && _known.TryGetValue(deviceType, out ConfigBannerStyle style) ? style : ConfigBannerStyle.None;
}
