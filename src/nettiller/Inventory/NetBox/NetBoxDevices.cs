// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Text.Json;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// What an item of the device collection says of its device, in the shape that the mapper takes.
/// </summary>
internal static class NetBoxDevices
{
	// The device listing names no part number, so it comes from the device type.
	internal static InventoryDevice Read(JsonElement item, Dictionary<long, NetBoxDeviceType> types) =>
		InventoryDevice.Read(
			item,
			NetBoxJsonContext.Default.NetBoxDevice,
			NetBoxCollectionReader.IdOf(item)?.ToString(CultureInfo.InvariantCulture),
			device => device.Id > 0
				? new InventoryDevice
				{
					Id = device.Id.ToString(CultureInfo.InvariantCulture),
					Name = device.Name,
					Status = device.Status?.Value,
					Manufacturer = device.DeviceType?.Manufacturer?.Name,
					Model = device.DeviceType?.Model,
					PartNumber = device.DeviceType is { } named ? types.GetValueOrDefault(named.Id)?.PartNumber : null,
					SerialNumber = device.Serial,
					Platform = device.Platform?.Name,
					Role = device.Role?.Name,
					Site = device.Site?.Name,
					Tags = [.. (device.Tags ?? []).Select(static tag => tag?.Name)],
					PrimaryIPv4 = device.PrimaryIPv4?.Address,
					PrimaryIPv6 = device.PrimaryIPv6?.Address,
					CustomFields = device.CustomFields ?? ReadOnlyDictionary<string, JsonElement>.Empty,
				}
				: null);
}
