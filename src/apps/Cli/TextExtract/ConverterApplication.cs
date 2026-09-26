// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.LanguageServer;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The converter application: its <c>convert</c> command applies the importer to a whole collection of legacy template files and
/// writes the bundle, its <c>lint</c> command lints template files and, with <c>--catalog</c>, checks the catalog of a directory,
/// its <c>import</c> command converts one legacy template file of the user without a third-party notice, its <c>run</c> command runs
/// templates over an input, its <c>schema</c> command prints the schema of a record, its <c>test</c> command runs fixtures against
/// the templates of a directory, its <c>suggest</c> command suggests a template from samples and its <c>lsp</c> command serves the
/// diagnostics of templates and catalogs to an editor.
/// </summary>
/// <remarks>
/// <para>
/// The first argument is the command word, which is read here, before the parser of a command sees the rest. A missing or unknown
/// command word is a usage error whose one line gives the synopsis of every command and a hint that a published template collection
/// is converted with <c>convert</c>, which keeps its licence notice.
/// </para>
/// <para>
/// A <c>convert</c> run goes through fixed stages and touches nothing on disk before the last one. The usage checks come first, in a fixed
/// order: the command line, the source directory, the tag, the prefix, the platform file (when <c>--platforms</c> is given),
/// the <c>index</c> and <c>LICENSE</c> files, the UTF-8 validity of every file read, and the output directory. Then every
/// file is converted in memory. When any file has an error diagnostic, or the platform file has a problem, the report is
/// printed and nothing is written or deleted (exit code 1). Otherwise the bundle is written and the report is printed
/// (exit code 0).
/// </para>
/// <para>
/// Cancellation is observed while the files are read and converted and once more before the bundle is written; the write
/// itself is not interrupted, so an interrupt does not leave a bundle half written. The new files are written under temporary names first and the earlier bundle is
/// replaced only after all of them are on disk, so a write that fails (a full disk, say) leaves the earlier bundle as it was.
/// </para>
/// <para>
/// A <c>lint</c> run checks its command line and its paths (usage errors, exit code 2), then reads and lints every template and
/// prints the report once, at the end. Cancellation is observed before each template and while a template is linted; a cancelled
/// run prints no report. The exit code is 1 for an error, 3 for an exceeded ceiling and 0 otherwise. After the errors and the
/// exceeded ceilings, standard error holds one note for each ceiling whose code the run reported but never as a warning, which
/// does not change the exit code.
/// </para>
/// <para>
/// An <c>import</c> run is described by <see cref="ImportCommand"/>, a <c>run</c> by <see cref="RunCommand"/>, a <c>schema</c> run by
/// <see cref="SchemaCommand"/>, a <c>test</c> run by <see cref="TestCommand"/>, a <c>suggest</c> run by <see cref="SuggestCommand"/>,
/// an <c>lsp</c> session by <see cref="LspServer"/> and the catalog checks of <c>lint</c> by <see cref="CatalogLint"/>.
/// </para>
/// </remarks>
internal static class ConverterApplication
{
	private const string USAGE = ConvertArgumentsParser.SYNOPSIS + " | " + LintArgumentsParser.SYNOPSIS + " | " + ImportArgumentsParser.SYNOPSIS
		+ " | " + RunArgumentsParser.SYNOPSIS + " | " + RunArgumentsParser.SCHEMA_SYNOPSIS + " | " + TestArgumentsParser.SYNOPSIS + " | " + SuggestArgumentsParser.SYNOPSIS
		+ " | " + LspServer.SYNOPSIS + " (a published template collection is converted with 'convert', which keeps its licence notice)";

	/// <summary>
	/// Runs the converter.
	/// </summary>
	/// <param name="args">The arguments of the process, the command first.</param>
	/// <param name="standardOutput">The stream that receives the report, the records, the schema or the messages of the language server.</param>
	/// <param name="standardError">The stream that receives the one line of a usage error, or the errors, the exceeded ceilings and the notes of a lint run, or the diagnostics of a run or a schema.</param>
	/// <param name="cancellationToken">The token that cancels the run.</param>
	/// <returns>The exit code; see <see cref="ExitCodes"/>.</returns>
	/// <remarks>
	/// Text goes to the streams as UTF-8 without a byte-order mark and with line feeds, whatever the platform and the console
	/// say; nothing is written to a console writer.
	/// </remarks>
	internal static int Run(
		IReadOnlyList<string> args,
		Stream standardOutput,
		Stream standardError,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(args);
		ArgumentNullException.ThrowIfNull(standardOutput);
		ArgumentNullException.ThrowIfNull(standardError);

		try
		{
			return Execute(args, standardOutput, standardError, cancellationToken);
		}
		catch (OperationCanceledException)
		{
			WriteText(standardError, "error: cancelled\n");
			return ExitCodes.CANCELLED;
		}
	}

	private static int Execute(IReadOnlyList<string> args, Stream standardOutput, Stream standardError, CancellationToken cancellationToken)
	{
		if (args.Count == 0)
		{
			return UsageFailure(standardError, "missing command; usage: " + USAGE);
		}

		if (string.Equals(args[0], ConvertArgumentsParser.COMMAND, StringComparison.Ordinal))
		{
			return ExecuteConvert(args, standardOutput, standardError, cancellationToken);
		}

		if (string.Equals(args[0], LintArgumentsParser.COMMAND, StringComparison.Ordinal))
		{
			return ExecuteLint(args, standardOutput, standardError, cancellationToken);
		}

		if (string.Equals(args[0], ImportArgumentsParser.COMMAND, StringComparison.Ordinal))
		{
			return ImportCommand.Run(args, standardOutput, standardError, cancellationToken);
		}

		if (string.Equals(args[0], RunArgumentsParser.COMMAND, StringComparison.Ordinal))
		{
			return RunCommand.Run(args, Console.OpenStandardInput, standardOutput, standardError, cancellationToken);
		}

		if (string.Equals(args[0], RunArgumentsParser.SCHEMA_COMMAND, StringComparison.Ordinal))
		{
			return SchemaCommand.Run(args, standardOutput, standardError, cancellationToken);
		}

		if (string.Equals(args[0], TestArgumentsParser.COMMAND, StringComparison.Ordinal))
		{
			return TestCommand.Run(args, standardOutput, standardError, cancellationToken);
		}

		if (string.Equals(args[0], SuggestArgumentsParser.COMMAND, StringComparison.Ordinal))
		{
			return SuggestCommand.Run(args, standardOutput, standardError, cancellationToken);
		}

		if (string.Equals(args[0], LspServer.COMMAND, StringComparison.Ordinal))
		{
			return ExecuteLanguageServer(args, standardOutput, standardError, cancellationToken);
		}

		return UsageFailure(standardError, "unknown command '" + args[0] + "'; usage: " + USAGE);
	}

	// The server reads the real standard input: the streams of the command line carry the output and the errors only. Editors
	// name the transport when they start a server; standard input and output is the only one, so naming it changes nothing.
	private static int ExecuteLanguageServer(IReadOnlyList<string> args, Stream standardOutput, Stream standardError, CancellationToken cancellationToken)
	{
		int accepted = args.Count > 1 && string.Equals(args[1], LspServer.STDIO_OPTION, StringComparison.Ordinal) ? 2 : 1;
		if (args.Count > accepted)
		{
			string extra = args[accepted];
			return UsageFailure(standardError, extra switch
			{
				LspServer.STDIO_OPTION => "option '" + extra + "' is given more than once",
				['-', _, ..] => "unknown option '" + extra + "'",
				_ => "surplus argument '" + extra + "'; usage: " + LspServer.SYNOPSIS,
			});
		}

		using Stream standardInput = Console.OpenStandardInput();
		return LspServer.Run(standardInput, standardOutput, cancellationToken);
	}

	private static int ExecuteLint(IReadOnlyList<string> args, Stream standardOutput, Stream standardError, CancellationToken cancellationToken)
	{
		// (1) the command line
		if (!LintArgumentsParser.TryParse(args, out LintArguments? arguments, out string? error))
		{
			return UsageFailure(standardError, error);
		}

		// (2) the catalog directory, when one is given, then every path, in the order given
		string? catalog = arguments.CatalogDirectory;
		IReadOnlyList<LintFile> catalogFiles = [];
		IReadOnlyList<string> paths = arguments.Paths;
		if (catalog is not null)
		{
			if (!CatalogLint.TryCollect(catalog, out IReadOnlyList<LintFile>? found, out error))
			{
				return UsageFailure(standardError, error);
			}

			// Listing the directory with the paths names a file once, also when a path is inside it.
			catalogFiles = found;
			if (found.Count > 0)
			{
				paths = [catalog, .. paths];
			}
		}

		if (!LintFileList.TryCollect(paths, out IReadOnlyList<LintFile>? files, out error))
		{
			return UsageFailure(standardError, error);
		}

		LintReport report = LintRunner.Run(files, cancellationToken);
		if (catalog is not null)
		{
			CatalogLint.Run(catalog, catalogFiles, report, cancellationToken);
		}

		IReadOnlyList<string> exceeded = report.ExceededCeilings(arguments.Ceilings);

		WriteText(standardOutput, report.RenderReport());
		WriteText(standardError, report.RenderErrors() + string.Concat(exceeded) + string.Concat(report.CeilingsThatNeverApply(arguments.Ceilings)));

		if (report.ErrorCount > 0)
		{
			return ExitCodes.LINT_ERRORS;
		}

		return exceeded.Count > 0 ? ExitCodes.CEILING_EXCEEDED : ExitCodes.SUCCESS;
	}

	private static int ExecuteConvert(IReadOnlyList<string> args, Stream standardOutput, Stream standardError, CancellationToken cancellationToken)
	{
		// (1) the command line
		if (!ConvertArgumentsParser.TryParse(args, out ConvertArguments? arguments, out string? error))
		{
			return UsageFailure(standardError, error);
		}

		// (2) the source directory
		if (!Directory.Exists(arguments.SourceDirectory))
		{
			return UsageFailure(standardError, "the source directory '" + arguments.SourceDirectory + "' does not exist");
		}

		// (3) the tag
		if (!TagRules.TryResolve(arguments.Tag, arguments.SourceDirectory, out string? tag, out error))
		{
			return UsageFailure(standardError, error);
		}

		// (4) the prefix
		error = PrefixRules.Validate(arguments.SourcePrefix);
		if (error is not null)
		{
			return UsageFailure(standardError, error);
		}

		// (5) the platform file, when one is given
		PlatformList? platforms = null;
		if (arguments.PlatformsFile is not null && !PlatformFileReader.TryLoad(arguments.PlatformsFile, out platforms, out error))
		{
			return UsageFailure(standardError, error);
		}

		// (6) the index, then the licence file
		if (!SourceDirectory.TryScan(arguments.SourceDirectory, out SourceDirectory? directory, out error))
		{
			return UsageFailure(standardError, error);
		}

		if (!directory.HasIndex)
		{
			return UsageFailure(standardError, "the source directory has no '" + BundleNames.INDEX_FILE + "' file");
		}

		if (!directory.HasLicense)
		{
			return UsageFailure(standardError, "the source directory has no '" + BundleNames.LICENSE_FILE + "' file");
		}

		// (7) every file is valid UTF-8, in processing order
		if (!SourceContents.TryLoad(directory, cancellationToken, out SourceContents? contents, out error))
		{
			return UsageFailure(standardError, error);
		}

		// (8) the output directory can be created
		if (!BundleWriter.CanCreateDirectory(arguments.OutputDirectory))
		{
			return UsageFailure(standardError, "the output directory '" + arguments.OutputDirectory + "' cannot be created");
		}

		BundleBuild build = BundleBuilder.Build(directory, contents, tag, arguments.SourcePrefix, platforms, cancellationToken);

		if (build.Report.ErrorCount > 0)
		{
			WriteText(standardOutput, build.Report.Render());
			return ExitCodes.CONVERSION_ERRORS;
		}

		// The last point at which an interrupt stops the run: from here on the bundle is written whole.
		cancellationToken.ThrowIfCancellationRequested();

		if (!BundleWriter.TryWrite(arguments.OutputDirectory, build.Files, out error))
		{
			return UsageFailure(standardError, error);
		}

		WriteText(standardOutput, build.Report.Render());
		return ExitCodes.SUCCESS;
	}

	/// <summary>
	/// Reports a usage error: writes one line to standard error.
	/// </summary>
	/// <param name="standardError">The stream that receives the line.</param>
	/// <param name="message">The reason, without the leading <c>error: </c>; its control characters are replaced, so that it stays one line.</param>
	/// <returns><see cref="ExitCodes.USAGE_ERROR"/>.</returns>
	internal static int UsageFailure(Stream standardError, string message)
	{
		WriteText(standardError, "error: " + DiagnosticText.Sanitize(message) + "\n");
		return ExitCodes.USAGE_ERROR;
	}

	/// <summary>
	/// Writes text to a stream as UTF-8 without a byte-order mark and flushes the stream.
	/// </summary>
	/// <param name="stream">The stream that receives the bytes.</param>
	/// <param name="text">The text, written as given; no line end is translated.</param>
	internal static void WriteText(Stream stream, string text)
	{
		stream.Write(TextEncodings.Encode(text));
		stream.Flush();
	}
}
