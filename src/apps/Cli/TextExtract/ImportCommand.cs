// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Apps.Cli.TextExtract.Import;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The <c>import</c> command: converts one legacy template file that is not part of an upstream collection into one
/// TextExtract template file.
/// </summary>
/// <remarks>
/// <para>
/// Unlike <c>convert</c>, which converts a vendored copy of a published collection and puts the change notice of that
/// collection at the top of every file, this command adds no notice and names no project and no licence. The comments of the
/// legacy file are kept, so whatever licence or copyright statement the file carries stays in the converted text, and the
/// duties that come with that licence stay with the user.
/// </para>
/// <para>
/// A run goes through fixed stages and writes only in the last one. The usage checks come first, in this order: the command
/// line, the input file (it is not a directory, it exists, can be read and is valid UTF-8) and the output file (it does not exist
/// yet). Then the template is converted in memory, and cancellation is observed once, so that an interrupted run ends as such
/// whatever the conversion found. When the conversion has an error diagnostic, the report is printed and nothing is written
/// (exit code 1). Otherwise the output file is created and the report is printed (exit code 0).
/// An output file that cannot be written, for example because its directory does not exist, is a usage error (exit code 2), and a
/// file that was created but could not be written whole is deleted again. An existing file is never overwritten, not even one
/// that appears while the command runs.
/// </para>
/// <para>
/// The report has the form of the report of <c>convert</c>: a line for each diagnostic, after the name of the file it refers
/// to, and the summary line. The positions of the importer's own diagnostics refer to the legacy file; those of the
/// verification of the converted text refer to the output file.
/// </para>
/// </remarks>
internal static class ImportCommand
{
	private const string IMPORTER_CODE_PREFIX = "TX3";

	/// <summary>
	/// Runs the command.
	/// </summary>
	/// <param name="args">The arguments of the process, the command first; the caller has already checked that the command is <see cref="ImportArgumentsParser.COMMAND"/>.</param>
	/// <param name="standardOutput">The stream that receives the report.</param>
	/// <param name="standardError">The stream that receives the one line of a usage error.</param>
	/// <param name="cancellationToken">The token that cancels the run; it is observed once, after the conversion and before anything is printed or written.</param>
	/// <returns>The exit code; see <see cref="ExitCodes"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="args"/>, <paramref name="standardOutput"/> or <paramref name="standardError"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled by the time the conversion has run; nothing is printed or written then.</exception>
	internal static int Run(
		IReadOnlyList<string> args,
		Stream standardOutput,
		Stream standardError,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(args);
		ArgumentNullException.ThrowIfNull(standardOutput);
		ArgumentNullException.ThrowIfNull(standardError);

		// (1) the command line
		if (!ImportArgumentsParser.TryParse(args, out ImportArguments? arguments, out string? error))
		{
			return ConverterApplication.UsageFailure(standardError, error);
		}

		// (2) the input file
		if (Directory.Exists(arguments.InputFile))
		{
			return ConverterApplication.UsageFailure(standardError, "the input file '" + arguments.InputFile + "' is a directory");
		}

		if (!File.Exists(arguments.InputFile))
		{
			return ConverterApplication.UsageFailure(standardError, "the input file '" + arguments.InputFile + "' does not exist");
		}

		if (!SourceFileReader.TryReadText(arguments.InputFile, arguments.InputFile, out string? legacy, out error))
		{
			return ConverterApplication.UsageFailure(standardError, error);
		}

		// (3) the output file does not exist yet
		if (File.Exists(arguments.OutputFile) || Directory.Exists(arguments.OutputFile))
		{
			return ConverterApplication.UsageFailure(standardError, "the output file '" + arguments.OutputFile + "' already exists");
		}

		// Without a notice the importer examines neither the source path nor the release tag.
		ImportOptions options = new() { SourcePath = string.Empty, UpstreamTag = string.Empty, IncludeNotice = false };
		ImportResult result = LegacyTemplateImporter.Convert(legacy, options);
		ConversionReport report = Report(arguments, result, legacy.Length > options.Limits.MaxTemplateChars);

		// The only point at which an interrupt stops the run: nothing is printed or written yet, whatever the conversion found.
		cancellationToken.ThrowIfCancellationRequested();

		if (!result.Succeeded)
		{
			ConverterApplication.WriteText(standardOutput, report.Render());
			return ExitCodes.CONVERSION_ERRORS;
		}

		byte[] content = TextEncodings.Encode(result.Text);
		if (!TryWriteNewFile(arguments.OutputFile, stream => stream.Write(content), out error))
		{
			return ConverterApplication.UsageFailure(standardError, error);
		}

		ConverterApplication.WriteText(standardOutput, report.Render());
		return ExitCodes.SUCCESS;
	}

	// The diagnostics of the conversion under the name of the file each one refers to.
	private static ConversionReport Report(ImportArguments arguments, ImportResult result, bool legacyTextTooLong)
	{
		ConversionReport report = new();
		string legacyName = Path.GetFileName(arguments.InputFile);
		string outputName = Path.GetFileName(arguments.OutputFile);

		foreach (Diagnostic diagnostic in result.Diagnostics)
		{
			bool refersToLegacy = diagnostic.Code.StartsWith(IMPORTER_CODE_PREFIX, StringComparison.Ordinal)
				|| (legacyTextTooLong && string.Equals(diagnostic.Code, DiagnosticCodes.TX0001, StringComparison.Ordinal));

			report.AddDiagnostic(refersToLegacy ? legacyName : outputName, diagnostic);
		}

		if (result.Succeeded)
		{
			report.AddConvertedTemplate();
		}

		return report;
	}

	/// <summary>
	/// Creates a file and fills it; fails when the file exists already, so that nothing is ever overwritten.
	/// </summary>
	/// <param name="path">The path of the file to create.</param>
	/// <param name="write">Writes the content of the file to the stream it is given.</param>
	/// <param name="error">A one-line reason when the file was not written; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the file was created and written whole.</returns>
	/// <remarks>
	/// A file that this call created and could not write whole is deleted, so that a failed run leaves no part of a template
	/// behind. A file that existed before is left as it is. When the part cannot be deleted either, the reason for the failed
	/// write is still the one reported.
	/// </remarks>
	internal static bool TryWriteNewFile(string path, Action<Stream> write, [NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(write);

		bool created = false;
		try
		{
			using FileStream stream = new(path, FileMode.CreateNew, FileAccess.Write);
			created = true;
			write(stream);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
		{
			if (created)
			{
				DeletePartialFile(path);
			}

			error = "cannot write '" + path + "': " + ex.Message;
			return false;
		}

		error = null;
		return true;
	}

	private static void DeletePartialFile(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (IOException)
		{
			// The failed write is what the caller reports; a part that cannot be deleted adds nothing to it.
		}
		catch (UnauthorizedAccessException)
		{
			// As above.
		}
	}
}
