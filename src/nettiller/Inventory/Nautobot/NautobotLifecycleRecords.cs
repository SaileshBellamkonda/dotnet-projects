// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.NetTiller.Inventory.Lifecycle;

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// Reads the hardware notices of the Device Lifecycle app, which <see cref="InventoryHardwareNoticeMapper"/> turns into records.
/// </summary>
/// <remarks>A notice of an inventory item says nothing about a device type and is passed over.</remarks>
internal static class NautobotLifecycleRecords
{
	internal static LifecycleListing Map(string source, IReadOnlyList<JsonElement> items, IReadOnlyList<JsonElement> deviceTypes)
	{
		Dictionary<string, NautobotDeviceType> types = NautobotDeviceTypes.ById(deviceTypes);
		return InventoryHardwareNoticeMapper.Map(source, items.Select(item => Read(item, types)));
	}

	private static InventoryHardwareNotice Read(JsonElement item, Dictionary<string, NautobotDeviceType> types)
	{
		string? id = NautobotDevices.IdOf(item);
		return InventoryHardwareNotice.Read(item, NautobotJsonContext.Default.NautobotHardwareNotice, id, read => NoticeOf(read, id, types));
	}

	// A notice refers to its device type by id only, so the model comes from the device type listing.
	private static InventoryHardwareNotice NoticeOf(NautobotHardwareNotice read, string? id, Dictionary<string, NautobotDeviceType> types)
	{
		NautobotDeviceType? type = read.DeviceType?.Id is { } typeId ? types.GetValueOrDefault(typeId) : null;
		return new InventoryHardwareNotice
		{
			Id = id,
			IsOtherHardware = read is { DeviceType: null, InventoryItem: not null },
			HardwareModel = type is null ? null : new InventoryHardwareModel(type.Manufacturer?.Name, type.Model, type.PartNumber),
			EndOfSale = read.EndOfSale,
			EndOfSoftwareMaintenance = read.EndOfSwReleases,
			EndOfSecurityUpdates = read.EndOfSecurityPatches,
			EndOfSupport = read.EndOfSupport,
			Documentation = read.DocumentationUrl,
		};
	}
}
