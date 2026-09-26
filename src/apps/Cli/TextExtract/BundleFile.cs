// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// A file of the bundle: its name in the output directory and the exact bytes to write.
/// </summary>
internal sealed record BundleFile
{
	/// <summary>
	/// Gets the name of the file in the output directory.
	/// </summary>
	internal required string Name { get; init; }

	/// <summary>
	/// Gets the bytes of the file, written as they are.
	/// </summary>
	internal required byte[] Content { get; init; }
}
