// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using GoldBull.NetTiller.Templates.TextExtract;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The <c>suggest</c> command: suggests a template from samples of a command's output and prints it or writes it to a new file.
/// </summary>
/// <remarks>
/// <para>
/// The command line is checked first, then the output file, which must not exist, then every sample, which is read as UTF-8 with a
/// leading byte-order mark skipped. The template goes to standard output, or to the output file, whether or not it extracts the
/// samples. Standard error has the diagnostics of the suggestion, one line each, and a note when a sample is not extracted. The exit
/// code is 0 when the template extracts every sample and 1 otherwise.
/// </para>
/// <para>
/// The template holds the header or the keys of the samples, but none of their values.
/// </para>
/// </remarks>
internal static class SuggestCommand
{
	/// <summary>
	/// Runs the command.
	/// </summary>
	/// <param name="args">The arguments of the process, the command first; the caller has already checked that the command is <see cref="SuggestArgumentsParser.COMMAND"/>.</param>
	/// <param name="standardOutput">The stream that receives the template when no output file is given.</param>
	/// <param name="standardError">The stream that receives a usage error or the diagnostics.</param>
	/// <param name="cancellationToken">The token that cancels the run; it is observed before the samples are read, before the suggestion and before anything is written.</param>
	/// <returns>The exit code; see <see cref="ExitCodes"/>.</returns>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled; nothing is written then.</exception>
	internal static int Run(IReadOnlyList<string> args, Stream standardOutput, Stream standardError, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(args);
		ArgumentNullException.ThrowIfNull(standardOutput);
		ArgumentNullException.ThrowIfNull(standardError);

		if (!SuggestArgumentsParser.TryParse(args, out SuggestArguments? arguments, out string? error))
		{
			return ConverterApplication.UsageFailure(standardError, error);
		}

		cancellationToken.ThrowIfCancellationRequested();
		string? output = arguments.OutputPath;
		if (output is not null && Path.Exists(output))
		{
			return ConverterApplication.UsageFailure(standardError, "the output file '" + output + "' already exists");
		}

		List<string> samples = [];
		foreach (string path in arguments.SamplePaths)
		{
			if (!TryReadSample(path, out string? sample, out error))
			{
				return ConverterApplication.UsageFailure(standardError, error);
			}

			samples.Add(sample);
		}

		cancellationToken.ThrowIfCancellationRequested();
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples, new TemplateSuggestionOptions { InferTypes = !arguments.NoTypes });
		cancellationToken.ThrowIfCancellationRequested();
		if (output is null)
		{
			ConverterApplication.WriteText(standardOutput, suggestion.Source);
		}
		else if (!TryWriteNew(output, suggestion.Source, out error))
		{
			return ConverterApplication.UsageFailure(standardError, error);
		}

		string lines = string.Concat(suggestion.Diagnostics.Select(static diagnostic => DiagnosticText.Sanitize(diagnostic.ToString()) + "\n"));
		if (!suggestion.ExtractsSample)
		{
			lines += "note: the template does not extract every sample\n";
		}

		ConverterApplication.WriteText(standardError, lines);
		return suggestion.ExtractsSample ? ExitCodes.SUCCESS : ExitCodes.CONVERSION_ERRORS;
	}

	private static bool TryReadSample(string path, [NotNullWhen(true)] out string? sample, [NotNullWhen(false)] out string? error)
	{
		sample = null;
		if (!File.Exists(path))
		{
			error = "the sample file '" + path + (Directory.Exists(path) ? "' is a directory" : "' does not exist");
			return false;
		}

		if (!SourceFileReader.TryReadText(path, path, out string? text, out error))
		{
			return false;
		}

		// A byte-order mark is not part of the output the sample records.
		text = text.StartsWith('\uFEFF') ? text[1..] : text;
		if (text.Length > TemplateSuggestionOptions.DEFAULT_MAX_SAMPLE_CHARS)
		{
			error = "the sample file '" + path + "' has " + text.Length.ToString(CultureInfo.InvariantCulture)
				+ " characters; at most " + TemplateSuggestionOptions.DEFAULT_MAX_SAMPLE_CHARS.ToString(CultureInfo.InvariantCulture) + " are accepted";
			return false;
		}

		sample = text;
		return true;
	}

	// Never writes over a file: the file is created only when there is none.
	private static bool TryWriteNew(string path, string text, [NotNullWhen(false)] out string? error)
	{
		try
		{
			using FileStream file = new(path, FileMode.CreateNew, FileAccess.Write);
			ConverterApplication.WriteText(file, text);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			error = "cannot write '" + path + "': " + ex.Message;
			return false;
		}

		error = null;
		return true;
	}
}
