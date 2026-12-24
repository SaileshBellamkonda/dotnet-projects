// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Text.Json;

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// What an item of the device collection says of its device, in the shape that the mapper takes.
/// </summary>
internal static class NautobotDevices
{
	// The id in the one form that goes into a key, or null for an item whose id is none of Nautobot.
	internal static string? IdOf(JsonElement item) =>
		item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out JsonElement member) && member.ValueKind == JsonValueKind.String && member.TryGetGuid(out Guid id)
			? id.ToString("D")
			: null;

	// The device listing names the manufacturer by id only, so it comes from the device type.
	internal static InventoryDevice Read(JsonElement item, Dictionary<string, NautobotDeviceType> types, string? credentialDomainField)
	{
		string? id = IdOf(item);
		return InventoryDevice.Read(
			item,
			NautobotJsonContext.Default.NautobotDevice,
			id,
			device => id is null ? null : DeviceOf(device, id, types, credentialDomainField));
	}

	private static InventoryDevice DeviceOf(NautobotDevice device, string id, Dictionary<string, NautobotDeviceType> types, string? credentialDomainField)
	{
		NautobotDeviceType? listed = device.DeviceType?.Id is { } type ? types.GetValueOrDefault(type) : null;
		return new InventoryDevice
		{
			Id = id,
			Name = device.Name,
			// Without the name of the status nobody can tell whether the status filter lets the device through.
			IsUnreadable = string.IsNullOrEmpty(device.Status?.Name) || IsHidden(device, credentialDomainField),
			Status = device.Status?.Name,
			Manufacturer = listed?.Manufacturer?.Name,
			Model = device.DeviceType?.Model ?? listed?.Model,
			PartNumber = device.DeviceType?.PartNumber ?? listed?.PartNumber,
			SerialNumber = device.Serial,
			Platform = device.Platform?.Name,
			DefaultDeviceType = DriverOf(device.Platform),
			Role = device.Role?.Name,
			Site = device.Location?.Name,
			Tags = [.. (device.Tags ?? []).Select(static tag => tag?.Name)],
			PrimaryIPv4 = device.PrimaryIPv4?.Address,
			PrimaryIPv6 = device.PrimaryIPv6?.Address,
			CustomFields = device.CustomFields ?? ReadOnlyDictionary<string, JsonElement>.Empty,
		};
	}

	// A token that may not view a nested object gets it without its name. Where the name picks the credentials, their default must not be taken instead.
	private static bool IsHidden(NautobotDevice device, string? credentialDomainField) => credentialDomainField switch
	{
		"role" => device.Role is { Name: null or "" },
		"location" => device.Location is { Name: null or "" },
		"tag" => device.Tags?.Any(static tag => tag is { Name: null or "" }) == true,
		_ => false,
	};

	// The driver for Netmiko, which the server derives, or else the network driver as it stands.
	private static string? DriverOf(NautobotPlatform? platform) =>
		platform?.NetworkDriverMappings is { } mappings && mappings.TryGetValue("netmiko", out JsonElement netmiko)
		&& InventoryCustomValue.Read(netmiko) is [{ } driver] && !string.IsNullOrWhiteSpace(driver)
			? driver
			: platform?.NetworkDriver;
}
