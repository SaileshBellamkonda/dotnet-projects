// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Gives each piece of hardware of one report its status from the sources in order of priority, and collects where the sources disagree on the way.
/// </summary>
internal sealed class LifecycleAssessor(IReadOnlyList<LifecycleRecordIndex> sources, DateOnly today, DateOnly windowEnd)
{
	private readonly List<LifecycleDateConflict> _conflicts = [];

	private readonly HashSet<(string, string, LifecycleDateKind, string, DateOnly, string, DateOnly)> _listed = [];

	/// <summary>Gets the disagreements of the sources about the hardware that was assessed, each once.</summary>
	public IReadOnlyList<LifecycleDateConflict> Conflicts => _conflicts;

	/// <summary>Assesses a device.</summary>
	/// <param name="attributes">The attributes of the device, which name its hardware.</param>
	/// <returns>The assessment.</returns>
	public LifecycleAssessment Assess(IReadOnlyDictionary<string, string> attributes)
	{
		string? partNumber = LifecycleRecordIndex.Key(attributes.GetValueOrDefault(DeviceInventoryAttributes.PART_NUMBER));
		string? manufacturer = LifecycleRecordIndex.Key(attributes.GetValueOrDefault(DeviceInventoryAttributes.MANUFACTURER));
		string? model = LifecycleRecordIndex.Key(attributes.GetValueOrDefault(DeviceInventoryAttributes.MODEL));

		LifecycleDates? merged = null;
		string[] statedBy = new string[LifecycleDates.Kinds.Length];
		foreach (LifecycleRecordIndex source in sources)
		{
			if (source.Find(partNumber, manufacturer, model) is not { } found)
			{
				continue;
			}

			merged ??= new LifecycleDates(found);
			Merge(merged, statedBy, source.Source, found);
		}

		return merged is null ? new LifecycleAssessment { Status = LifecycleStatus.Unknown } : Describe(merged);
	}

	// The first source that states a date of a kind keeps it; a later one that states another date is listed.
	private void Merge(LifecycleDates merged, string[] statedBy, string source, LifecycleDates found)
	{
		foreach (LifecycleDateKind kind in LifecycleDates.Kinds)
		{
			if (found[kind] is not { } date)
			{
				continue;
			}

			if (statedBy[(int)kind] is not { } keptSource)
			{
				merged.Fill(kind, found);
				statedBy[(int)kind] = source;
			}
			else if (merged[kind] is { } kept && kept != date)
			{
				AddConflict(merged.RecordOf(kind)!, kind, (keptSource, kept), (source, date));
			}
		}
	}

	private void AddConflict(DeviceLifecycleRecord record, LifecycleDateKind kind, (string Source, DateOnly Date) kept, (string Source, DateOnly Date) other)
	{
		string manufacturer = record.Manufacturer.Trim();
		string model = record.Model.Trim();
		if (_listed.Add((manufacturer.ToUpperInvariant(), model.ToUpperInvariant(), kind, kept.Source, kept.Date, other.Source, other.Date)))
		{
			_conflicts.Add(new LifecycleDateConflict
			{
				Manufacturer = manufacturer,
				Model = model,
				Kind = kind,
				KeptSource = kept.Source,
				KeptDate = kept.Date,
				OtherSource = other.Source,
				OtherDate = other.Date,
			});
		}
	}

	private LifecycleAssessment Describe(LifecycleDates dates)
	{
		DateOnly? security = dates[LifecycleDateKind.EndOfSecurityUpdates];
		DateOnly? support = dates[LifecycleDateKind.EndOfSupport];
		LifecycleDateKind decides = security is { } first && (support is not { } second || first <= second)
			? LifecycleDateKind.EndOfSecurityUpdates
			: LifecycleDateKind.EndOfSupport;
		DateOnly? effective = dates[decides];

		// Without a date that decides, the record that matched first says where to look.
		DeviceLifecycleRecord record = dates.RecordOf(decides) ?? dates.First;

		return new LifecycleAssessment
		{
			Status = effective switch
			{
				null => LifecycleStatus.Unknown,
				{ } last when last < today => LifecycleStatus.Expired,
				{ } last when last <= windowEnd => LifecycleStatus.ExpiringSoon,
				_ => LifecycleStatus.Supported,
			},
			EffectiveDate = effective,
			EndOfSale = dates[LifecycleDateKind.EndOfSale],
			EndOfSoftwareMaintenance = dates[LifecycleDateKind.EndOfSoftwareMaintenance],
			EndOfSecurityUpdates = security,
			EndOfSupport = support,
			Source = record.Source,
			Reference = record.Reference,
		};
	}
}
