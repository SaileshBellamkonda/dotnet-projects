// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The platforms of the platform file given with <c>--platforms</c>, in the order of the file.
/// </summary>
internal sealed record PlatformList
{
	/// <summary>
	/// Gets the name of the platform file without its directory; the report and the change notice of the catalog name it.
	/// </summary>
	internal required string FileName { get; init; }

	/// <summary>
	/// Gets the platforms in the order of the file; the list holds at least one platform.
	/// </summary>
	internal required IReadOnlyList<PlatformEntry> Entries { get; init; }
}
