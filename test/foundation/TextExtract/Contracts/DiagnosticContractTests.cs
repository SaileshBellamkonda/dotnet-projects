// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Contracts;

/// <summary>
/// Tests of the equality and <c>ToString</c> contracts of <see cref="Diagnostic"/> and of the value types of results
/// (<see cref="ExtractStatistics"/>, <see cref="ExtractRecord"/>, <see cref="FieldValue"/>) as they come out of template sets, catalogs
/// and libraries (sections 8.1, 8.2 and 8.3): structural equality, hash codes that agree with it, and the text of <c>ToString</c> with the
/// source in front, the position left out when the line is 0, and the position printed as <c>line:column</c> otherwise.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class DiagnosticContractTests
{
	/// <summary>The example of section 8.2 of the TextExtract specification: a run-time diagnostic of a set, with the source, the code, the severity, the position and the message.</summary>
	[Fact]
	public void ToString_RunTimeDiagnosticOfASet_FollowsTheExampleOfTheSpecification()
	{
		// Arrange
		TemplateSet set = TemplateSet.Create("set", [Compile(KEYED_ID_NAME), Compile(KEYED_ID_IP_ABORTING)], ["first", "second"]).Set!;

		// Act
		ExtractResult result = set.Extract("1 a\nx\n");

		// Assert
		Assert.Equal(
			"second: TX1001 Error at 2:0: Extraction aborted by the rule at template line 6 in state 'Start' (boom): input line 2 is 'x'.",
			result.Diagnostics[^1].ToString());
	}

	/// <summary>The examples of section 8.2 for a diagnostic of a set at position 0:0: the part with the position is left out.</summary>
	[Fact]
	public void ToString_DiagnosticOfASetCreation_LeavesThePositionOut()
	{
		// Act
		TemplateSetResult unkeyed = TemplateSet.Create("set", [Compile(KEYED_ID_NAME), Compile(UNKEYED_CODE_IP)], ["first", "second"]);
		TemplateSetResult empty = TemplateSet.Create("set", []);
		TemplateSetResult unnamed = TemplateSet.Create("set", [Compile(UNKEYED_CODE_NAME), Compile(KEYED_ID_NAME)]);

		// Assert
		Assert.Equal(
			"second: TX2002 Error: Template 'second' declares no key field, but sets of several templates join their rows on key fields.",
			unkeyed.Diagnostics[0].ToString());
		Assert.Equal("TX2001 Error: A template set needs at least one template.", empty.Diagnostics[0].ToString());
		Assert.Equal(
			"TX2002 Error: Template '#1' declares no key field, but sets of several templates join their rows on key fields.",
			unnamed.Diagnostics[0].ToString());
	}

	/// <summary>The severity is written as its name: <c>Info</c>, <c>Warning</c>, <c>Error</c>.</summary>
	[Fact]
	public void ToString_Severity_IsWrittenAsItsName()
	{
		// Act & Assert
		Assert.Equal("TX9999 Info: m", new Diagnostic("TX9999", DiagnosticSeverity.Info, "m", 0, 0).ToString());
		Assert.Equal("TX9999 Warning: m", new Diagnostic("TX9999", DiagnosticSeverity.Warning, "m", 0, 0).ToString());
		Assert.Equal("TX9999 Error: m", new Diagnostic("TX9999", DiagnosticSeverity.Error, "m", 0, 0).ToString());
	}

	/// <summary>The position is <c>at Line:Column</c> whenever the line is not 0, so a column of 0 prints as <c>2:0</c>, and a line of 0 hides a column too.</summary>
	[Fact]
	public void ToString_Position_IsPrintedOnlyWhenTheLineIsNotZero()
	{
		// Act & Assert
		Assert.Equal("TX9999 Error at 2:0: m", new Diagnostic("TX9999", DiagnosticSeverity.Error, "m", 2, 0).ToString());
		Assert.Equal("TX9999 Error at 12:34: m", new Diagnostic("TX9999", DiagnosticSeverity.Error, "m", 12, 34).ToString());
		Assert.Equal("TX9999 Error: m", new Diagnostic("TX9999", DiagnosticSeverity.Error, "m", 0, 7).ToString());
		Assert.Equal("src: TX9999 Warning at 1:1: m", new Diagnostic("TX9999", DiagnosticSeverity.Warning, "m", 1, 1, "src").ToString());
	}

	/// <summary>The source is printed when it is not null, and the empty text is a source (the line then starts with a colon).</summary>
	[Fact]
	public void ToString_Source_IsPrintedWhenNotNull()
	{
		// Act & Assert
		Assert.Equal("TX9999 Error: m", new Diagnostic("TX9999", DiagnosticSeverity.Error, "m", 0, 0, null).ToString());
		Assert.Equal(": TX9999 Error: m", new Diagnostic("TX9999", DiagnosticSeverity.Error, "m", 0, 0, string.Empty).ToString());
		Assert.Equal("a b: TX9999 Error: m", new Diagnostic("TX9999", DiagnosticSeverity.Error, "m", 0, 0, "a b").ToString());
	}

	/// <summary>Diagnostics are equal when all members are equal, and each member counts, the source included (null is not the empty text).</summary>
	[Fact]
	public void Equals_Diagnostics_AreStructural()
	{
		// Arrange
		Diagnostic baseline = new("TX2002", DiagnosticSeverity.Error, "m", 3, 4, "src");

		// Act & Assert
		Assert.Equal(baseline, new Diagnostic("TX2002", DiagnosticSeverity.Error, "m", 3, 4, "src"));
		Assert.True(baseline == new Diagnostic("TX2002", DiagnosticSeverity.Error, "m", 3, 4, "src"));
		Assert.False(baseline != new Diagnostic("TX2002", DiagnosticSeverity.Error, "m", 3, 4, "src"));
		Assert.NotEqual(baseline, baseline with { Code = "TX2003" });
		Assert.NotEqual(baseline, baseline with { Severity = DiagnosticSeverity.Warning });
		Assert.NotEqual(baseline, baseline with { Message = "n" });
		Assert.NotEqual(baseline, baseline with { Line = 4 });
		Assert.NotEqual(baseline, baseline with { Column = 5 });
		Assert.NotEqual(baseline, baseline with { Source = "other" });
		Assert.NotEqual(baseline, baseline with { Source = null });
		Assert.NotEqual(baseline with { Source = null }, baseline with { Source = string.Empty });
		Assert.True(baseline != (baseline with { Line = 9 }));
	}

	/// <summary>Equal diagnostics have equal hash codes, so they work as keys.</summary>
	[Fact]
	public void GetHashCode_EqualDiagnostics_HaveEqualHashCodes()
	{
		// Arrange
		Diagnostic first = new("TX2002", DiagnosticSeverity.Error, "m", 3, 4, "src");
		Diagnostic second = new("TX2002", DiagnosticSeverity.Error, "m", 3, 4, new string("src".ToCharArray()));

		// Act
		HashSet<Diagnostic> set = [first];

		// Assert
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
		Assert.Contains(second, set);
		Assert.DoesNotContain(first with { Line = 5 }, set);
	}

	/// <summary>The same problem found by two separate runs gives equal diagnostics, as the set diagnostics of two creations do.</summary>
	[Fact]
	public void Equals_DiagnosticsFromSeparateRuns_AreEqual()
	{
		// Act
		TemplateSetResult first = TemplateSet.Create("set", [Compile(KEYED_ID_NAME), Compile(KEYED_ID_SLOT)], ["a", "b"]);
		TemplateSetResult second = TemplateSet.Create("other", [Compile(KEYED_ID_NAME), Compile(KEYED_ID_SLOT)], ["a", "b"]);
		CatalogParseResult catalogA = TemplateCatalog.Parse("catalog 2\n");
		CatalogParseResult catalogB = TemplateCatalog.Parse("catalog 2\n");

		// Assert
		Assert.Equal(first.Diagnostics.ToArray(), second.Diagnostics.ToArray());
		Assert.Equal(catalogA.Diagnostics.ToArray(), catalogB.Diagnostics.ToArray());
		Assert.NotEqual(first.Diagnostics[0], catalogA.Diagnostics[0]);
	}

	/// <summary>A diagnostic taken out of an object is a copy: nothing done to it changes the diagnostics the object keeps.</summary>
	[Fact]
	public void Diagnostic_IsAValue_NoChangeToACopyReachesTheOriginal()
	{
		// Arrange
		TemplateSetResult result = TemplateSet.Create("set", []);
		Diagnostic copy = result.Diagnostics[0];

		// Act
		Diagnostic changed = copy with { Message = "changed", Source = "elsewhere" };

		// Assert
		Assert.Equal("A template set needs at least one template.", result.Diagnostics[0].Message);
		Assert.Null(result.Diagnostics[0].Source);
		Assert.Equal("changed", changed.Message);
	}

	/// <summary>The statistics of a set result compare by value with statistics built by hand.</summary>
	[Fact]
	public void Equals_StatisticsOfASetResult_CompareByValue()
	{
		// Arrange
		TemplateSet set = TemplateSet.Create("set", [Compile(HOSTS), Compile(ADDRESSES)]).Set!;

		// Act
		ExtractResult first = set.Extract(Fence(HOSTS_AND_ADDRESSES_TEXT));
		ExtractResult second = set.Extract(Fence(HOSTS_AND_ADDRESSES_TEXT));

		// Assert
		Assert.Equal(first.Statistics, second.Statistics);
		Assert.Equal(new ExtractStatistics(12, 6, 6, 6, 0), first.Statistics);
		Assert.True(first.Statistics == second.Statistics);
		Assert.Equal(first.Statistics.GetHashCode(), second.Statistics.GetHashCode());
		(long lines, long unmatched, long matches, long emitted, long suppressed) = first.Statistics;
		Assert.Equal((12L, 6L, 6L, 6L, 0L), (lines, unmatched, matches, emitted, suppressed));
	}

	/// <summary>The records of a set result are equal to the records of another run of the same set, and not to a record with another value or other names.</summary>
	[Fact]
	public void Equals_RecordsOfASetResult_CompareByNamesAndValues()
	{
		// Arrange
		TemplateSet set = TemplateSet.Create("set", [Compile(HOSTS), Compile(ADDRESSES)]).Set!;

		// Act
		ExtractResult first = set.Extract(Fence(HOSTS_AND_ADDRESSES_TEXT));
		ExtractResult second = set.Extract(Fence(HOSTS_AND_ADDRESSES_TEXT));

		// Assert
		Assert.Equal(first.Records[0], second.Records[0]);
		Assert.Equal(first.Records[0].GetHashCode(), second.Records[0].GetHashCode());
		Assert.NotEqual(first.Records[0], first.Records[1]);
		Assert.NotEqual(first.Records[0], first.Records[2]);
		Assert.False(first.Records[0].Equals((object?)null));
		Assert.False(first.Records[0].Equals(new object()));
		Assert.True(first.Records[0].Equals((object)second.Records[0]));
		Assert.NotEqual(first.Records[0].ToString(), first.Records[1].ToString());
		Assert.Contains("NAME", first.Records[0].ToString(), StringComparison.Ordinal);
	}

	/// <summary>The cell of a collect column that has no partner (the empty text) is not equal to the cell of a row that has one (a list).</summary>
	[Fact]
	public void Equals_CellsOfASetResult_DistinguishTextFromList()
	{
		// Arrange
		TemplateSet set = TemplateSet.Create("set", [Compile(HOSTS), Compile(ADDRESSES)]).Set!;

		// Act
		ExtractResult result = set.Extract(Fence(HOSTS_AND_ADDRESSES_TEXT));

		// Assert
		Assert.NotEqual(result.Records[0]["IP"], result.Records[1]["IP"]);
		Assert.Equal(result.Records[0]["IP"], result.Records[2]["IP"]);
		Assert.Equal(FieldValue.FromText(string.Empty), result.Records[1]["IP"]);
		Assert.Equal(string.Empty, result.Records[1]["IP"].ToString());
	}
}
