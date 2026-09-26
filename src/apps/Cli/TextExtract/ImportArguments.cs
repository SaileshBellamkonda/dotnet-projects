// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The arguments of the <c>import</c> command as the command line gave them, before either of them is checked against the
/// file system.
/// </summary>
internal sealed record ImportArguments
{
	/// <summary>
	/// Gets the path of the legacy template file to convert, verbatim.
	/// </summary>
	internal required string InputFile { get; init; }

	/// <summary>
	/// Gets the path of the file the converted template is written to, verbatim; the file must not exist yet.
	/// </summary>
	internal required string OutputFile { get; init; }
}
