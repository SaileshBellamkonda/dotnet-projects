// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Semantics;

/// <summary>Tests of the result of an extraction and of its statistics (section 3.10 of the TextExtract specification).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class ResultAndStatisticsTests
{
	private const string TWO_RULE_TEMPLATE = "textextract 1\nfield A `\\d+`\nfield B `\\d+`\nstate Start\n  match `a{{A}}` then fall-through\n  match `a\\d+b{{B}}` then emit\n";

	/// <summary>A successful run has no error diagnostic, holds the rows and describes the work done.</summary>
	[Fact]
	public void Extract_SuccessfulRun_HasRecordsAndNoErrorDiagnostic()
	{
		// Arrange
		TextExtractTemplate template = Compile(TWO_RULE_TEMPLATE);

		// Act
		ExtractResult result = template.Extract("a1b2\na3\n");

		// Assert
		Assert.True(result.Succeeded);
		Assert.DoesNotContain(result.Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Equal(["""{"A": "1", "B": "2"}""", """{"A": "3", "B": ""}"""], Render(result));
	}

	/// <summary>A result has no trace, no drift signals and no failing rule line unless the run or its options give them.</summary>
	[Fact]
	public void Extract_DefaultResult_HasNoTraceNoDriftAndNoFailureRuleLine()
	{
		// Arrange
		TextExtractTemplate template = Compile(TWO_RULE_TEMPLATE);

		// Act
		ExtractResult result = template.Extract("a1b2\nzzz\n");

		// Assert
		Assert.Null(result.Trace);
		Assert.Null(result.Drift);
		Assert.Equal(0, result.FailureRuleLine);
	}

	/// <summary>The unmatched lines of the drift signals are those that the statistics count, and asking for them changes no counter.</summary>
	[Fact]
	public void Extract_Drift_UnmatchedLinesAgreeWithTheStatistics()
	{
		// Arrange
		TextExtractTemplate template = Compile(TWO_RULE_TEMPLATE);
		ExtractOptions options = ExtractOptions.Default with { Drift = ExtractDriftOptions.Default };
		int[] expected = [2, 3];

		// Act
		ExtractResult result = template.Extract("a1b2\nzzz\nyy\na3\n", options);

		// Assert
		Assert.Equal(Stats(4, 2, 3, 2, 0), result.Statistics);
		Assert.Equal(expected, result.Drift!.UnmatchedLines.Select(static line => line.LineNumber).ToArray());
	}

	/// <summary>The statistics count each firing of a fall-through chain, the emitted rows and the lines read.</summary>
	[Fact]
	public void Extract_FallThroughChain_StatisticsCountEachFiring()
	{
		// Arrange
		TextExtractTemplate template = Compile(TWO_RULE_TEMPLATE);

		// Act
		ExtractResult result = template.Extract("a1b2\na3\nzzz\n");

		// Assert
		Assert.Equal(Stats(3, 1, 3, 2, 0), result.Statistics);
	}

	/// <summary>The line that triggers <c>finish</c> counts as read, and the lines after it do not.</summary>
	[Fact]
	public void Extract_Finish_TheTriggeringLineCountsAndLaterLinesDoNot()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field A  `\d+`

			state Start
					match `a{{A}}`
					match `fin` then finish
			""");

		// Act
		ExtractResult result = template.Extract("a1\na2\nfin\na3\na4\n");

		// Assert
		Assert.Equal(Stats(3, 0, 3, 1, 0), result.Statistics);
		Assert.Equal(["""{"A": "2"}"""], Render(result));
	}

	/// <summary>The statistics of a failed run describe the work done up to the failure, and no record is returned.</summary>
	[Fact]
	public void Extract_FailedRun_StatisticsDescribeTheWorkDoneUpToTheFailure()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field N  `\d+`

			state Start
					match `n\s+{{N}}` then emit
					match `bad` then abort
			""");

		// Act
		ExtractResult result = template.Extract("n 1\nzzz\nn 2\nbad\nn 3\n");

		// Assert
		AssertFailure(template, result, "TX1001", 4);
		Assert.Equal(Stats(4, 1, 3, 2, 0), result.Statistics);
	}

	/// <summary>Run-time diagnostics never change the records of a successful run: a TX1010 run succeeds with no record.</summary>
	[Fact]
	public void Extract_RunWithWarning_StillSucceedsWithItsRecords()
	{
		// Arrange
		TextExtractTemplate template = Compile(TWO_RULE_TEMPLATE);

		// Act
		ExtractResult result = template.Extract("zzz\n");

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(result.Records);
		Diagnostic warning = Assert.Single(result.Diagnostics);
		Assert.Equal("TX1010", warning.Code);
		Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
	}

	/// <summary>The field names of the result are the declared names in declaration order, also for a failed run.</summary>
	[Fact]
	public void Extract_Result_FieldNamesAreTheDeclaredNamesAlsoWhenFailed()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field Zeta  `\d+`
			field alpha `\d+`
			field Mid   `\d+`

			state Start
					match `z{{Zeta}}` then emit
					match `bad` then abort
			""");

		// Act
		ExtractResult succeeded = template.Extract("z1\n");
		ExtractResult failed = template.Extract("bad\n");

		// Assert
		Assert.Equal(["Zeta", "alpha", "Mid"], succeeded.FieldNames.ToArray());
		Assert.Equal(["Zeta", "alpha", "Mid"], failed.FieldNames.ToArray());
		Assert.False(failed.Succeeded);
		Assert.Empty(failed.Records);
	}

	/// <summary>The lists exposed by a result cannot be modified through the interface.</summary>
	[Fact]
	public void Extract_Result_ExposesReadOnlyLists()
	{
		// Arrange
		TextExtractTemplate template = Compile(TWO_RULE_TEMPLATE);

		// Act
		ExtractResult result = template.Extract("a1b2\nzzz\n");

		// Assert
		Assert.NotEmpty(result.Records);
		AssertReadOnly(result.Records, result.Records[0]);
		AssertReadOnly(result.FieldNames, "X");
		AssertReadOnly(result.Diagnostics, new Diagnostic("TX1010", DiagnosticSeverity.Warning, "m", 0, 0));
		AssertReadOnly(result.Records[0].FieldNames, "X");
	}

	/// <summary>The records of one result share the field names, in declaration order.</summary>
	[Fact]
	public void Extract_Result_RecordsCarryTheFieldNamesInDeclarationOrder()
	{
		// Arrange
		TextExtractTemplate template = Compile(TWO_RULE_TEMPLATE);

		// Act
		ExtractResult result = template.Extract("a1b2\na3b4\n");

		// Assert
		Assert.Equal(2, result.Records.Count);
		foreach (ExtractRecord record in result.Records)
		{
			Assert.Equal(["A", "B"], record.FieldNames.ToArray());
			Assert.Equal(2, record.Count);
		}
	}

	/// <summary>Two extractions of the same text with the same template give the same result, in any order.</summary>
	[Fact]
	public void Extract_SameTextTwice_GivesTheSameResult()
	{
		// Arrange
		TextExtractTemplate template = Compile(TWO_RULE_TEMPLATE);
		const string TEXT = "a1b2\na3\nzzz\na5b6\n";

		// Act
		ExtractResult first = template.Extract(TEXT);
		ExtractResult other = template.Extract("a9b9\n");
		ExtractResult second = template.Extract(TEXT);

		// Assert
		Assert.NotEmpty(other.Records);
		AssertSameResult(first, second);
	}

	/// <summary>The result does not depend on the current culture or the current UI culture.</summary>
	/// <param name="cultureName">The culture to run under.</param>
	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("de-DE")]
	[InlineData("ar-SA")]
	[InlineData("ja-JP")]
	public void Extract_UnderAnyCulture_GivesTheSameResult(string cultureName)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(cultureName);
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field N  `\d+`
			field W  `(?i)[a-z]+`

			state Start
					match `n{{N}}` then emit
					match `(?i)w{{W}}` then emit
			""");
		const string TEXT = "n1234\nWÉTitle\nwTITLE\n";
		ExtractResult baseline = template.Extract(TEXT);
		CultureInfo original = CultureInfo.CurrentCulture;
		CultureInfo originalUi = CultureInfo.CurrentUICulture;
		try
		{
			CultureInfo culture;
			try
			{
				culture = CultureInfo.GetCultureInfo(cultureName);
			}
			catch (CultureNotFoundException)
			{
				culture = CultureInfo.InvariantCulture;
			}

			CultureInfo.CurrentCulture = culture;
			CultureInfo.CurrentUICulture = culture;

			// Act
			ExtractResult result = template.Extract(TEXT);

			// Assert
			AssertSameResult(baseline, result);
		}
		finally
		{
			CultureInfo.CurrentCulture = original;
			CultureInfo.CurrentUICulture = originalUi;
		}
	}
}
