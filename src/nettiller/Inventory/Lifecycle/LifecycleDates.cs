// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// The dates that records state for one piece of hardware, each with the record it comes from.
/// </summary>
internal sealed class LifecycleDates
{
	private static readonly Func<DeviceLifecycleRecord, DateOnly?>[] _dateOf =
	[
		static record => record.EndOfSale,
		static record => record.EndOfSoftwareMaintenance,
		static record => record.EndOfSecurityUpdates,
		static record => record.EndOfSupport,
	];

	// Indexed by LifecycleDateKind.
	private readonly DeviceLifecycleRecord?[] _records = new DeviceLifecycleRecord?[_dateOf.Length];

	/// <summary>Initializes a new instance of the <see cref="LifecycleDates"/> class from the first record of a piece of hardware.</summary>
	/// <param name="first">The record.</param>
	public LifecycleDates(DeviceLifecycleRecord first)
	{
		First = first;
		Add(first);
	}

	/// <summary>Initializes a new instance of the <see cref="LifecycleDates"/> class as a copy.</summary>
	/// <param name="other">The dates to copy.</param>
	public LifecycleDates(LifecycleDates other)
	{
		First = other.First;
		other._records.CopyTo(_records, 0);
	}

	/// <summary>Gets the kinds of date there are.</summary>
	public static ReadOnlySpan<LifecycleDateKind> Kinds =>
	[
		LifecycleDateKind.EndOfSale,
		LifecycleDateKind.EndOfSoftwareMaintenance,
		LifecycleDateKind.EndOfSecurityUpdates,
		LifecycleDateKind.EndOfSupport,
	];

	/// <summary>Gets the first record that was added.</summary>
	public DeviceLifecycleRecord First { get; }

	/// <summary>Gets the date of a kind.</summary>
	/// <param name="kind">The kind.</param>
	/// <returns>The date, or <see langword="null"/> when no record states one.</returns>
	public DateOnly? this[LifecycleDateKind kind] => RecordOf(kind) is { } record ? _dateOf[(int)kind](record) : null;

	/// <summary>Gets the record a date comes from.</summary>
	/// <param name="kind">The kind.</param>
	/// <returns>The record, or <see langword="null"/> when no record states the date.</returns>
	public DeviceLifecycleRecord? RecordOf(LifecycleDateKind kind) => _records[(int)kind];

	/// <summary>Adds a row of the same source: of two dates of one kind the earlier one counts.</summary>
	/// <param name="record">The record.</param>
	public void Add(DeviceLifecycleRecord record)
	{
		foreach (LifecycleDateKind kind in Kinds)
		{
			if (_dateOf[(int)kind](record) is { } date && (this[kind] is not { } kept || date < kept))
			{
				_records[(int)kind] = record;
			}
		}
	}

	/// <summary>Takes a date from a later source when there is none of its kind yet.</summary>
	/// <param name="kind">The kind.</param>
	/// <param name="later">The dates of the later source.</param>
	public void Fill(LifecycleDateKind kind, LifecycleDates later) => _records[(int)kind] ??= later.RecordOf(kind);
}
