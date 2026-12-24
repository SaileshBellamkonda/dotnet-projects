// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.NetTiller.Inventory.Lifecycle;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// Turns the items of the plugin's collection into lifecycle records. Each item is read on its own: one that cannot be used is kept as a skipped row and never fails the listing.
/// </summary>
/// <remarks>A record of a module type says nothing about a device and is passed over. A skipped row names the id of the record and no field of it.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static class NetBoxLifecycleRecords
{
	private const string DEVICE_TYPE = "dcim.devicetype";

	private const string MODULE_TYPE = "dcim.moduletype";

	private const string DATE_FORMAT = "yyyy-MM-dd";

	internal static LifecycleListing Map(string source, IReadOnlyList<JsonElement> items, IReadOnlyList<JsonElement> deviceTypes)
	{
		Dictionary<long, NetBoxDeviceType> types = NetBoxDeviceTypes.ById(deviceTypes);
		List<DeviceLifecycleRecord> records = [];
		List<SkippedLifecycleRow> skipped = [];
		HashSet<long> ids = [];
		for (int index = 0; index < items.Count; index++)
		{
			long? id = NetBoxCollectionReader.IdOf(items[index]);

			// Offset paging can give one record twice.
			if (id is { } known && !ids.Add(known))
			{
				continue;
			}

			SkippedLifecycleRowReason? reason = TryMap(source, items[index], types, out DeviceLifecycleRecord? record);
			if (record is not null)
			{
				records.Add(record);
			}

			if (reason is { } why)
			{
				skipped.Add(new SkippedLifecycleRow
				{
					Source = source,
					Reference = id?.ToString(CultureInfo.InvariantCulture) ?? string.Create(CultureInfo.InvariantCulture, $"item {index + 1}"),
					Reason = why,
				});
			}
		}

		return new LifecycleListing { Records = records, SkippedRows = skipped };
	}

	private static NetBoxHardwareLifecycle? Read(JsonElement item)
	{
		try
		{
			return item.Deserialize(NetBoxJsonContext.Default.NetBoxHardwareLifecycle);
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			return null;
		}
	}

	// A record, a reason it has none, or neither for a record that is not about a device.
	private static SkippedLifecycleRowReason? TryMap(string source, JsonElement item, Dictionary<long, NetBoxDeviceType> types, out DeviceLifecycleRecord? record)
	{
		record = null;
		if (Read(item) is not { } read)
		{
			return SkippedLifecycleRowReason.Unreadable;
		}

		if (read.AssignedObjectType == MODULE_TYPE)
		{
			return null;
		}

		if (read.AssignedObjectType != DEVICE_TYPE || read.AssignedObjectId is not { } typeId || !types.TryGetValue(typeId, out NetBoxDeviceType? type))
		{
			return SkippedLifecycleRowReason.MissingModel;
		}

		if (string.IsNullOrWhiteSpace(type.Manufacturer?.Name))
		{
			return SkippedLifecycleRowReason.MissingManufacturer;
		}

		if (string.IsNullOrWhiteSpace(type.Model))
		{
			return SkippedLifecycleRowReason.MissingModel;
		}

		string? partNumber = string.IsNullOrWhiteSpace(type.PartNumber) ? null : type.PartNumber;
		string? documentation = string.IsNullOrWhiteSpace(read.Documentation) ? null : read.Documentation;
		if (!InventoryFieldRules.IsValidText(type.Manufacturer.Name) || !InventoryFieldRules.IsValidText(type.Model)
			|| (partNumber is not null && !InventoryFieldRules.IsValidText(partNumber))
			|| (documentation is not null && !InventoryFieldRules.IsValidText(documentation))
			|| !TryReadDate(read.EndOfSale, out DateOnly? endOfSale)
			|| !TryReadDate(read.EndOfMaintenance, out DateOnly? endOfMaintenance)
			|| !TryReadDate(read.EndOfSecurity, out DateOnly? endOfSecurity)
			|| !TryReadDate(read.EndOfSupport, out DateOnly? endOfSupport))
		{
			return SkippedLifecycleRowReason.InvalidField;
		}

		record = new DeviceLifecycleRecord(type.Manufacturer.Name, type.Model, partNumber, endOfSale, endOfMaintenance, endOfSecurity, endOfSupport, source, documentation);
		return null;
	}

	// One form only: a form read leniently could move a date by months.
	private static bool TryReadDate(string? value, out DateOnly? date)
	{
		date = null;
		if (string.IsNullOrEmpty(value))
		{
			return true;
		}

		if (!DateOnly.TryParseExact(value, DATE_FORMAT, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly parsed))
		{
			return false;
		}

		date = parsed;
		return true;
	}
}
