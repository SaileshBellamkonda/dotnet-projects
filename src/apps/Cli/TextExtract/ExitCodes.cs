// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The process exit codes of the converter application.
/// </summary>
internal static class ExitCodes
{
	/// <summary>
	/// The conversion found no error diagnostic and the bundle or the imported template was written, or the lint found no error and
	/// exceeds no ceiling.
	/// </summary>
	internal const int SUCCESS = 0;

	/// <summary>
	/// At least one file has an error diagnostic, the imported template has one, or the platform file names a platform that
	/// contradicts the index; the report was printed and nothing was written or deleted.
	/// </summary>
	internal const int CONVERSION_ERRORS = 1;

	/// <summary>
	/// At least one file could not be read or at least one template has an error diagnostic; the report was printed and the errors
	/// are on standard error. An error wins over an exceeded ceiling.
	/// </summary>
	internal const int LINT_ERRORS = 1;

	/// <summary>
	/// The command line, the source directory, the tag, the prefix, the platform file, a required file, the encoding of a file,
	/// the output directory, a path to lint or the input or output file of an import is not acceptable; one line was printed on
	/// standard error.
	/// </summary>
	internal const int USAGE_ERROR = 2;

	/// <summary>
	/// The lint found no error, but the warnings with the code of a <c>--max-warnings</c> option are more than its count; the
	/// report was printed and one line for each exceeded ceiling is on standard error.
	/// </summary>
	internal const int CEILING_EXCEEDED = 3;

	/// <summary>
	/// The run was interrupted (Ctrl+C) before the bundle was written, before an import printed its report or wrote the template,
	/// or before the lint report was printed; the conventional code of a process ended by the interrupt signal.
	/// </summary>
	internal const int CANCELLED = 130;
}
