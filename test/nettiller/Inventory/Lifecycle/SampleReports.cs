// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Reports for the writer tests, built by hand so that the writers are tested apart from the builder.
/// </summary>
internal static class SampleReports
{
	/// <summary>Gets a text of every section of <see cref="Full"/>, each found nowhere else, so that a writer that leaves a section out is noticed.</summary>
	public static IReadOnlyList<string> FullValues { get; } =
	[
		"2026-06-15", "inventory-main", "life-first", "life-second",
		"device-listed", "key-listed", "maker-listed", "model-listed", "part-listed", "Tromsø", "ref-listed",
		"2019-01-02", "2020-02-03", "2021-03-04", "2022-04-05", "Expired",
		"device-skipped", "key-skipped", "maker-skipped", "model-skipped", "site-skipped", "ref-skipped", "2027-01-06", "ExpiringSoon", "MissingAddress",
		"41", "42", "43", "44",
		"site-counted", "maker-counted", "model-counted", "47",
		"maker-conflict", "model-conflict", "EndOfSecurityUpdates", "2031-01-02", "2032-03-04",
		"row-source", "row-77", "InvalidField",
		"merge-name", "kept-source", "kept-host", "other-source", "other-host",
		"failed-source", "filter-source", "filter-name", "filter-value",
	];

	public static LifecycleReport Full() => new()
	{
		Date = new DateOnly(2026, 6, 15),
		WarningMonths = 9,
		InventorySource = "inventory-main",
		LifecycleSources = ["life-first", "life-second"],
		Devices =
		[
			new()
			{
				Name = "device-listed",
				DeviceKey = "key-listed",
				Manufacturer = "maker-listed",
				Model = "model-listed",
				PartNumber = "part-listed",
				Site = "Tromsø",
				Lifecycle = new()
				{
					Status = LifecycleStatus.Expired,
					EffectiveDate = new DateOnly(2021, 3, 4),
					EndOfSale = new DateOnly(2019, 1, 2),
					EndOfSoftwareMaintenance = new DateOnly(2020, 2, 3),
					EndOfSecurityUpdates = new DateOnly(2021, 3, 4),
					EndOfSupport = new DateOnly(2022, 4, 5),
					Source = "life-first",
					Reference = "ref-listed",
				},
			},
		],
		SkippedDevices =
		[
			new()
			{
				Device = new()
				{
					Source = "inventory-main",
					Name = "device-skipped",
					DeviceKey = "key-skipped",
					Reason = SkippedDeviceReason.MissingAddress,
					Attributes = new Dictionary<string, string>(StringComparer.Ordinal)
					{
						[DeviceInventoryAttributes.MANUFACTURER] = "maker-skipped",
						[DeviceInventoryAttributes.MODEL] = "model-skipped",
						[DeviceInventoryAttributes.SITE] = "site-skipped",
					},
				},
				Lifecycle = new() { Status = LifecycleStatus.ExpiringSoon, EffectiveDate = new DateOnly(2027, 1, 6), EndOfSupport = new DateOnly(2027, 1, 6), Source = "life-second", Reference = "ref-skipped" },
			},
		],
		Counts = new() { Expired = 41, ExpiringSoon = 42, Supported = 43, Unknown = 44 },
		ModelCounts = [new() { Site = "site-counted", Manufacturer = "maker-counted", Model = "model-counted", Counts = new() { Supported = 47 } }],
		DateConflicts =
		[
			new()
			{
				Manufacturer = "maker-conflict",
				Model = "model-conflict",
				Kind = LifecycleDateKind.EndOfSecurityUpdates,
				KeptSource = "life-first",
				KeptDate = new DateOnly(2031, 1, 2),
				OtherSource = "life-second",
				OtherDate = new DateOnly(2032, 3, 4),
			},
		],
		SkippedRows = [new() { Source = "row-source", Reference = "row-77", Reason = SkippedLifecycleRowReason.InvalidField }],
		MergeConflicts = [new("merge-name", "kept-source", "kept-host", "other-source", "other-host")],
		FailedSources = [new("failed-source")],
		ServerFilters = [new("filter-source", "filter-name", "filter-value")],
		IsStale = true,
	};

	public static LifecycleReport Empty() => new()
	{
		Date = new DateOnly(2026, 6, 15),
		WarningMonths = 12,
		InventorySource = "inventory-main",
		LifecycleSources = [],
		Devices = [],
		Counts = new(),
	};

	/// <summary>A report with the same untrusted text in the fields that come from a device, a server or a file.</summary>
	public static LifecycleReport WithText(string text)
	{
		LifecycleReport report = Full();
		LifecycleReportDevice device = report.Devices[0];
		LifecycleReportSkippedDevice skipped = report.SkippedDevices[0];
		return report with
		{
			Devices = [device with { Name = text, Manufacturer = text, Model = text, Site = text, Lifecycle = device.Lifecycle with { Reference = text } }],
			SkippedDevices = [skipped with { Device = skipped.Device with { Name = text } }],
			ModelCounts = [report.ModelCounts[0] with { Site = text }],
			DateConflicts = [report.DateConflicts[0] with { Model = text }],
			MergeConflicts = [report.MergeConflicts[0] with { KeptHost = text }],
			FailedSources = [new(text)],
			ServerFilters = [report.ServerFilters[0] with { Value = text }],
		};
	}
}
