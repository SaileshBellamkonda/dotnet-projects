// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The <c>run</c> command: runs a template, or the templates that a catalog selects, over one input and prints the records.
/// </summary>
/// <remarks>
/// <para>
/// The command line is checked first, then the template or catalog, then the input; each failure of these that is not a diagnostic
/// is a usage error (exit code 2). The input is read as UTF-8, a leading byte-order mark skipped, and is read in lines, so its size
/// is bounded by the limits of the engine. An input is not read when the template has an error.
/// </para>
/// <para>
/// In the JSON form standard output holds one object with <c>records</c> and <c>diagnostics</c> (those of reading, then those of
/// the run), and <c>statistics</c> and <c>trace</c> when asked for and the run happened. In the CSV form standard output holds the
/// table, nothing when reading or the run failed, and standard error holds the diagnostics, one line each, then one object with the
/// statistics and trace when asked for. The exit code is 1 when reading or the run has an error and 0 otherwise, also when there
/// is no record.
/// </para>
/// </remarks>
internal static class RunCommand
{
	private const string STANDARD_INPUT = "-";

	/// <summary>
	/// Runs the command.
	/// </summary>
	/// <param name="args">The arguments of the process, the command first; the caller has already checked that the command is <see cref="RunArgumentsParser.COMMAND"/>.</param>
	/// <param name="openStandardInput">Opens standard input; it is called only for the input <c>-</c>.</param>
	/// <param name="standardOutput">The stream that receives the records.</param>
	/// <param name="standardError">The stream that receives a usage error, and in the CSV form the diagnostics.</param>
	/// <param name="cancellationToken">The token that cancels the run; it is observed before the template is read, while the input is read and before anything is written.</param>
	/// <returns>The exit code; see <see cref="ExitCodes"/>.</returns>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled; nothing is written then.</exception>
	internal static int Run(IReadOnlyList<string> args, Func<Stream> openStandardInput, Stream standardOutput, Stream standardError, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(args);
		ArgumentNullException.ThrowIfNull(openStandardInput);
		ArgumentNullException.ThrowIfNull(standardOutput);
		ArgumentNullException.ThrowIfNull(standardError);

		if (!RunArgumentsParser.TryParse(args, out RunArguments? arguments, out string? error))
		{
			return ConverterApplication.UsageFailure(standardError, error);
		}

		cancellationToken.ThrowIfCancellationRequested();
		if (!TemplateInput.TryLoad(arguments, out TemplateInput? template, out error))
		{
			return ConverterApplication.UsageFailure(standardError, error);
		}

		ExtractOptions options = new()
		{
			StrictTypes = arguments.StrictTypes,
			Trace = arguments.Trace ? ExtractTraceOptions.Default : null,
		};

		ExtractResult? result = null;
		if (template.Extractor is { } extractor && !TryExtract(extractor, arguments.InputPath!, options, openStandardInput, cancellationToken, out result, out error))
		{
			return ConverterApplication.UsageFailure(standardError, error);
		}

		// The engine looks at the token only now and then, and Ctrl+C ends the producer of a pipe, which then looks like the end of the input.
		cancellationToken.ThrowIfCancellationRequested();
		Write(arguments, template, result, standardOutput, standardError);
		return result is { Succeeded: true } ? ExitCodes.SUCCESS : ExitCodes.CONVERSION_ERRORS;
	}

	/// <summary>
	/// Runs an extractor over one input, a file or standard input.
	/// </summary>
	/// <param name="extractor">The template or template set.</param>
	/// <param name="path">The input file, or <c>-</c> for standard input.</param>
	/// <param name="options">The options of the run.</param>
	/// <param name="openStandardInput">Opens standard input; it is called only for the input <c>-</c>.</param>
	/// <param name="cancellationToken">The token that cancels the run.</param>
	/// <param name="result">What the run gave; <see langword="null"/> when the input cannot be used.</param>
	/// <param name="error">A one-line reason when the input cannot be used; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the input was read.</returns>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled.</exception>
	internal static bool TryExtract(
		IExtractor extractor,
		string path,
		ExtractOptions options,
		Func<Stream> openStandardInput,
		CancellationToken cancellationToken,
		[NotNullWhen(true)] out ExtractResult? result,
		[NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(extractor);
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(openStandardInput);

		result = null;
		bool standard = string.Equals(path, STANDARD_INPUT, StringComparison.Ordinal);
		if (!standard && !File.Exists(path))
		{
			error = "the input file '" + path + (Directory.Exists(path) ? "' is a directory" : "' does not exist");
			return false;
		}

		// The encoding with a preamble makes the reader skip a leading byte-order mark; it refuses invalid bytes.
		UTF8Encoding encoding = new(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);
		try
		{
			using FileStream? file = standard ? null : File.OpenRead(path);
			using StreamReader reader = new(file ?? openStandardInput(), encoding, detectEncodingFromByteOrderMarks: false);
			result = extractor.Extract(reader, options, cancellationToken);
		}
		catch (DecoderFallbackException)
		{
			error = "'" + path + "' is not valid UTF-8";
			return false;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			error = "cannot read '" + path + "': " + ex.Message;
			return false;
		}

		error = null;
		return true;
	}

	private static void Write(RunArguments arguments, TemplateInput template, ExtractResult? result, Stream standardOutput, Stream standardError)
	{
		if (!arguments.Csv)
		{
			WriteBytes(standardOutput, RecordJsonWriter.Render(writer =>
			{
				writer.WriteStartObject();
				RecordJsonWriter.WriteRecords(writer, template.Columns, result?.Records ?? []);
				RecordJsonWriter.WriteDiagnostics(writer, [.. template.Diagnostics, .. result?.Diagnostics ?? []]);
				WriteRunDetails(writer, arguments, result);
				writer.WriteEndObject();
			}));
			return;
		}

		if (result is { Succeeded: true })
		{
			ConverterApplication.WriteText(standardOutput, RecordCsvWriter.Render(template.Columns, result.Records));
		}

		string lines = string.Concat(template.Diagnostics.Select(diagnostic => TemplateInput.Line(template.Name, diagnostic)))
			+ string.Concat((result?.Diagnostics ?? []).Select(diagnostic => TemplateInput.Line(arguments.InputPath!, diagnostic)));
		ConverterApplication.WriteText(standardError, lines);
		if (result is not null && (arguments.Statistics || arguments.Trace))
		{
			WriteBytes(standardError, RecordJsonWriter.Render(writer =>
			{
				writer.WriteStartObject();
				WriteRunDetails(writer, arguments, result);
				writer.WriteEndObject();
			}));
		}
	}

	private static void WriteRunDetails(System.Text.Json.Utf8JsonWriter writer, RunArguments arguments, ExtractResult? result)
	{
		if (result is null)
		{
			return;
		}

		if (arguments.Statistics)
		{
			RecordJsonWriter.WriteStatistics(writer, result.Statistics);
		}

		if (result.Trace is { } trace)
		{
			RecordJsonWriter.WriteTrace(writer, trace);
		}
	}

	private static void WriteBytes(Stream stream, byte[] bytes)
	{
		stream.Write(bytes);
		stream.Flush();
	}
}
