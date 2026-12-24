// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Counts the statuses of a report: of all devices, and of each model at each site.
/// </summary>
internal static class LifecycleTally
{
	/// <summary>Counts the devices of a report.</summary>
	/// <param name="devices">The listed devices.</param>
	/// <param name="skippedDevices">The skipped devices.</param>
	/// <returns>The counts of all devices, and those of each site and model in the order they are first seen.</returns>
	public static (LifecycleStatusCounts Counts, IReadOnlyList<LifecycleModelCount> ModelCounts) Count(
		IReadOnlyList<LifecycleReportDevice> devices,
		IReadOnlyList<LifecycleReportSkippedDevice> skippedDevices)
	{
		IEnumerable<(string? Site, string? Manufacturer, string? Model, LifecycleStatus Status)> all = devices
			.Select(static device => (device.Site, device.Manufacturer, device.Model, device.Lifecycle.Status))
			.Concat(skippedDevices.Select(static skipped => (
				skipped.Device.Attributes.GetValueOrDefault(DeviceInventoryAttributes.SITE),
				skipped.Device.Attributes.GetValueOrDefault(DeviceInventoryAttributes.MANUFACTURER),
				skipped.Device.Attributes.GetValueOrDefault(DeviceInventoryAttributes.MODEL),
				skipped.Lifecycle.Status)));

		LifecycleStatusCounts counts = new();
		List<LifecycleModelCount> modelCounts = [];
		Dictionary<(string?, string?, string?), int> positions = [];
		foreach ((string? site, string? manufacturer, string? model, LifecycleStatus status) in all)
		{
			counts = WithOneMore(counts, status);
			(string?, string?, string?) key = (LifecycleRecordIndex.Key(site), LifecycleRecordIndex.Key(manufacturer), LifecycleRecordIndex.Key(model));
			if (!positions.TryGetValue(key, out int position))
			{
				position = modelCounts.Count;
				positions.Add(key, position);
				modelCounts.Add(new LifecycleModelCount { Site = Shown(site), Manufacturer = Shown(manufacturer), Model = Shown(model), Counts = new() });
			}

			modelCounts[position] = modelCounts[position] with { Counts = WithOneMore(modelCounts[position].Counts, status) };
		}

		return (counts, modelCounts);
	}

	private static string? Shown(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

	private static LifecycleStatusCounts WithOneMore(LifecycleStatusCounts counts, LifecycleStatus status) => status switch
	{
		LifecycleStatus.Expired => counts with { Expired = counts.Expired + 1 },
		LifecycleStatus.ExpiringSoon => counts with { ExpiringSoon = counts.ExpiringSoon + 1 },
		LifecycleStatus.Supported => counts with { Supported = counts.Supported + 1 },
		_ => counts with { Unknown = counts.Unknown + 1 },
	};
}
