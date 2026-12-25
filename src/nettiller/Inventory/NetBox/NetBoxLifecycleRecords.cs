// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.NetTiller.Inventory.Lifecycle;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// Reads the items of the plugin's collection into notices, which <see cref="InventoryHardwareNoticeMapper"/> turns into records.
/// </summary>
/// <remarks>A record of a module type says nothing about a device and is passed over.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static class NetBoxLifecycleRecords
{
	private const string DEVICE_TYPE = "dcim.devicetype";

	private const string MODULE_TYPE = "dcim.moduletype";

	internal static LifecycleListing Map(string source, IReadOnlyList<JsonElement> items, IReadOnlyList<JsonElement> deviceTypes)
	{
		Dictionary<long, NetBoxDeviceType> types = NetBoxDeviceTypes.ById(deviceTypes);
		return InventoryHardwareNoticeMapper.Map(source, items.Select(item => Read(item, types)));
	}

	private static InventoryHardwareNotice Read(JsonElement item, Dictionary<long, NetBoxDeviceType> types)
	{
		string? id = NetBoxCollectionReader.IdOf(item)?.ToString(CultureInfo.InvariantCulture);
		return InventoryHardwareNotice.Read(item, NetBoxJsonContext.Default.NetBoxHardwareLifecycle, id, read => NoticeOf(read, id, types));
	}

	private static InventoryHardwareNotice NoticeOf(NetBoxHardwareLifecycle read, string? id, Dictionary<long, NetBoxDeviceType> types)
	{
		NetBoxDeviceType? type = read.AssignedObjectType == DEVICE_TYPE && read.AssignedObjectId is { } typeId ? types.GetValueOrDefault(typeId) : null;
		return new InventoryHardwareNotice
		{
			Id = id,
			IsOtherHardware = read.AssignedObjectType == MODULE_TYPE,
			HardwareModel = type is null ? null : new InventoryHardwareModel(type.Manufacturer?.Name, type.Model, type.PartNumber),
			EndOfSale = read.EndOfSale,
			EndOfSoftwareMaintenance = read.EndOfMaintenance,
			EndOfSecurityUpdates = read.EndOfSecurity,
			EndOfSupport = read.EndOfSupport,
			Documentation = read.Documentation,
		};
	}
}
