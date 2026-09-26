// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The outcome of matching the platforms of a platform file against the entries of a converted catalog: which entries stay
/// and which problems the platform file has.
/// </summary>
internal sealed record PlatformSelection
{
	/// <summary>
	/// Gets the entries whose platform pattern matches at least one listed platform, in catalog order.
	/// </summary>
	internal required IReadOnlyList<CatalogEntry> KeptEntries { get; init; }

	/// <summary>
	/// Gets the entries that stay out, in catalog order.
	/// </summary>
	internal required IReadOnlyList<CatalogEntry> DroppedEntries { get; init; }

	/// <summary>
	/// Gets the problems, in the order of the lines of the platform file; each platform has at most one.
	/// </summary>
	internal required IReadOnlyList<PlatformProblem> Problems { get; init; }
}
