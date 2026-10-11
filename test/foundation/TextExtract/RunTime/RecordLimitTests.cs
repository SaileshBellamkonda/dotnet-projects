// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// Tests of the run-time diagnostic TX1004 (TooManyRecords) and of <c>MaxRecords</c> (sections 6.3 and 7.3), with the vectors D.18,
/// E.TX1004.a and E.TX1004.b and the boundaries of the limit.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class RecordLimitTests
{
	private const string NUMBERS = "textextract 1\nfield N `\\d+`\nstate Start\n  match `{{N}}` then emit\n";

	/// <summary>D.18: a limit fails the extraction; the record already emitted is counted but not returned.</summary>
	[Fact]
	public void Extract_D18_MaxRecordsOne_FailsAtTheSecondEmit()
	{
		AssertFailureVector(
			"""
			textextract 1

			field N  `\d+`

			state Start
					match `n\s+{{N}}` then emit
			""",
			"n 1\nn 2\n",
			"TX1004",
			2,
			"More than 1 records were produced.",
			Stats(2, 0, 2, 1, 0),
			With(ExtractLimits.Default with { MaxRecords = 1 }));
	}

	/// <summary>E.TX1004.a: the second <c>emit</c> would add record number 2, so the run fails.</summary>
	[Fact]
	public void Extract_ETX1004a_SecondEmitBeyondTheLimit_FailsOnThatLine()
	{
		AssertFailureVector(
			NUMBERS,
			"1\n2\n",
			"TX1004",
			2,
			"More than 1 records were produced.",
			Stats(2, 0, 2, 1, 0),
			With(ExtractLimits.Default with { MaxRecords = 1 }));
	}

	/// <summary>E.TX1004.b: the record that the end-of-input handling would add is the third, and its line is 0.</summary>
	[Fact]
	public void Extract_ETX1004b_RecordOfTheEndOfInputHandling_HasLineZero()
	{
		AssertFailureVector(
			"""
			textextract 1
			field N `\d+`
			state Start
					match `n\s+{{N}}` then emit
					match `v\s+{{N}}`
			""",
			"n 1\nn 2\nv 3\n",
			"TX1004",
			0,
			"More than 2 records were produced.",
			Stats(3, 0, 3, 2, 0),
			With(ExtractLimits.Default with { MaxRecords = 2 }));
	}

	/// <summary>The boundary: as many records as the limit pass, one more fails at the line of that record.</summary>
	/// <param name="limit">The limit.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(10)]
	public void Extract_RecordsAtTheLimit_PassAndOneMoreFails(int limit)
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		ExtractOptions options = With(ExtractLimits.Default with { MaxRecords = limit });
		string atLimit = string.Concat(Enumerable.Repeat("7\n", limit));
		string beyond = string.Concat(Enumerable.Repeat("7\n", limit + 1));

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			ExtractResult passed = RunForm(template, atLimit, form, options);
			Assert.True(passed.Succeeded, form.ToString());
			Assert.Equal(limit, passed.Records.Count);
			Assert.Equal(Stats(limit, 0, limit, limit, 0), passed.Statistics);

			ExtractResult failed = RunForm(template, beyond, form, options);
			AssertFailure(template, failed, "TX1004", limit + 1, "More than " + Inv(limit) + " records were produced.");
			Assert.Equal(Stats(limit + 1, 0, limit + 1, limit, 0), failed.Statistics);
		}
	}

	/// <summary>The record added by the end-of-input handling counts towards the limit like any other: it passes at the limit.</summary>
	[Fact]
	public void Extract_EndOfInputRecordExactlyAtTheLimit_Passes()
	{
		AssertVector(
			"""
			textextract 1
			field N `\d+`
			state Start
					match `n\s+{{N}}` then emit
					match `v\s+{{N}}`
			""",
			"""
			n 1
			v 3
			""",
			"""
			{"N": "1"}
			{"N": "3"}
			""",
			Stats(2, 0, 2, 2, 0),
			With(ExtractLimits.Default with { MaxRecords = 2 }));
	}

	/// <summary>An <c>emit</c> that is suppressed or finds no content adds no record, so it never exceeds the limit.</summary>
	[Fact]
	public void Extract_SuppressedAndEmptyEmitsAtTheLimit_DoNotFail()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`  required
			field B  `\S+`

			state Start
					match `a\s+{{A}}`
					match `b\s+{{B}}`
					match `go` then emit
			""",
			"""
			a 1
			go
			go
			b 2
			go
			go
			""",
			"""
			{"A": "1", "B": ""}
			""",
			Stats(6, 0, 6, 1, 1),
			With(ExtractLimits.Default with { MaxRecords = 1 }));
	}

	/// <summary>The default limit is 100,000 records.</summary>
	[Fact]
	public void Extract_DefaultLimit_Is100000Records()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		string atLimit = string.Concat(Enumerable.Repeat("1\n", 100_000));

		// Act
		ExtractResult passed = template.Extract(atLimit);
		ExtractResult failed = template.Extract(atLimit + "1\n");

		// Assert
		Assert.True(passed.Succeeded);
		Assert.Equal(100_000, passed.Records.Count);
		AssertFailure(template, failed, "TX1004", 100_001, "More than 100000 records were produced.");
		Assert.Equal(Stats(100_001, 0, 100_001, 100_000, 0), failed.Statistics);
	}

	/// <summary>A failed run reads no further: a reader stops at the line whose <c>emit</c> exceeded the limit.</summary>
	[Fact]
	public void Extract_RecordLimitWithAReader_StopsReadingAtTheFailingLine()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		using ObservedReader reader = new("1\n2\n3\n4\n");

		// Act
		ExtractResult result = template.Extract(reader, With(ExtractLimits.Default with { MaxRecords = 2 }));

		// Assert
		AssertFailure(template, result, "TX1004", 3);
		Assert.Equal(3, reader.LinesReturned);
		Assert.Equal("4\n", reader.ReadToEnd());
	}

	/// <summary>The records emitted before the failure are not returned, whatever the form.</summary>
	[Fact]
	public void Extract_RecordLimit_FailedRunReturnsNoRecords()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		ExtractOptions options = With(ExtractLimits.Default with { MaxRecords = 2 });

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			ExtractResult result = RunForm(template, "1\n2\n3\n", form, options);
			Assert.False(result.Succeeded);
			Assert.Empty(result.Records);
			Assert.Equal(["N"], result.FieldNames.ToArray());
		}
	}
}
