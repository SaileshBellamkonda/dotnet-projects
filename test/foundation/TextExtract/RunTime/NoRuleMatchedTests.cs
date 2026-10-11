// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

/// <summary>Tests of the run-time diagnostic TX1010 (NoRuleMatched, section 6.3 of the TextExtract specification), with the vector E.TX1010 and the byte-order-mark vector E.BOM-2 of Appendix E.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class NoRuleMatchedTests
{
	private const string VERSION_TEMPLATE = "textextract 1\nfield V `\\S+`\nstate Start\n  match `Version:\\s+{{V}}`\n";

	/// <summary>E.TX1010: two lines are read and no rule matches; the extraction succeeds with no records and one warning.</summary>
	[Fact]
	public void Extract_ETX1010_NoRuleMatchesAnyLine_SucceedsWithTheWarning()
	{
		// Arrange
		TextExtractTemplate template = Compile(VERSION_TEMPLATE);

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			ExtractResult result = RunForm(template, "Router> show clock\n12:00:00\n", form);
			Assert.True(result.Succeeded, form.ToString());
			Assert.Empty(result.Records);
			Diagnostic warning = Assert.Single(result.Diagnostics);
			Assert.Equal("TX1010", warning.Code);
			Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
			Assert.Equal(0, warning.Line);
			Assert.Equal(0, warning.Column);
			Assert.Null(warning.Source);
			Assert.Equal("2 lines were read but no rule matched any of them.", warning.Message);
			Assert.Equal(Stats(2, 2, 0, 0, 0), result.Statistics);
		}
	}

	/// <summary>The message shows the number of lines read, also for many lines.</summary>
	[Fact]
	public void Extract_ManyLinesNoneMatching_MessageShowsTheNumberOfLinesRead()
	{
		// Arrange
		TextExtractTemplate template = Compile(VERSION_TEMPLATE);
		string text = string.Concat(Enumerable.Repeat("nothing here\n", 1234));

		// Act
		ExtractResult result = template.Extract(text);

		// Assert
		Assert.Equal("1234 lines were read but no rule matched any of them.", Assert.Single(result.Diagnostics).Message);
		Assert.Equal(Stats(1234, 1234, 0, 0, 0), result.Statistics);
	}

	/// <summary>The warning is formatted by <see cref="Diagnostic.ToString"/> without a position, as the line is 0.</summary>
	[Fact]
	public void ToString_OfTheWarning_HasNoPosition()
	{
		// Arrange
		TextExtractTemplate template = Compile(VERSION_TEMPLATE);

		// Act
		ExtractResult result = template.Extract("zzz\n");

		// Assert
		Assert.Equal("TX1010 Warning: 1 lines were read but no rule matched any of them.", result.Diagnostics[0].ToString());
	}

	/// <summary>Blank input has no line, so there is nothing to warn about.</summary>
	[Fact]
	public void Extract_BlankInput_HasNoWarning()
	{
		// Arrange
		TextExtractTemplate template = Compile(VERSION_TEMPLATE);

		// Act
		ExtractResult result = template.Extract(string.Empty);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(result.Diagnostics);
	}

	/// <summary>When one rule matches one line, the others being unmatched is no reason to warn.</summary>
	[Fact]
	public void Extract_OneLineMatches_HasNoWarning()
	{
		// Arrange
		TextExtractTemplate template = Compile(VERSION_TEMPLATE);

		// Act
		ExtractResult result = template.Extract("Router> show version\nVersion: 15.2\nUptime: 3 days\n");

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(result.Diagnostics);
		Assert.Equal(Stats(3, 2, 1, 1, 0), result.Statistics);
	}

	/// <summary>A rule that fires without capturing anything still counts as a match.</summary>
	[Fact]
	public void Extract_RuleFiringWithoutCaptures_IsAMatch()
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 1\nfield V `\\S+`\nstate Start\n  match `Version:\\s+{{V}}`\n  match `Router>`\n");

		// Act
		ExtractResult result = template.Extract("Router> show version\n");

		// Assert
		Assert.Empty(result.Diagnostics);
		Assert.Equal(Stats(1, 0, 1, 0, 0), result.Statistics);
	}

	/// <summary>A failed extraction reports only its error, even when no rule matched before the failure.</summary>
	[Fact]
	public void Extract_FailedRunWithoutMatches_ReportsOnlyTheError()
	{
		// Arrange
		TextExtractTemplate template = Compile(VERSION_TEMPLATE);

		// Act
		ExtractResult result = template.Extract("zzzzzzzz\n", With(ExtractLimits.Default with { MaxLineChars = 3 }));

		// Assert
		Diagnostic only = Assert.Single(result.Diagnostics);
		Assert.Equal("TX1003", only.Code);
		Assert.Equal(DiagnosticSeverity.Error, only.Severity);
	}

	/// <summary>A rule whose only effect is <c>stop</c> counts as a match, so a run that ends that way has no warning.</summary>
	[Fact]
	public void Extract_StopRuleFires_HasNoWarning()
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 1\nfield V `\\S+`\nstate Start\n  match `Version:\\s+{{V}}`\n  match `end` then stop\n");

		// Act
		ExtractResult result = template.Extract("end\n");

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(result.Diagnostics);
	}

	/// <summary>E.BOM-2: the byte-order mark is part of the first line of an extraction text, which therefore does not match.</summary>
	[Fact]
	public void Extract_EBom2_LeadingByteOrderMark_IsPartOfTheFirstLine()
	{
		AssertVectorText(
			"""
			textextract 1
			field V `\S+`
			state Start
					match `host\s+{{V}}` then emit
			""",
			"\uFEFFhost a\nhost b\n",
			"""
			{"V": "b"}
			""",
			Stats(2, 1, 1, 1, 0));
	}
}
