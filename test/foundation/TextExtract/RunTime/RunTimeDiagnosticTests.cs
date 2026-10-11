// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// Tests of the shape that all run-time diagnostics share (sections 3.10, 6.1 and 6.3): severity, position, source, message form and the
/// failure contract. One test per code TX1001 to TX1005 and TX1010 lives in its own class; this class checks the contract across them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class RunTimeDiagnosticTests
{
	private const string NUMBERS = "textextract 1\nfield N `\\d+`\nstate Start\n  match `{{N}}` then emit\n  match `bad` then abort \"boom\"\n";

	private static TemplateOptions ShortTimeout => TemplateOptions.Default with { MatchTimeout = TimeSpan.FromMilliseconds(100) };

	/// <summary>Runs one scenario per code and returns the template and its result.</summary>
	private static (TextExtractTemplate Template, ExtractResult Result) Scenario(string code)
	{
		TextExtractTemplate template;
		switch (code)
		{
			case "TX1001":
				template = Compile(NUMBERS);
				return (template, template.Extract("1\nbad\n"));
			case "TX1002":
				template = Compile(NUMBERS);
				return (template, template.Extract("1\n2\n3\n", With(ExtractLimits.Default with { MaxInputChars = 3 })));
			case "TX1003":
				template = Compile(NUMBERS);
				return (template, template.Extract("1\n222222\n", With(ExtractLimits.Default with { MaxLineChars = 3 })));
			case "TX1004":
				template = Compile(NUMBERS);
				return (template, template.Extract("1\n2\n", With(ExtractLimits.Default with { MaxRecords = 1 })));
			case "TX1005":
				template = TextExtractTemplate.ParseOrThrow(
					Fence("textextract 1\nfield X `(a|aa)+`\nstate S\n  match `{{X}}(?=b)`\n"),
					ShortTimeout);
				return (template, template.Extract(new string('a', 50) + "c\n"));
			case "TX1010":
				template = Compile(NUMBERS);
				return (template, template.Extract("zzz\n"));
			default:
				throw new ArgumentOutOfRangeException(nameof(code), code, "Unknown scenario.");
		}
	}

	/// <summary>The codes of the failing scenarios.</summary>
	public static TheoryData<string> FailureCodes => new() { "TX1001", "TX1002", "TX1003", "TX1004", "TX1005" };

	/// <summary>A failed run has exactly one error diagnostic, which is the last and the only diagnostic, with no source and column 0.</summary>
	/// <param name="code">The code the scenario produces.</param>
	[Theory]
	[MemberData(nameof(FailureCodes))]
	public void Extract_FailureScenario_HasExactlyOneErrorWhichIsLast(string code)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(code);
		(TextExtractTemplate template, ExtractResult result) = Scenario(code);

		// Act
		Diagnostic error = AssertFailure(template, result, code, result.Diagnostics[^1].Line);

		// Assert
		Assert.Single(result.Diagnostics);
		Assert.Equal(DiagnosticSeverity.Error, error.Severity);
		Assert.Equal(code, error.Code);
		Assert.False(string.IsNullOrWhiteSpace(error.Message));
		Assert.Empty(result.Records);
	}

	/// <summary>Only TX1001 and TX1005 have a failing rule line, the template line of the rule behind them; every other outcome has none.</summary>
	/// <param name="code">The code the scenario produces.</param>
	/// <param name="ruleLine">The expected template line.</param>
	[Theory]
	[InlineData("TX1001", 5)]
	[InlineData("TX1002", 0)]
	[InlineData("TX1003", 0)]
	[InlineData("TX1004", 0)]
	[InlineData("TX1005", 4)]
	[InlineData("TX1010", 0)]
	public void Extract_Scenario_FailureRuleLineIsTheLineOfTheRuleBehindTheFailure(string code, int ruleLine)
	{
		// Act
		(_, ExtractResult result) = Scenario(code);

		// Assert
		Assert.Equal(code, result.Diagnostics[^1].Code);
		Assert.Equal(ruleLine, result.FailureRuleLine);
	}

	/// <summary>Only TX1001 to TX1005 are errors; TX1010 is a warning that never changes the outcome.</summary>
	[Fact]
	public void Severity_OfRunTimeCodes_ErrorsForTheFailuresAndWarningForTX1010()
	{
		// Act
		(_, ExtractResult warned) = Scenario("TX1010");

		// Assert
		Assert.True(warned.Succeeded);
		Assert.Equal(DiagnosticSeverity.Warning, Assert.Single(warned.Diagnostics).Severity);
	}

	/// <summary>The input line of each diagnostic is the 1-based line of the failure, and 0 where no line applies.</summary>
	[Fact]
	public void Line_OfRunTimeDiagnostics_IsTheInputLineOrZero()
	{
		// Act
		(_, ExtractResult aborted) = Scenario("TX1001");
		(_, ExtractResult tooLarge) = Scenario("TX1002");
		(_, ExtractResult tooLong) = Scenario("TX1003");
		(_, ExtractResult tooMany) = Scenario("TX1004");
		(_, ExtractResult timedOut) = Scenario("TX1005");
		(_, ExtractResult warned) = Scenario("TX1010");

		// Assert
		Assert.Equal(2, aborted.Diagnostics[0].Line);
		Assert.Equal(0, tooLarge.Diagnostics[0].Line);
		Assert.Equal(2, tooLong.Diagnostics[0].Line);
		Assert.Equal(2, tooMany.Diagnostics[0].Line);
		Assert.Equal(1, timedOut.Diagnostics[0].Line);
		Assert.Equal(0, warned.Diagnostics[0].Line);
	}

	/// <summary>The column of a run-time diagnostic is always 0.</summary>
	/// <param name="code">The code the scenario produces.</param>
	[Theory]
	[InlineData("TX1001")]
	[InlineData("TX1002")]
	[InlineData("TX1003")]
	[InlineData("TX1004")]
	[InlineData("TX1005")]
	[InlineData("TX1010")]
	public void Column_OfRunTimeDiagnostics_IsAlwaysZero(string code)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(code);

		// Act
		(_, ExtractResult result) = Scenario(code);

		// Assert
		Assert.All(result.Diagnostics, static diagnostic => Assert.Equal(0, diagnostic.Column));
	}

	/// <summary><see cref="Diagnostic.ToString"/> of a run-time diagnostic shows the position as <c>line:column</c> only when the line is not 0.</summary>
	[Fact]
	public void ToString_OfRunTimeDiagnostics_ShowsThePositionOnlyWhenThereIsALine()
	{
		// Act
		(_, ExtractResult aborted) = Scenario("TX1001");
		(_, ExtractResult tooLarge) = Scenario("TX1002");

		// Assert
		Assert.Equal("TX1001 Error at 2:0: " + aborted.Diagnostics[0].Message, aborted.Diagnostics[0].ToString());
		Assert.Equal("TX1002 Error: The input exceeds 3 characters.", tooLarge.Diagnostics[0].ToString());
	}

	/// <summary>The codes of the run-time diagnostics have the names of the specification.</summary>
	[Fact]
	public void GetName_OfRunTimeCodes_IsTheNameOfTheSpecification()
	{
		// Act & Assert
		Assert.Equal("Aborted", DiagnosticCodes.GetName("TX1001"));
		Assert.Equal("InputTooLarge", DiagnosticCodes.GetName("TX1002"));
		Assert.Equal("LineTooLong", DiagnosticCodes.GetName("TX1003"));
		Assert.Equal("TooManyRecords", DiagnosticCodes.GetName("TX1004"));
		Assert.Equal("MatchTimeout", DiagnosticCodes.GetName("TX1005"));
		Assert.Equal("NoRuleMatched", DiagnosticCodes.GetName("TX1010"));
	}

	/// <summary>The codes TX1006 to TX1009 are not assigned.</summary>
	/// <param name="code">The code.</param>
	[Theory]
	[InlineData("TX1006")]
	[InlineData("TX1007")]
	[InlineData("TX1008")]
	[InlineData("TX1009")]
	public void GetName_OfUnassignedRunTimeCodes_IsNull(string code)
	{
		// Act & Assert
		Assert.Null(DiagnosticCodes.GetName(code));
	}

	/// <summary>The statistics of a failed run describe the work done up to the failure, a row emitted before it counting although it is not returned.</summary>
	/// <param name="code">The code the scenario produces.</param>
	/// <param name="linesRead">The expected lines read.</param>
	/// <param name="linesUnmatched">The expected lines unmatched.</param>
	/// <param name="ruleMatches">The expected rule matches.</param>
	/// <param name="recordsEmitted">The expected rows emitted.</param>
	[Theory]
	[InlineData("TX1001", 2, 0, 2, 1)]
	[InlineData("TX1002", 0, 0, 0, 0)]
	[InlineData("TX1003", 1, 0, 1, 1)]
	[InlineData("TX1004", 2, 0, 2, 1)]
	[InlineData("TX1005", 1, 0, 0, 0)]
	public void Extract_FailureScenario_StatisticsDescribeTheWorkDone(string code, int linesRead, int linesUnmatched, int ruleMatches, int recordsEmitted)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(code);

		// Act
		(_, ExtractResult result) = Scenario(code);

		// Assert
		Assert.False(result.Succeeded);
		Assert.Empty(result.Records);
		Assert.Equal(Stats(linesRead, linesUnmatched, ruleMatches, recordsEmitted, 0), result.Statistics);
	}

	/// <summary>The failing scenarios give the same diagnostics on every call: no clock, randomness or global setting is consulted.</summary>
	/// <param name="code">The code the scenario produces.</param>
	[Theory]
	[MemberData(nameof(FailureCodes))]
	public void Extract_FailureScenarioTwice_GivesTheSameDiagnostics(string code)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(code);

		// Act
		(_, ExtractResult first) = Scenario(code);
		(_, ExtractResult second) = Scenario(code);

		// Assert
		AssertSameResult(first, second);
	}
}
