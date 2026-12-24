// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Turns the notices of an inventory server into lifecycle records. Each notice is taken on its own: one that cannot be used is kept as a skipped row and never fails the listing.
/// </summary>
/// <remarks>
/// A record needs a manufacturer and a model, a text without control characters wherever there is one, and dates written as <c>yyyy-MM-dd</c>. A skipped row names the id of the notice, or
/// its place in the collection, and no field of it. Of two notices with one id only the first counts, because a collection that is read page by page can give one twice.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class InventoryHardwareNoticeMapper
{
	private const string DATE_FORMAT = "yyyy-MM-dd";

	/// <summary>Maps the notices of one server.</summary>
	/// <param name="source">The name of the source, which every record and skipped row carries.</param>
	/// <param name="notices">The notices, in the order of the collection.</param>
	/// <returns>The records and the skipped rows.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="notices"/> is <see langword="null"/>.</exception>
	public static LifecycleListing Map(string source, IEnumerable<InventoryHardwareNotice> notices)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(notices);

		List<DeviceLifecycleRecord> records = [];
		List<SkippedLifecycleRow> skipped = [];
		HashSet<string> ids = new(StringComparer.Ordinal);
		int place = 0;
		foreach (InventoryHardwareNotice notice in notices)
		{
			place++;
			if (notice.Id is { } id && !ids.Add(id))
			{
				continue;
			}

			SkippedLifecycleRowReason? reason = TryMap(source, notice, out DeviceLifecycleRecord? record);
			if (record is not null)
			{
				records.Add(record);
			}

			if (reason is { } why)
			{
				skipped.Add(new SkippedLifecycleRow { Source = source, Reference = notice.Id ?? string.Create(CultureInfo.InvariantCulture, $"item {place}"), Reason = why });
			}
		}

		return new LifecycleListing { Records = records, SkippedRows = skipped };
	}

	// A record, a reason it has none, or neither for a notice that is not about a device.
	private static SkippedLifecycleRowReason? TryMap(string source, InventoryHardwareNotice notice, out DeviceLifecycleRecord? record)
	{
		record = null;
		if (notice.IsUnreadable)
		{
			return SkippedLifecycleRowReason.Unreadable;
		}

		if (notice.IsOtherHardware)
		{
			return null;
		}

		if (notice.HardwareModel is not { } hardware)
		{
			return SkippedLifecycleRowReason.MissingModel;
		}

		if (string.IsNullOrWhiteSpace(hardware.Manufacturer))
		{
			return SkippedLifecycleRowReason.MissingManufacturer;
		}

		if (string.IsNullOrWhiteSpace(hardware.Model))
		{
			return SkippedLifecycleRowReason.MissingModel;
		}

		string? partNumber = NullWhenBlank(hardware.PartNumber);
		string? documentation = NullWhenBlank(notice.Documentation);
		if (!InventoryFieldRules.IsValidText(hardware.Manufacturer) || !InventoryFieldRules.IsValidText(hardware.Model)
			|| (partNumber is not null && !InventoryFieldRules.IsValidText(partNumber))
			|| (documentation is not null && !InventoryFieldRules.IsValidText(documentation))
			|| !TryReadDate(notice.EndOfSale, out DateOnly? endOfSale)
			|| !TryReadDate(notice.EndOfSoftwareMaintenance, out DateOnly? endOfSoftwareMaintenance)
			|| !TryReadDate(notice.EndOfSecurityUpdates, out DateOnly? endOfSecurityUpdates)
			|| !TryReadDate(notice.EndOfSupport, out DateOnly? endOfSupport))
		{
			return SkippedLifecycleRowReason.InvalidField;
		}

		record = new DeviceLifecycleRecord(hardware.Manufacturer, hardware.Model, partNumber, endOfSale, endOfSoftwareMaintenance, endOfSecurityUpdates, endOfSupport, source, documentation);
		return null;
	}

	private static string? NullWhenBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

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
