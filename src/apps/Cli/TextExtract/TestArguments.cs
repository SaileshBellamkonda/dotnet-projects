// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The arguments of the <c>test</c> command as the command line gave them, before any of them is checked against the file system.
/// </summary>
internal sealed record TestArguments
{
	/// <summary>
	/// Gets the directory that holds the catalog and its templates.
	/// </summary>
	internal required string BundleDirectory { get; init; }

	/// <summary>
	/// Gets the directory that holds the fixtures.
	/// </summary>
	internal required string FixturesDirectory { get; init; }
}
