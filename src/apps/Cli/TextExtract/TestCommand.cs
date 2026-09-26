// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The <c>test</c> command: runs the fixtures of a directory with the templates of a bundle and compares the records.
/// </summary>
/// <remarks>
/// <para>
/// A fixture is <c>&lt;platform&gt;/&lt;command&gt;/&lt;case&gt;.raw</c>, the input, together with <c>&lt;case&gt;.json</c>, the
/// <c>records</c> array that <c>run</c> prints for it. The command directory has <c>_</c> where the command has a space. The
/// catalog of the bundle selects the templates. Records are compared exactly: the same count, and in each record the same keys with
/// the same values, in any order of the keys. A string is compared as the text it stands for and a number as it is written, so
/// <c>1500.0</c> is not <c>1500</c>. A case with one half missing fails.
/// </para>
/// <para>
/// Standard output has one line for each failing case, in the ordinal order of the case names, and the summary line; the exit code
/// is 1 when a case failed. A catalog with an error ends the run with its diagnostics on standard error and exit code 1.
/// </para>
/// </remarks>
internal static class TestCommand
{
	private const string INPUT_EXTENSION = ".raw";
	private const string EXPECTED_EXTENSION = ".json";

	/// <summary>
	/// Runs the command.
	/// </summary>
	/// <param name="args">The arguments of the process, the command first; the caller has already checked that the command is <see cref="TestArgumentsParser.COMMAND"/>.</param>
	/// <param name="standardOutput">The stream that receives the report.</param>
	/// <param name="standardError">The stream that receives a usage error and the diagnostics of the catalog.</param>
	/// <param name="cancellationToken">The token that cancels the run; it is observed before the catalog is read, before each case and while a case runs.</param>
	/// <returns>The exit code; see <see cref="ExitCodes"/>.</returns>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled; no report is written then.</exception>
	internal static int Run(IReadOnlyList<string> args, Stream standardOutput, Stream standardError, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(args);
		ArgumentNullException.ThrowIfNull(standardOutput);
		ArgumentNullException.ThrowIfNull(standardError);

		if (!TestArgumentsParser.TryParse(args, out TestArguments? arguments, out string? error))
		{
			return ConverterApplication.UsageFailure(standardError, error);
		}

		cancellationToken.ThrowIfCancellationRequested();
		if (!TemplateInput.TryReadCatalog(arguments.BundleDirectory, out string? path, out CatalogParseResult? parsed, out error))
		{
			return ConverterApplication.UsageFailure(standardError, error);
		}

		if (!Directory.Exists(arguments.FixturesDirectory))
		{
			return ConverterApplication.UsageFailure(standardError, "the fixtures directory '" + arguments.FixturesDirectory + "' does not exist");
		}

		List<Fixture> fixtures;
		try
		{
			fixtures = Find(arguments.FixturesDirectory);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return ConverterApplication.UsageFailure(standardError, "cannot list the fixtures directory '" + arguments.FixturesDirectory + "': " + ex.Message);
		}

		if (fixtures.Count == 0)
		{
			return ConverterApplication.UsageFailure(standardError, "the fixtures directory '" + arguments.FixturesDirectory + "' holds no fixture");
		}

		if (parsed.Catalog is not { } catalog)
		{
			ConverterApplication.WriteText(standardError, string.Concat(parsed.Diagnostics.Select(diagnostic => TemplateInput.Line(path, diagnostic))));
			return ExitCodes.CONVERSION_ERRORS;
		}

		string? unreadable = null;
		TemplateLibrary library = new(catalog, TemplateInput.TemplateSource(arguments.BundleDirectory, failure => unreadable ??= failure));
		StringBuilder report = new();
		int failed = 0;
		foreach (Fixture fixture in fixtures)
		{
			cancellationToken.ThrowIfCancellationRequested();
			string? reason = Check(library, fixture, cancellationToken);
			if (unreadable is not null)
			{
				return ConverterApplication.UsageFailure(standardError, unreadable);
			}

			if (reason is not null)
			{
				failed++;
				report.Append(DiagnosticText.Sanitize(fixture.Name)).Append(": ").Append(DiagnosticText.Sanitize(reason)).Append('\n');
			}
		}

		report.Append("tested ").Append(fixtures.Count.ToString(CultureInfo.InvariantCulture))
			.Append(" cases; ").Append(failed.ToString(CultureInfo.InvariantCulture)).Append(" failed.\n");
		ConverterApplication.WriteText(standardOutput, report.ToString());
		return failed == 0 ? ExitCodes.SUCCESS : ExitCodes.CONVERSION_ERRORS;
	}

	/// <summary>
	/// Words why a case failed from the diagnostics of the step that failed.
	/// </summary>
	/// <param name="what">What failed.</param>
	/// <param name="diagnostics">The diagnostics of the step.</param>
	/// <returns>What failed, with the code and message of the first error, or the words that there is none.</returns>
	internal static string Reason(string what, IEnumerable<Diagnostic> diagnostics)
	{
		Diagnostic error = diagnostics.FirstOrDefault(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

		// A default diagnostic, which has no code, says that no diagnostic is an error.
		return error.Code is null ? what + " without a diagnostic" : what + ": " + error.Code + " " + error.Message;
	}

	// The cases of every platform and command directory, in the ordinal order of their names.
	private static List<Fixture> Find(string directory)
	{
		SortedDictionary<string, Fixture> fixtures = new(StringComparer.Ordinal);
		foreach (string platform in Directory.EnumerateDirectories(directory))
		{
			foreach (string command in Directory.EnumerateDirectories(platform))
			{
				foreach (string file in Directory.EnumerateFiles(command))
				{
					if (!file.EndsWith(INPUT_EXTENSION, StringComparison.Ordinal) && !file.EndsWith(EXPECTED_EXTENSION, StringComparison.Ordinal))
					{
						continue;
					}

					string stem = Path.Combine(command, Path.GetFileNameWithoutExtension(file));
					string name = Path.GetFileName(platform) + "/" + Path.GetFileName(command) + "/" + Path.GetFileNameWithoutExtension(file);
					fixtures[name] = new Fixture(name, Path.GetFileName(platform), Path.GetFileName(command).Replace('_', ' '), stem);
				}
			}
		}

		return [.. fixtures.Values];
	}

	// Why a case fails, or null when its records are the expected ones.
	private static string? Check(TemplateLibrary library, Fixture fixture, CancellationToken cancellationToken)
	{
		string input = fixture.Stem + INPUT_EXTENSION;
		string expectedFile = fixture.Stem + EXPECTED_EXTENSION;
		if (!File.Exists(input))
		{
			return "the input file '" + Path.GetFileName(input) + "' does not exist";
		}

		if (!File.Exists(expectedFile))
		{
			return "the expected file '" + Path.GetFileName(expectedFile) + "' does not exist";
		}

		if (!SourceFileReader.TryReadText(expectedFile, Path.GetFileName(expectedFile), out string? text, out string? error))
		{
			return error;
		}

		JsonDocument document;
		try
		{
			document = JsonDocument.Parse(text.TrimStart(SourceFileReader.BYTE_ORDER_MARK));
		}
		catch (JsonException exception)
		{
			return "the expected file is not valid JSON: " + exception.Message;
		}

		using (document)
		{
			return document.RootElement.ValueKind == JsonValueKind.Array
				? Compare(library, fixture, input, document.RootElement, cancellationToken)
				: "the expected file does not hold an array";
		}
	}

	private static string? Compare(TemplateLibrary library, Fixture fixture, string input, JsonElement expected, CancellationToken cancellationToken)
	{
		if (library.Find(fixture.Platform, fixture.Command) is not { } lookup)
		{
			return "no entry of the catalog matches the platform '" + fixture.Platform + "' and the command '" + fixture.Command + "'";
		}

		if (lookup.Set is not { } set)
		{
			return Reason("the templates cannot be read", lookup.Diagnostics);
		}

		if (!RunCommand.TryExtract(set, input, ExtractOptions.Default, static () => Stream.Null, cancellationToken, out ExtractResult? result, out string? error))
		{
			return error;
		}

		if (!result.Succeeded)
		{
			return Reason("the extraction failed", result.Diagnostics);
		}

		byte[] rendered = RecordJsonWriter.Render(writer =>
		{
			writer.WriteStartObject();
			RecordJsonWriter.WriteRecords(writer, set.Columns, result.Records);
			writer.WriteEndObject();
		});
		using JsonDocument actual = JsonDocument.Parse(rendered);
		JsonElement records = actual.RootElement.GetProperty("records");
		if (records.GetArrayLength() != expected.GetArrayLength())
		{
			return "expected " + expected.GetArrayLength().ToString(CultureInfo.InvariantCulture) + " records, got " + records.GetArrayLength().ToString(CultureInfo.InvariantCulture);
		}

		for (int i = 0; i < records.GetArrayLength(); i++)
		{
			string record = "record " + (i + 1).ToString(CultureInfo.InvariantCulture);
			try
			{
				if (!IsSame(expected[i], records[i]))
				{
					return record + " differs";
				}
			}
			catch (InvalidOperationException)
			{
				// System.Text.Json throws this when it reads a string whose escapes are not valid UTF-16.
				return record + " holds a string that is not valid text";
			}
		}

		return null;
	}

	// The same kind; the same keys in any order; the same items in order; the same string; the same spelling of a number.
	private static bool IsSame(JsonElement expected, JsonElement actual)
	{
		if (expected.ValueKind != actual.ValueKind)
		{
			return false;
		}

		return actual.ValueKind switch
		{
			JsonValueKind.Object => expected.EnumerateObject().Count() == actual.EnumerateObject().Count()
				&& actual.EnumerateObject().All(property => expected.TryGetProperty(property.Name, out JsonElement value) && IsSame(value, property.Value)),
			JsonValueKind.Array => expected.GetArrayLength() == actual.GetArrayLength()
				&& expected.EnumerateArray().Zip(actual.EnumerateArray()).All(static pair => IsSame(pair.First, pair.Second)),
			JsonValueKind.String => expected.ValueEquals(actual.GetString()),
			JsonValueKind.Number => string.Equals(expected.GetRawText(), actual.GetRawText(), StringComparison.Ordinal),
			_ => true,
		};
	}

	private sealed record Fixture(string Name, string Platform, string Command, string Stem);
}
