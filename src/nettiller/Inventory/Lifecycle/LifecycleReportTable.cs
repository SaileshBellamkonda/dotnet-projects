// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

// One section of a report as columns and rows. The CSV and the Markdown writer render the same list, so neither can leave a section out.
internal sealed record LifecycleReportTable(string Title, string[] Columns, IEnumerable<string?[]> Rows)
{
	private static readonly string[] _dateColumns =
		["Status", "Effective date", "End of sale", "End of software maintenance", "End of security updates", "End of support", "Lifecycle source", "Reference"];

	private static readonly string[] _countColumns = ["Expired", "Expiring soon", "Supported", "Unknown", "Total"];

	public static IEnumerable<LifecycleReportTable> Of(LifecycleReport report) =>
	[
		new(
			"Report",
			["Date", "Warning months", "Inventory source", "Stale listing"],
			[[Text(report.Date), Text(report.WarningMonths), report.InventorySource, report.IsStale ? "yes" : "no"]]),
		new("Lifecycle sources", ["Source"], report.LifecycleSources.Select(static source => (string?[])[source])),
		new("Counts", _countColumns, [Counts(report.Counts)]),
		new(
			"Devices",
			["Name", "Device key", "Manufacturer", "Model", "Part number", "Site", .. _dateColumns],
			report.Devices.Select(static device => (string?[])
				[device.Name, device.DeviceKey, device.Manufacturer, device.Model, device.PartNumber, device.Site, .. Dates(device.Lifecycle)])),
		new(
			"Skipped devices",
			["Source", "Name", "Device key", "Reason", "Manufacturer", "Model", "Part number", "Site", .. _dateColumns],
			report.SkippedDevices.Select(static skipped => (string?[])
			[
				skipped.Device.Source,
				skipped.Device.Name,
				skipped.Device.DeviceKey,
				skipped.Device.Reason.ToString(),
				Attribute(skipped.Device, DeviceInventoryAttributes.MANUFACTURER),
				Attribute(skipped.Device, DeviceInventoryAttributes.MODEL),
				Attribute(skipped.Device, DeviceInventoryAttributes.PART_NUMBER),
				Attribute(skipped.Device, DeviceInventoryAttributes.SITE),
				.. Dates(skipped.Lifecycle),
			])),
		new(
			"By site and model",
			["Site", "Manufacturer", "Model", .. _countColumns],
			report.ModelCounts.Select(static count => (string?[])[count.Site, count.Manufacturer, count.Model, .. Counts(count.Counts)])),
		new(
			"Date conflicts",
			["Manufacturer", "Model", "Date", "Kept source", "Kept date", "Other source", "Other date"],
			report.DateConflicts.Select(static conflict => (string?[])
			[
				conflict.Manufacturer,
				conflict.Model,
				conflict.Kind.ToString(),
				conflict.KeptSource,
				Text(conflict.KeptDate),
				conflict.OtherSource,
				Text(conflict.OtherDate),
			])),
		new(
			"Skipped lifecycle rows",
			["Source", "Row", "Reason"],
			report.SkippedRows.Select(static row => (string?[])[row.Source, row.Reference, row.Reason.ToString()])),
		new(
			"Merge conflicts",
			["Name", "Kept source", "Kept host", "Other source", "Other host"],
			report.MergeConflicts.Select(static conflict => (string?[])
				[conflict.Name, conflict.KeptSource, conflict.KeptHost, conflict.OtherSource, conflict.OtherHost])),
		new("Failed sources", ["Source"], report.FailedSources.Select(static failed => (string?[])[failed.Source])),
		new("Server filters", ["Source", "Filter", "Value"], report.ServerFilters.Select(static filter => (string?[])[filter.Source, filter.Name, filter.Value])),
	];

	private static string?[] Counts(LifecycleStatusCounts counts) =>
		[Text(counts.Expired), Text(counts.ExpiringSoon), Text(counts.Supported), Text(counts.Unknown), Text(counts.Total)];

	private static string?[] Dates(LifecycleAssessment assessment) =>
	[
		assessment.Status.ToString(),
		Text(assessment.EffectiveDate),
		Text(assessment.EndOfSale),
		Text(assessment.EndOfSoftwareMaintenance),
		Text(assessment.EndOfSecurityUpdates),
		Text(assessment.EndOfSupport),
		assessment.Source,
		assessment.Reference,
	];

	private static string? Attribute(SkippedDevice device, string name) => device.Attributes.TryGetValue(name, out string? value) ? value : null;

	private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

	private static string? Text(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
