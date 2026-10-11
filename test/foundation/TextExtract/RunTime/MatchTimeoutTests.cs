// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// Tests of the run-time diagnostic TX1005 (MatchTimeout, sections 4.5 and 6.3), with the vector E.TX1005 of Appendix E. The vector
/// depends on how the platform's regular-expression engine behaves under a timeout: the pattern backtracks exponentially, so any
/// timeout is exceeded by far, and the tests allow a generous margin for the time taken.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class MatchTimeoutTests
{
	/// <summary>The line of E.TX1005: fifty <c>a</c> followed by <c>c</c>.</summary>
	private static readonly string PATHOLOGICAL_LINE = new string('a', 50) + "c";

	private static TemplateOptions Timeout(double milliseconds)
	{
		return TemplateOptions.Default with { MatchTimeout = TimeSpan.FromMilliseconds(milliseconds) };
	}

	/// <summary>E.TX1005: a look-ahead rule has no screen, the nested quantifier backtracks exponentially, and the match times out.</summary>
	[Fact]
	public void Extract_ETX1005_LookAheadRuleOnAPathologicalLine_FailsWithTimeout()
	{
		// Arrange
		TemplateParseResult parsed = TextExtractTemplate.Parse(
			Fence(
				"""
				textextract 1
				field X `(a|aa)+`
				state S
						match `{{X}}(?=b)`
				"""),
			Timeout(250));
		Assert.True(parsed.Succeeded);
		TextExtractTemplate template = parsed.Template!;

		// Act
		Stopwatch stopwatch = Stopwatch.StartNew();
		ExtractResult result = template.Extract(PATHOLOGICAL_LINE + "\n");
		stopwatch.Stop();

		// Assert
		Assert.Equal(["TX0310 4:9"], parsed.Diagnostics.Select(Position).ToArray());
		Assert.Equal(1, template.BacktrackingRuleCount);
		AssertFailure(template, result, "TX1005", 1, "Matching input line 1 against the rule at template line 4 exceeded 250 ms.");
		Assert.Equal(Stats(1, 0, 0, 0, 0), result.Statistics);
		Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30), "The timeout was not enforced in a generous time: " + stopwatch.Elapsed);
	}

	/// <summary>The timeout is the template's: the failure is the same through every input form.</summary>
	[Fact]
	public void Extract_TimeoutOnAnyInputForm_FailsTheSame()
	{
		// Arrange
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(
			Fence(
				"""
				textextract 1
				field X `(a|aa)+`
				state S
						match `{{X}}(?=b)`
				"""),
			Timeout(250));

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			ExtractResult result = RunForm(template, PATHOLOGICAL_LINE + "\n", form);
			AssertFailure(template, result, "TX1005", 1, "Matching input line 1 against the rule at template line 4 exceeded 250 ms.");
			Assert.Equal(Stats(1, 0, 0, 0, 0), result.Statistics);
		}
	}

	/// <summary>The message names the input line and the template line of the rule, and does not echo the line.</summary>
	[Fact]
	public void Extract_TimeoutOnALaterLineAndRule_NamesBothLinesAndKeepsNoRecord()
	{
		// Arrange
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(
			Fence(
				"""
				textextract 1

				field X  `(a|aa)+`
				field Y  `\w+`

				state S
						match `ok{{Y}}` then emit
						match `{{X}}(?=b)` then emit
				"""),
			Timeout(250));

		// Act
		ExtractResult result = template.Extract("ok1\n" + PATHOLOGICAL_LINE + "\nok2\n");

		// Assert
		Diagnostic error = AssertFailure(template, result, "TX1005", 2, "Matching input line 2 against the rule at template line 8 exceeded 250 ms.");
		Assert.DoesNotContain("aaaa", error.Message, StringComparison.Ordinal);
		Assert.Equal(Stats(2, 0, 1, 1, 0), result.Statistics);
	}

	/// <summary>The timeout is written with the invariant culture, without exponent or trailing zeros.</summary>
	/// <param name="milliseconds">The timeout in milliseconds.</param>
	/// <param name="shown">The text expected in the message.</param>
	[Theory]
	[InlineData(250.0, "250")]
	[InlineData(500.0, "500")]
	[InlineData(0.5, "0.5")]
	[InlineData(1.5, "1.5")]
	public void Extract_TimeoutFormats_UseTheInvariantCultureWithoutTrailingZeros(double milliseconds, string shown)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(shown);
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(
			Fence(
				"""
				textextract 1
				field X `(a|aa)+`
				state S
						match `{{X}}(?=b)`
				"""),
			Timeout(milliseconds));
		CultureInfo original = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = CultureOrInvariant("de-DE");

			// Act
			ExtractResult result = template.Extract(PATHOLOGICAL_LINE + "\n");

			// Assert
			AssertFailure(template, result, "TX1005", 1, "Matching input line 1 against the rule at template line 4 exceeded " + shown + " ms.");
		}
		finally
		{
			CultureInfo.CurrentCulture = original;
		}
	}

	/// <summary>The default timeout is 2 seconds, and the message shows it as <c>2000</c>.</summary>
	[Fact]
	public void Extract_DefaultTimeout_IsTwoThousandMilliseconds()
	{
		// Arrange
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(
			Fence(
				"""
				textextract 1
				field X `(a|aa)+`
				state S
						match `{{X}}(?=b)`
				"""));

		// Act
		Stopwatch stopwatch = Stopwatch.StartNew();
		ExtractResult result = template.Extract(PATHOLOGICAL_LINE + "\n");
		stopwatch.Stop();

		// Assert
		AssertFailure(template, result, "TX1005", 1, "Matching input line 1 against the rule at template line 4 exceeded 2000 ms.");
		Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(60), "The timeout was not enforced in a generous time: " + stopwatch.Elapsed);
	}

	/// <summary>A rule that does not take long is not affected by a short timeout.</summary>
	[Fact]
	public void Extract_ShortTimeoutOnBenignLines_StillSucceeds()
	{
		// Arrange
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(
			Fence(
				"""
				textextract 1
				field V `\d+`
				state S
						match `v{{V}}(?=;)` then emit
				"""),
			Timeout(5000));

		// Act
		ExtractResult result = template.Extract("v1;\nv2;\nv3\n");

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(2, result.Records.Count);
		Assert.Equal(Stats(3, 1, 2, 2, 0), result.Statistics);
	}
}
