// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using YamlDotNet.Core;

using static GoldBull.NetTiller.Templates.TextExtract.Conformance.InvariantFormat;

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// Runs one fixture through a CLI output parser: decodes the device output as UTF-8, asks the parser for the platform and the command of the
/// directories, and compares the outcome with the expected records. A fixture that expects no record must give <see cref="ParseStatus.Empty"/>
/// (the contract of the adapter for a template that fits the output and finds no row), or <see cref="ParseStatus.Failed"/> when its output holds
/// no line with more than white space, because blank lines say nothing about the device; any other fixture must give <see cref="ParseStatus.Parsed"/> with records that equal the expected ones.
/// </summary>
internal static class FixtureRunner
{
	private const int MAX_ERROR_CHARS = 300;

	/// <summary>Runs one fixture.</summary>
	/// <param name="parser">The parser under test.</param>
	/// <param name="fixture">The fixture.</param>
	/// <returns><see langword="null"/> when the fixture reproduces, otherwise one line that names the fixture and the reason, and for a difference the first differing record and key.</returns>
	internal static string? Run(ICliOutputParser parser, ConformanceFixture fixture)
	{
		ArgumentNullException.ThrowIfNull(parser);
		ArgumentNullException.ThrowIfNull(fixture);

		string input;
		try
		{
			input = Utf8Text.ReadAllText(fixture.RawPath);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DecoderFallbackException)
		{
			return Failure(fixture, "the device output cannot be read (" + exception.GetType().Name + ")");
		}

		IReadOnlyList<ExpectedRecord> expected;
		try
		{
			expected = ExpectedRecordsReader.Read(Utf8Text.ReadAllText(fixture.ExpectedPath));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DecoderFallbackException or InvalidDataException or YamlException)
		{
			return Failure(fixture, "the expected records cannot be read (" + exception.GetType().Name + ")");
		}

		ParseOutcome outcome = parser.TryParse(fixture.Platform, fixture.Command, input);
		if (expected.Count == 0)
		{
			ParseStatus noRecord = string.IsNullOrWhiteSpace(input) ? ParseStatus.Failed : ParseStatus.Empty;
			return outcome.Status == noRecord && outcome.Records.Count == 0
				? null
				: Failure(fixture, "no record is expected, so the parser must report " + noRecord + " with no records; it reported " + Describe(outcome));
		}

		if (outcome.Status != ParseStatus.Parsed)
		{
			return Failure(fixture, "expected " + Inv(expected.Count) + " records but the parser reported " + Describe(outcome));
		}

		string? difference = RecordComparison.FindFirstDifference(expected, outcome.Records);
		return difference is null ? null : Failure(fixture, difference);
	}

	private static string Failure(ConformanceFixture fixture, string reason) => fixture.Id + ": " + reason;

	private static string Describe(ParseOutcome outcome)
	{
		string error = outcome.Error is null ? string.Empty : ": " + Truncate(outcome.Error);
		return outcome.Status + " with " + Inv(outcome.Records.Count) + " records" + error;
	}

	private static string Truncate(string text) => text.Length <= MAX_ERROR_CHARS ? text : string.Concat(text.AsSpan(0, MAX_ERROR_CHARS), "...");
}
