// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The arguments of the <c>run</c> and <c>schema</c> commands as the command line gave them, before any of them is checked against
/// the file system. A template is named by <see cref="TemplatePath"/>, or by <see cref="CatalogDirectory"/>,
/// <see cref="Platform"/> and <see cref="Command"/> together.
/// </summary>
internal sealed record RunArguments
{
	/// <summary>
	/// Gets the path of the template file, or <see langword="null"/> when a catalog selects the templates.
	/// </summary>
	internal string? TemplatePath { get; init; }

	/// <summary>
	/// Gets the directory that holds the catalog and its templates, or <see langword="null"/> when a template file is named.
	/// </summary>
	internal string? CatalogDirectory { get; init; }

	/// <summary>
	/// Gets the platform that the catalog is asked for, or <see langword="null"/> without a catalog.
	/// </summary>
	internal string? Platform { get; init; }

	/// <summary>
	/// Gets the command that the catalog is asked for, or <see langword="null"/> without a catalog.
	/// </summary>
	internal string? Command { get; init; }

	/// <summary>
	/// Gets the input of <c>run</c>, a path or <c>-</c> for standard input; <see langword="null"/> for <c>schema</c>.
	/// </summary>
	internal string? InputPath { get; init; }

	/// <summary>
	/// Gets a value indicating whether the records are printed as CSV rather than JSON.
	/// </summary>
	internal bool Csv { get; init; }

	/// <summary>
	/// Gets a value indicating whether the counts of the run are printed.
	/// </summary>
	internal bool Statistics { get; init; }

	/// <summary>
	/// Gets a value indicating whether the trace of the run is printed; it holds text of the input.
	/// </summary>
	internal bool Trace { get; init; }

	/// <summary>
	/// Gets a value indicating whether a value that does not convert to its type fails the run.
	/// </summary>
	internal bool StrictTypes { get; init; }
}
