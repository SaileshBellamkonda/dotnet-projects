// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// The options, devices and expected entries the Nautobot tests share.
/// </summary>
internal static class NautobotTestData
{
	public const string TOKEN = "0123456789abcdef-secret-token";

	public static NautobotInventoryOptions Options(Action<NautobotInventoryOptions>? configure = null)
	{
		NautobotInventoryOptions options = new() { BaseAddress = new Uri("https://nautobot.example.net/"), Token = TOKEN, AllowAnyHost = true };
		options.PlatformMap["Cisco IOS XE"] = "cisco_xe";
		configure?.Invoke(options);
		return options;
	}

	/// <summary>Gives the id of a device. The ids go down while the numbers go up, because nothing may depend on their order.</summary>
	public static string Id(int number) => string.Create(CultureInfo.InvariantCulture, $"{255 - number:x2}000000-0000-4000-8000-{number:000000000000}");

	/// <summary>Makes a platform of a device as Nautobot answers it at depth 1.</summary>
	public static string Platform(string name, string networkDriver = "", string? netmiko = null) =>
		"{ \"name\": " + Quoted(name) + ", \"network_driver\": " + Quoted(networkDriver) + ", \"network_driver_mappings\": "
		+ (netmiko is null ? "{}" : "{ \"netmiko\": " + Quoted(netmiko) + " }") + " }";

	/// <summary>Makes one device of a listing, as Nautobot 3.3 answers it at depth 1, with only what a test of a single case needs.</summary>
	public static string Device(
		int number,
		string? name,
		string? address = "192.0.2.50/24",
		string status = "Active",
		string location = "Oslo North",
		string? platform = null,
		string customFields = "{}") =>
		$$"""
		{
			"id": "{{Id(number)}}",
			"name": {{Quoted(name)}},
			"status": { "name": "{{status}}" },
			"device_type": { "id": "{{DEVICE_TYPE_ROUTER}}", "model": "ISR4331", "manufacturer": { "id": "{{MANUFACTURER_ID}}" } },
			"platform": {{platform ?? Platform("Cisco IOS XE")}},
			"location": { "name": {{Quoted(location)}} },
			"primary_ip4": {{(address is null ? "null" : "{ \"address\": \"" + address + "\" }")}},
			"primary_ip6": null,
			"serial": "",
			"tags": [],
			"custom_fields": {{customFields}}
		}
		""";

	/// <summary>The two devices of the recorded pages that are active and have a primary IPv4 address.</summary>
	public static IReadOnlyList<DeviceInventoryEntry> ListedEntries() =>
	[
		new()
		{
			Name = "edge-router-1",
			Host = "192.0.2.1",
			DeviceType = "cisco_xe",
			DeviceKey = "nautobot:nautobot:" + Id(1),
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
				[DeviceInventoryAttributes.STATUS] = "Active",
			},
		},
		new()
		{
			Name = "access-switch-1",
			Host = "192.0.2.2",
			DeviceType = "arista_eos",
			DeviceKey = "nautobot:nautobot:" + Id(2),
			Attributes = new Dictionary<string, string>(StringComparer.Ordinal)
			{
				[DeviceInventoryAttributes.MANUFACTURER] = "Arista",
				[DeviceInventoryAttributes.MODEL] = "DCS-7050SX3",
				[DeviceInventoryAttributes.PART_NUMBER] = "DCS-7050SX3-48YC8-F",
				[DeviceInventoryAttributes.PLATFORM] = "Arista EOS",
				[DeviceInventoryAttributes.ROLE] = "Access switch",
				[DeviceInventoryAttributes.SITE] = "Oslo North",
				[DeviceInventoryAttributes.STATUS] = "Active",
			},
		},
	];

	// The device type and the manufacturer of the router in the fixtures.
	private const string DEVICE_TYPE_ROUTER = "11000000-0000-4000-8000-000000000011";

	private const string MANUFACTURER_ID = "21000000-0000-4000-8000-000000000021";

	private static string Quoted(string? text) => text is null ? "null" : JsonValue.Create(text).ToJsonString();
}
