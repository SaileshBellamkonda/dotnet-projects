// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// A conversion error found when the platforms of the platform file are matched against the entries of the catalog.
/// </summary>
internal sealed record PlatformProblem
{
	/// <summary>
	/// Gets the 1-based line of the platform file the problem is about.
	/// </summary>
	internal required int LineNumber { get; init; }

	/// <summary>
	/// Gets the one-line description of the problem.
	/// </summary>
	internal required string Message { get; init; }
}
