// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using YamlDotNet.Core;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Gate (a) of section 11.2 of the TextExtract internals specification for one fixture: decode the device output as UTF-8, find the entry in the catalog, build the template set
/// of the entry through the library, extract, require success and compare with the expected records by the equality of section 11.3.
/// </summary>
internal static class FixtureRunner
{
	private const int MAX_DIAGNOSTIC_CHARS = 300;
	private const string NO_ERROR_REASON = "the engine returned no diagnostic of error severity";

	/// <summary>Runs one fixture through the engine.</summary>
	/// <param name="library">The library over the bundle.</param>
	/// <param name="fixture">The fixture.</param>
	/// <param name="cancellationToken">The token that cancels the extraction.</param>
	/// <returns><see langword="null"/> when the fixture reproduces, otherwise one line that names the fixture and the reason, and for a difference the first differing record and key.</returns>
	internal static string? Run(TemplateLibrary library, ConformanceFixture fixture, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(library);
		ArgumentNullException.ThrowIfNull(fixture);

		string input;
		try
		{
			input = Utf8Text.ReadAllText(fixture.RawPath);
		}
		catch (DecoderFallbackException exception)
		{
			return Failure(fixture, "the device output is not valid UTF-8: " + exception.Message);
		}

		IReadOnlyList<RecordModel> expected;
		try
		{
			expected = ExpectedRecordsReader.Read(Utf8Text.ReadAllText(fixture.ExpectedPath));
		}
		catch (Exception exception) when (exception is InvalidDataException or YamlException or DecoderFallbackException)
		{
			return Failure(fixture, "the expected records cannot be read: " + Truncate(exception.Message));
		}

		LibraryLookup? lookup = library.Find(fixture.Platform, fixture.Command);
		if (lookup is null)
		{
			return Failure(fixture, "no catalog entry matches platform '" + fixture.Platform + "' and command '" + fixture.Command + "'");
		}

		if (!lookup.Succeeded || lookup.Set is null)
		{
			ErrorSummary? buildError = FindFirstError(lookup.Diagnostics);
			string buildReason = buildError is null ? NO_ERROR_REASON : Truncate(buildError.Code + ": " + buildError.Message);
			return Failure(fixture, "the template set of the entry at line " + Inv(lookup.Entry.Line) + " could not be built: " + buildReason);
		}

		ExtractResult result = lookup.Set.Extract(input, null, cancellationToken);
		if (!result.Succeeded)
		{
			ErrorSummary? extractionError = FindFirstError(result.Diagnostics);
			string extractionReason = extractionError is null ? NO_ERROR_REASON : Truncate(extractionError.Code + ": " + extractionError.Message);
			return Failure(fixture, "the extraction failed: " + extractionReason);
		}

		string? difference = RecordComparison.FindFirstDifference(expected, RecordComparison.FromResult(result));
		return difference is null ? null : Failure(fixture, difference);
	}

	private static string Failure(ConformanceFixture fixture, string reason)
	{
		return fixture.Id + ": " + reason;
	}

	private static ErrorSummary? FindFirstError(IReadOnlyList<Diagnostic> diagnostics)
	{
		foreach (Diagnostic diagnostic in diagnostics)
		{
			if (diagnostic.Severity == DiagnosticSeverity.Error)
			{
				return new ErrorSummary(diagnostic.Code, diagnostic.Message);
			}
		}

		return null;
	}

	private static string Truncate(string text)
	{
		return text.Length <= MAX_DIAGNOSTIC_CHARS ? text : string.Concat(text.AsSpan(0, MAX_DIAGNOSTIC_CHARS), "...");
	}

	/// <summary>The code and the message of the first error diagnostic that an operation returned.</summary>
	/// <param name="Code">The stable code of the diagnostic.</param>
	/// <param name="Message">The text of the diagnostic.</param>
	private sealed record ErrorSummary(string Code, string Message);
}
