// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The arguments of the <c>lint</c> command as the command line gave them, before any of them is checked against the file
/// system.
/// </summary>
internal sealed record LintArguments
{
	/// <summary>
	/// Gets the paths of the template files and directories, verbatim and in the order given; there is at least one unless a catalog
	/// directory is given.
	/// </summary>
	internal required IReadOnlyList<string> Paths { get; init; }

	/// <summary>
	/// Gets the directory named by <c>--catalog</c>, or <see langword="null"/> when no catalog is checked.
	/// </summary>
	internal string? CatalogDirectory { get; init; }

	/// <summary>
	/// Gets the ceilings given with <c>--max-warnings</c>, in the order given; each diagnostic code occurs at most once.
	/// </summary>
	internal IReadOnlyList<LintCeiling> Ceilings { get; init; } = [];
}
