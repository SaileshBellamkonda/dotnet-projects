// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.Ui;

// The colours of the series, as names of custom properties that the stylesheet maps to the theme. A status takes its status
// colour. Any other series takes a lane and keeps it while it is shown; beyond the last lane series are summed as "Other".
internal sealed class ChartColours
{
	public const string OTHER_NAME = "Other";

	private const string OTHER = "var(--color-dash-other)";

	private readonly Dictionary<string, int> _lanes = new(StringComparer.Ordinal);

	public static string? OfStatus(string name)
	{
		string? status = name.ToUpperInvariant() switch
		{
			"COMPLETED" or "SUCCEEDED" => "success",
			"FAILED" => "failed",
			"TERMINATED" or "CANCELED" or "CANCELLED" or "SUSPENDED" or "TIMEDOUT" => "warning",
			"RUNNING" => "running",
			"PENDING" => "pending",
			_ => null,
		};

		return status is null ? null : $"var(--color-dash-status-{status})";
	}

	public (IReadOnlyList<ChartSeries> Series, IReadOnlyList<string> Colours) Assign(IReadOnlyList<ChartSeries> series)
	{
		HashSet<string> shown = [.. series.Select(static entry => entry.Name)];
		List<ChartSeries> drawn = [];
		List<string> colours = [];
		List<ChartSeries> rest = [];

		foreach (ChartSeries entry in series)
		{
			if (OfStatus(entry.Name) is { } status)
			{
				drawn.Add(entry);
				colours.Add(status);
			}
			else if (LaneOf(entry.Name, shown) is { } lane)
			{
				drawn.Add(entry);
				colours.Add($"var(--color-dash-lane-{lane})");
			}
			else
			{
				rest.Add(entry);
			}
		}

		if (rest.Count > 0)
		{
			double?[] sums = [.. Enumerable.Range(0, rest[0].Values.Count).Select(index => rest.Any(entry => entry.Values[index] is not null) ? rest.Sum(entry => entry.Values[index] ?? 0) : (double?)null)];
			drawn.Add(new ChartSeries(OTHER_NAME, sums));
			colours.Add(OTHER);
		}

		return (drawn, colours);
	}

	private int? LaneOf(string name, HashSet<string> shown)
	{
		if (_lanes.TryGetValue(name, out int known))
		{
			return known;
		}

		for (int lane = 0; lane < GoldBull.Ui.UiChartLanes.Count; lane++)
		{
			string? holder = _lanes.FirstOrDefault(entry => entry.Value == lane).Key;

			// A lane is free when nothing holds it, or what held it is no longer shown.
			if (holder is null || !shown.Contains(holder))
			{
				if (holder is not null)
				{
					_lanes.Remove(holder);
				}

				_lanes[name] = lane;
				return lane;
			}
		}

		return null;
	}
}
