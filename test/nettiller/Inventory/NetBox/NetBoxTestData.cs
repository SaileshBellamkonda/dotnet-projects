// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// The options, devices and expected entries the NetBox tests share.
/// </summary>
internal static class NetBoxTestData
{
	public const string TOKEN = "nbt_testkey.secret-token";

	public static NetBoxInventoryOptions Options(Action<NetBoxInventoryOptions>? configure = null)
	{
		NetBoxInventoryOptions options = new() { BaseAddress = new Uri("https://netbox.example.net/"), Token = TOKEN, AllowAnyHost = true };
		options.PlatformMap["Cisco IOS XE"] = "cisco_xe";
		configure?.Invoke(options);
		return options;
	}

	/// <summary>Makes one device of a listing, as NetBox 4.7 answers it, with only what a test of a single case needs.</summary>
	public static string Device(
		int id,
		string? name,
		string? address = "192.0.2.50/24",
		string status = "active",
		string site = "Oslo North",
		string platform = "Cisco IOS XE",
		string customFields = "{}") =>
		$$"""
		{
			"id": {{id}},
			"name": {{Quoted(name)}},
			"status": { "value": "{{status}}", "label": "shown" },
			"device_type": { "id": 11, "manufacturer": { "name": "Cisco" }, "model": "ISR4331" },
			"platform": { "name": {{Quoted(platform)}} },
			"site": { "name": {{Quoted(site)}} },
			"primary_ip4": {{(address is null ? "null" : "{ \"address\": \"" + address + "\" }")}},
			"primary_ip6": null,
			"serial": "",
			"tags": [],
			"custom_fields": {{customFields}}
		}
		""";

	/// <summary>The two devices of the cursor pages that are active and have a primary IPv4 address.</summary>
	public static IReadOnlyList<DeviceInventoryEntry> ListedEntries() =>
	[
		new()
		{
			Name = "edge-router-1",
			Host = "192.0.2.1",
			DeviceType = "cisco_xe",
			DeviceKey = "netbox:netbox:1",
			Attributes = new Dictionary<string, string>(StringComparer.Ordinal)
			{
				[DeviceInventoryAttributes.MANUFACTURER] = "Cisco",
				[DeviceInventoryAttributes.MODEL] = "ISR4331",
				[DeviceInventoryAttributes.PART_NUMBER] = "ISR4331/K9",
				[DeviceInventoryAttributes.SERIAL_NUMBER] = "SN-0001",
				[DeviceInventoryAttributes.PLATFORM] = "Cisco IOS XE",
				[DeviceInventoryAttributes.ROLE] = "Edge router",
				[DeviceInventoryAttributes.SITE] = "Oslo North",
				[DeviceInventoryAttributes.TAGS] = "core,wan",
				[DeviceInventoryAttributes.STATUS] = "active",
			},
		},
		new()
		{
			Name = "access-switch-1",
			Host = "192.0.2.2",
			DeviceKey = "netbox:netbox:2",
			Attributes = new Dictionary<string, string>(StringComparer.Ordinal)
			{
				[DeviceInventoryAttributes.MANUFACTURER] = "Arista",
				[DeviceInventoryAttributes.MODEL] = "DCS-7050SX3",
				[DeviceInventoryAttributes.PART_NUMBER] = "DCS-7050SX3-48YC8-F",
				[DeviceInventoryAttributes.PLATFORM] = "Arista EOS",
				[DeviceInventoryAttributes.ROLE] = "Access switch",
				[DeviceInventoryAttributes.SITE] = "Oslo North",
				[DeviceInventoryAttributes.STATUS] = "active",
			},
		},
	];

	private static string Quoted(string? text) => text is null ? "null" : JsonValue.Create(text).ToJsonString();
}
