// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The outcome of converting a whole collection in memory: the report and the files of the bundle.
/// </summary>
internal sealed record BundleBuild
{
	/// <summary>
	/// Gets the report of the run.
	/// </summary>
	internal required ConversionReport Report { get; init; }

	/// <summary>
	/// Gets the files of the bundle, in the order they are written. The list is complete only when the report holds no
	/// error.
	/// </summary>
	internal required IReadOnlyList<BundleFile> Files { get; init; }
}
