// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Builds a <see cref="LifecycleReport"/> from an inventory and the lifecycle sources.
/// </summary>
/// <remarks>
/// <para>
/// A source is asked about a device by part number, else by manufacturer and model, ignoring case and the space around a text. A row of a model that names another part says nothing about a device
/// whose part number no row has. Of two rows of one piece of hardware in one source the earlier date counts. Across sources each date comes from the earliest source that states it, and a later source that states
/// another date is listed as a conflict.
/// </para>
/// <para>
/// The details of a source are used when it has them: an <see cref="IDetailedDeviceInventorySource"/> also gives its skipped devices and an <see cref="IDetailedDeviceLifecycleSource"/> its skipped rows.
/// A source that fails fails the report: a report that silently left out a source would call hardware unknown or supported without saying why.
/// </para>
/// </remarks>
public sealed class LifecycleReportBuilder
{
	private readonly TimeProvider _timeProvider;

	/// <summary>Initializes a new instance of the <see cref="LifecycleReportBuilder"/> class.</summary>
	/// <param name="timeProvider">The clock that gives the date of a report; the system clock when <see langword="null"/>.</param>
	public LifecycleReportBuilder(TimeProvider? timeProvider = null) => _timeProvider = timeProvider ?? TimeProvider.System;

	/// <summary>Builds a report for the current UTC date.</summary>
	/// <param name="inventory">The inventory to classify.</param>
	/// <param name="lifecycleSources">The sources of the dates, in order of priority.</param>
	/// <param name="options">The warning window.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the report.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="lifecycleSources"/> holds a <see langword="null"/> source.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The warning window is negative.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	public async Task<LifecycleReport> BuildAsync(
		IDeviceInventorySource inventory,
		IEnumerable<IDeviceLifecycleSource> lifecycleSources,
		LifecycleReportOptions options,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(inventory);
		ArgumentNullException.ThrowIfNull(lifecycleSources);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentOutOfRangeException.ThrowIfNegative(options.WarningMonths, nameof(options));
		IDeviceLifecycleSource[] sources = [.. lifecycleSources];
		if (Array.Exists(sources, static source => source is null))
		{
			throw new ArgumentException("A lifecycle source is null.", nameof(lifecycleSources));
		}

		cancellationToken.ThrowIfCancellationRequested();

		DateOnly today = DateOnly.FromDateTime(_timeProvider.GetUtcNow().UtcDateTime);
		InventoryListing listing = await inventory.ReadListingAsync(cancellationToken).ConfigureAwait(false);
		List<LifecycleRecordIndex> indexes = new(sources.Length);
		List<SkippedLifecycleRow> skippedRows = [];
		foreach (IDeviceLifecycleSource source in sources)
		{
			LifecycleListing dates = await ReadAsync(source, cancellationToken).ConfigureAwait(false);
			indexes.Add(new LifecycleRecordIndex(source.Name, dates.Records));
			skippedRows.AddRange(dates.SkippedRows);
		}

		// A window that reaches past the calendar is cut to whole years, so it ends on the month and day of today in the last year there is.
		DateOnly windowEnd = today.AddMonths(Math.Min(options.WarningMonths, 12 * (DateOnly.MaxValue.Year - today.Year)));
		LifecycleAssessor assessor = new(indexes, today, windowEnd);
		List<LifecycleReportDevice> devices = [.. listing.Entries.Select(entry => Classify(entry, assessor))];
		List<LifecycleReportSkippedDevice> skippedDevices =
			[.. listing.SkippedDevices.Select(device => new LifecycleReportSkippedDevice { Device = device, Lifecycle = assessor.Assess(device.Attributes) })];
		(LifecycleStatusCounts counts, IReadOnlyList<LifecycleModelCount> modelCounts) = LifecycleTally.Count(devices, skippedDevices);
		cancellationToken.ThrowIfCancellationRequested();

		return new LifecycleReport
		{
			Date = today,
			WarningMonths = options.WarningMonths,
			InventorySource = inventory.Name,
			LifecycleSources = [.. sources.Select(static source => source.Name)],
			Devices = devices,
			SkippedDevices = skippedDevices,
			Counts = counts,
			ModelCounts = modelCounts,
			DateConflicts = assessor.Conflicts,
			SkippedRows = skippedRows,
			MergeConflicts = listing.MergeConflicts,
			FailedSources = listing.FailedSources,
			ServerFilters = listing.ServerFilters,
			IsStale = listing.IsStale,
		};
	}

	private static async Task<LifecycleListing> ReadAsync(IDeviceLifecycleSource source, CancellationToken cancellationToken)
	{
		if (source is IDetailedDeviceLifecycleSource detailed)
		{
			return await detailed.ListDetailedAsync(cancellationToken).ConfigureAwait(false);
		}

		List<DeviceLifecycleRecord> records = [];
		await foreach (DeviceLifecycleRecord record in source.ListAsync(cancellationToken).ConfigureAwait(false))
		{
			records.Add(record);
		}

		return new LifecycleListing { Records = records };
	}

	private static LifecycleReportDevice Classify(DeviceInventoryEntry entry, LifecycleAssessor assessor) => new()
	{
		Name = entry.Name,
		DeviceKey = entry.DeviceKey,
		Manufacturer = entry.Attributes.GetValueOrDefault(DeviceInventoryAttributes.MANUFACTURER),
		Model = entry.Attributes.GetValueOrDefault(DeviceInventoryAttributes.MODEL),
		PartNumber = entry.Attributes.GetValueOrDefault(DeviceInventoryAttributes.PART_NUMBER),
		Site = entry.Attributes.GetValueOrDefault(DeviceInventoryAttributes.SITE),
		Lifecycle = assessor.Assess(entry.Attributes),
	};
}
