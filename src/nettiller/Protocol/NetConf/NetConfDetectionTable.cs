// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

using GoldBull.NetTiller.Core.Detection;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>The table that maps YANG modules to device types, and its lookup.</summary>
internal static class NetConfDetectionTable
{
	/// <summary>The type of a device that answers, and has no module of the table.</summary>
	internal const string FALLBACK = "endpoint_only";

	private const int MATCH_ACCURACY = 99;

	private const int FALLBACK_ACCURACY = 1;

	/// <summary>Gets the rows that the package ships. A row needs the modules of a real device as its evidence, and there is none yet.</summary>
	internal static IReadOnlyDictionary<string, string> Shipped { get; } = ReadOnlyDictionary<string, string>.Empty;

	/// <summary>Looks up the modules of a device in a table.</summary>
	/// <param name="modules">The names of the modules of the device, each once.</param>
	/// <param name="rows">Module names mapped to device types.</param>
	/// <returns>The types that match, the one with more modules first; the fallback when none does; an unknown result when the device named no module.</returns>
	internal static DeviceTypeDetectionResult Match(IReadOnlyCollection<string> modules, IDictionary<string, string> rows)
	{
		if (modules.Count == 0)
		{
			return new([], BestMatch: null, BestAccuracy: 0);
		}

		DeviceTypeMatch[] matches =
		[
			.. modules.Select(module => rows.TryGetValue(module, out string? deviceType) ? deviceType : null)
				.OfType<string>()
				.GroupBy(static deviceType => deviceType, StringComparer.Ordinal)
				.OrderByDescending(static group => group.Count())
				.ThenBy(static group => group.Key, StringComparer.Ordinal)
				.Select(static group => new DeviceTypeMatch(group.Key, MATCH_ACCURACY)),
		];

		return matches.Length > 0
			? new(matches, matches[0].DeviceType, MATCH_ACCURACY)
			: new([new(FALLBACK, FALLBACK_ACCURACY)], FALLBACK, FALLBACK_ACCURACY);
	}
}
