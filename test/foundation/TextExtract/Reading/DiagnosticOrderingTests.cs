// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Tests of the order of read-time diagnostics (section 6.1 of the TextExtract specification): sorted by line, then column, then code, the sort being stable for
/// diagnostics that are equal in all three keys.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DiagnosticOrderingTests
{
	/// <summary>For every reading vector, the diagnostics are in non-decreasing order of line, column and code.</summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(ReadingVectorTests.VectorIds), MemberType = typeof(ReadingVectorTests))]
	public void Read_Vector_ReturnsDiagnosticsSortedByLineColumnAndCode(string vectorId)
	{
		// Arrange
		ReadingVector vector = ReadingVectorCatalog.All().Single(candidate => candidate.Id == vectorId);

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(vector.Text, vector.Options);

		// Assert
		for (int index = 1; index < result.Diagnostics.Count; index++)
		{
			Diagnostic previous = result.Diagnostics[index - 1];
			Diagnostic current = result.Diagnostics[index];
			Assert.True(
				Compare(previous, current) <= 0,
				Position(previous) + " must not come after " + Position(current));
		}
	}

	/// <summary>A diagnostic found by the final checks at an early position comes before one found while reading at a later position.</summary>
	[Fact]
	public void Read_FinalCheckAtAnEarlyPosition_SortsBeforeAReadingDiagnosticAtALaterOne()
	{
		// Arrange
		string source = Lines("textextract 1", "field A = `x`", "state S", "  match `x`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0109 1:1", "TX0004 2:9");
	}

	/// <summary>Diagnostics at the same position are ordered by code, whichever check found them first.</summary>
	[Fact]
	public void Read_SamePosition_SortsByCode()
	{
		// Arrange
		string source = Lines("match `x`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0002 1:1", "TX0109 1:1", "TX0204 1:1", "TX0210 1:1");
	}

	/// <summary>Diagnostics on one line are ordered by column, also where the later column was found first.</summary>
	[Fact]
	public void Read_SameLine_SortsByColumn()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` backfill required bogus", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0108 3:13", "TX0105 3:31");
	}

	/// <summary>Diagnostics equal in line, column and code keep the order in which the checks found them (the TX0108 rule).</summary>
	[Fact]
	public void Read_EqualPositionAndCode_KeepTheOrderOfTheChecks()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` collect backfill required key", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		string[] messages = [.. result.Diagnostics.Select(static diagnostic => diagnostic.Message)];
		string[] expected =
		[
			"'backfill' cannot be combined with 'collect'.",
			"'backfill' cannot be combined with 'required'.",
			"'backfill' cannot be combined with 'key'.",
			"'key' cannot be combined with 'collect'.",
		];
		Assert.Equal(expected, messages);
	}

	/// <summary>The pattern check of a rule precedes its goto check in the source order of the columns.</summary>
	[Fact]
	public void Read_PatternCheckAndGotoCheckOfOneRule_AreInPositionOrder()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}(` then goto Nowhere");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0301 5:9", "TX0220 5:29");
	}

	/// <summary>Reading the same text repeatedly returns the diagnostics in the same order.</summary>
	[Fact]
	public void Read_SameTextRepeatedly_ReturnsTheSameOrder()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"field OK `y`",
			"field A `x` bogus",
			"field A `x`",
			"state S",
			"  match `{{OK}}{{MISSING}}` then goto Nowhere",
			"state T");

		// Act
		string[] first = Positions(TextExtractTemplate.Parse(source));
		string[] second = Positions(TextExtractTemplate.Parse(source));

		// Assert
		string[] expected = ["TX0112 3:7", "TX0105 3:13", "TX0104 4:7", "TX0306 6:9", "TX0220 6:39", "TX0206 7:7"];
		Assert.Equal(first, second);
		Assert.Equal(expected, first);
	}

	private static int Compare(Diagnostic left, Diagnostic right)
	{
		int byLine = left.Line.CompareTo(right.Line);
		if (byLine != 0)
		{
			return byLine;
		}

		int byColumn = left.Column.CompareTo(right.Column);
		return byColumn != 0 ? byColumn : string.CompareOrdinal(left.Code, right.Code);
	}
}
