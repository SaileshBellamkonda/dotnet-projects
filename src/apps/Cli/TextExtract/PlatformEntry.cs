// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// One platform name of the platform file given with <c>--platforms</c>, with the line it stands on.
/// </summary>
internal sealed record PlatformEntry
{
	/// <summary>
	/// Gets the platform name: lower-case letters, digits and underscores.
	/// </summary>
	internal required string Name { get; init; }

	/// <summary>
	/// Gets a value indicating whether the name is followed by the marker <c>no-templates</c>, which declares that the
	/// collection has no template for the platform on purpose.
	/// </summary>
	internal bool NoTemplates { get; init; }

	/// <summary>
	/// Gets the 1-based line of the platform file the name stands on.
	/// </summary>
	internal required int LineNumber { get; init; }
}
