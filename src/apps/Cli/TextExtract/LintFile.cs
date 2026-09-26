// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// One template file the <c>lint</c> command reads.
/// </summary>
internal sealed record LintFile
{
	/// <summary>
	/// Gets the path of the file as the report shows it and as the file is opened: the path of the command line for a file
	/// named there, and for a file found in a directory the path of the directory joined to the path of the file inside it.
	/// </summary>
	internal required string Path { get; init; }
}
