// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Collects the rows of one reading of a lifecycle file: it turns a usable row into a record, keeps every other row as a skipped one and holds the file to its limits.
/// </summary>
/// <param name="source">The name of the source.</param>
/// <param name="options">The limits of the file.</param>
internal sealed class LifecycleFileRows(string source, DeviceLifecycleFileOptions options)
{
	private const string DATE_FORMAT = "yyyy-MM-dd";

	private readonly List<DeviceLifecycleRecord> _records = [];

	private readonly List<SkippedLifecycleRow> _skippedRows = [];

	private int Count => _records.Count + _skippedRows.Count;

	/// <summary>Refuses a file with more rows than the limit.</summary>
	/// <param name="rows">The number of rows the file is known to hold.</param>
	/// <exception cref="InvalidDataException"><paramref name="rows"/> is over the limit.</exception>
	internal void RequireAtMost(int rows)
	{
		if (rows > options.MaxRows)
		{
			throw new InvalidDataException(FileDeviceLifecycleSource.TOO_MANY_ROWS_MESSAGE);
		}
	}

	/// <summary>Refuses a file in which one more row follows those already collected and passes the limit.</summary>
	/// <exception cref="InvalidDataException">The next row is over the limit.</exception>
	internal void RequireRoomForOneMore() => RequireAtMost(Count + 1);

	/// <summary>Refuses a file with a field over the length limit.</summary>
	/// <param name="length">The length of the field.</param>
	/// <exception cref="InvalidDataException"><paramref name="length"/> is over the limit.</exception>
	internal void RequireShortEnough(int length)
	{
		if (length > options.MaxFieldChars)
		{
			throw new InvalidDataException(FileDeviceLifecycleSource.FIELD_TOO_LONG_MESSAGE);
		}
	}

	/// <summary>Keeps a row that was not turned into a record.</summary>
	/// <param name="reason">Why it was not.</param>
	internal void Skip(SkippedLifecycleRowReason reason) =>
		_skippedRows.Add(new SkippedLifecycleRow { Source = source, Reference = (Count + 1).ToString(CultureInfo.InvariantCulture), Reason = reason });

	/// <summary>Adds a row, as a record when its values can be used and as a skipped row when not.</summary>
	/// <param name="row">The row.</param>
	internal void Add(LifecycleFileRow row)
	{
		if (string.IsNullOrWhiteSpace(row.Manufacturer))
		{
			Skip(SkippedLifecycleRowReason.MissingManufacturer);
		}
		else if (string.IsNullOrWhiteSpace(row.Model))
		{
			Skip(SkippedLifecycleRowReason.MissingModel);
		}
		else if (HasRefusedCharacter(row.Manufacturer) || HasRefusedCharacter(row.Model) || HasRefusedCharacter(row.PartNumber) || HasRefusedCharacter(row.Reference)
			|| !TryReadDate(row.EndOfSale, out DateOnly? endOfSale)
			|| !TryReadDate(row.EndOfSoftwareMaintenance, out DateOnly? endOfSoftwareMaintenance)
			|| !TryReadDate(row.EndOfSecurityUpdates, out DateOnly? endOfSecurityUpdates)
			|| !TryReadDate(row.EndOfSupport, out DateOnly? endOfSupport))
		{
			Skip(SkippedLifecycleRowReason.InvalidField);
		}
		else
		{
			_records.Add(new DeviceLifecycleRecord(
				row.Manufacturer,
				row.Model,
				NullWhenBlank(row.PartNumber),
				endOfSale,
				endOfSoftwareMaintenance,
				endOfSecurityUpdates,
				endOfSupport,
				source,
				NullWhenBlank(row.Reference)));
		}
	}

	/// <summary>Gets what was collected.</summary>
	/// <returns>The records and the skipped rows, each in file order.</returns>
	internal LifecycleListing ToListing() => new() { Records = _records, SkippedRows = _skippedRows };

	// The length of a value is the matter of the limit of the file; the characters are refused as InventoryFieldRules refuses them.
	private static bool HasRefusedCharacter(string? value) => value is not null && value.Any(static character => char.IsControl(character) || character is '\u2028' or '\u2029');

	private static string? NullWhenBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

	/// <summary>Reads a date in the one form that is accepted: a form read leniently could move a date by months.</summary>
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
