// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The arguments of the <c>suggest</c> command as the command line gave them, before any of them is checked against the file system.
/// </summary>
internal sealed record SuggestArguments
{
	/// <summary>
	/// Gets the sample files, in the order given; there is at least one.
	/// </summary>
	internal required IReadOnlyList<string> SamplePaths { get; init; }

	/// <summary>
	/// Gets a value indicating whether every column of the template is text.
	/// </summary>
	internal bool NoTypes { get; init; }

	/// <summary>
	/// Gets the file that the template is written to, or <see langword="null"/> when it is printed.
	/// </summary>
	internal string? OutputPath { get; init; }
}
