// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Shared;
using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Shared.DiagnosticFormat;
using static GoldBull.TextExtract.Shared.FormRuns;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Sets;

public sealed partial class SetReaderTests
{
	/// <summary>A line over <c>MaxLineChars</c> ends the reading: the lines after it stay in the reader and the first template reports it, without its length.</summary>
	/// <param name="asynchronous">Whether the asynchronous form is used.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Extract_LineOverTheLineLimit_EndsTheReadingAndTheFirstTemplateReportsIt(bool asynchronous)
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID, KEYED_ID_TAG], ["first", "second"]);
		using ObservedReader reader = new("11\ntoolongline\n33\n");

		// Act
		ExtractResult result = Read(set, reader, asynchronous, With(ExtractLimits.Default with { MaxLineChars = 5 }));

		// Assert
		AssertFailed(set, result, ["TX1003 2:0 (Source first)"], Stats(1, 0, 1, 1, 0));
		Assert.Equal("Input line 2 has more than 5 characters; the limit is 5.", result.Diagnostics[0].Message);
		Assert.Equal(2, reader.LinesReturned);
		Assert.Equal("33\n", reader.ReadToEnd());
		Assert.False(reader.IsDisposed);
	}

	/// <summary>A line over the line limit that is the first line fails the first template there with nothing read.</summary>
	/// <param name="asynchronous">Whether the asynchronous form is used.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Extract_FirstLineOverTheLineLimit_FailsAtLineOne(bool asynchronous)
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID, KEYED_ID_TAG], ["first", "second"]);
		using ObservedReader reader = new("toolongline\n11\n");

		// Act
		ExtractResult result = Read(set, reader, asynchronous, With(ExtractLimits.Default with { MaxLineChars = 5 }));

		// Assert
		AssertFailed(set, result, ["TX1003 1:0 (Source first)"], Stats(0, 0, 0, 0, 0));
		Assert.Equal("Input line 1 has more than 5 characters; the limit is 5.", result.Diagnostics[0].Message);
	}

	/// <summary>
	/// A line over both limits is refused as a template refuses it: by the input limit when what is left of it after the one
	/// character counted for the terminator is not larger than the line limit, with no source and no template run, and by the line
	/// limit otherwise.
	/// </summary>
	/// <param name="maxInputChars">The input limit; the first line takes three of it.</param>
	/// <param name="diagnostic">The expected diagnostic.</param>
	/// <param name="linesRead">The lines that the first template examined.</param>
	[Theory]
	[InlineData(9, "TX1002 2:0", 0)]
	[InlineData(10, "TX1003 2:0 (Source first)", 1)]
	public void Extract_LineOverBothLimits_IsRefusedByTheLimitThatItCrossesFirst(int maxInputChars, string diagnostic, int linesRead)
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID, KEYED_ID_TAG], ["first", "second"]);
		ExtractOptions options = With(ExtractLimits.Default with { MaxInputChars = maxInputChars, MaxLineChars = 5 });

		// Act & Assert
		EveryForm(
			set,
			"11\ntoolongline\n33\n",
			ReaderForms(),
			result => AssertFailed(set, result, [diagnostic], Stats(linesRead, 0, linesRead, linesRead, 0)),
			options);
	}

	/// <summary>
	/// A template that fails before the line over the limit never reaches it, so the set keeps that failure, as with the same text
	/// as a string.
	/// </summary>
	/// <param name="template">The first template.</param>
	/// <param name="maxRecords">The record limit.</param>
	/// <param name="code">The expected code.</param>
	[Theory]
	[InlineData(KEYED_ID_ABORTING, 100, "TX1001")]
	[InlineData(KEYED_ID_STOPPING, 1, "TX1004")]
	public void Extract_ATemplateThatFailsBeforeTheLineOverTheLineLimit_KeepsItsFailure(string template, int maxRecords, string code)
	{
		// Arrange
		TemplateSet set = CreateSet([template, KEYED_ID_TAG], ["first", "second"]);
		const string TEXT = "1\n2\ntoolongline\n";
		ExtractOptions options = With(ExtractLimits.Default with { MaxLineChars = 5, MaxRecords = maxRecords });
		ExtractResult fromString = set.Extract(TEXT, options);

		// Act & Assert
		EveryForm(
			set,
			TEXT,
			ReaderForms(),
			result =>
			{
				Assert.Equal(code, Assert.Single(result.Diagnostics).Code);
				Assert.Equal(2, result.Diagnostics[0].Line);
				Assert.Equal(fromString.FailureRuleLine, result.FailureRuleLine);
				AssertSameResult(fromString, result);
			},
			options);
	}

	/// <summary>A <c>finish</c> rule before the line over the limit ends each template there, so the set succeeds.</summary>
	/// <param name="asynchronous">Whether the asynchronous form is used.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Extract_EveryTemplateFinishesBeforeTheLineOverTheLineLimit_Succeeds(bool asynchronous)
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID_FINISHING, KEYED_ID_FINISHING], ["first", "second"]);
		const string TEXT = "1\nend\ntoolongline\n";
		ExtractOptions options = With(ExtractLimits.Default with { MaxLineChars = 5 });
		using ObservedReader reader = new(TEXT);

		// Act
		ExtractResult result = Read(set, reader, asynchronous, options);

		// Assert
		AssertSucceeded(result, "{\"ID\": \"1\"}", [], Stats(4, 0, 4, 2, 0));
		AssertSameResult(set.Extract(TEXT, options), result);
	}

	/// <summary>Templates that stop before the line over the limit never reach it, so the set succeeds, as with the same text as a string.</summary>
	/// <param name="asynchronous">Whether the asynchronous form is used.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Extract_EveryTemplateStopsBeforeTheLineOverTheLineLimit_Succeeds(bool asynchronous)
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID_STOPPING, KEYED_ID_TAG_STOPPING], ["first", "second"]);
		const string TEXT = "1\nend\ntoolongline\n";
		ExtractOptions options = With(ExtractLimits.Default with { MaxLineChars = 5 });
		using ObservedReader reader = new(TEXT);

		// Act
		ExtractResult result = Read(set, reader, asynchronous, options);

		// Assert
		AssertSucceeded(result, "{\"ID\": \"1\", \"TAG\": \"\"}", [], Stats(4, 0, 4, 2, 0));
		AssertSameResult(set.Extract(TEXT, options), result);
	}

	/// <summary>The first template stops before the line over the limit and the second reaches it: the second one fails the set.</summary>
	/// <param name="asynchronous">Whether the asynchronous form is used.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Extract_ALaterTemplateReachesTheLineOverTheLineLimit_FailsWithItsSource(bool asynchronous)
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID_STOPPING, KEYED_ID_TAG], ["first", "second"]);
		using ObservedReader reader = new("1\nend\ntoolongline\n");

		// Act
		ExtractResult result = Read(set, reader, asynchronous, With(ExtractLimits.Default with { MaxLineChars = 5 }));

		// Assert
		AssertFailed(set, result, ["TX1003 3:0 (Source second)"], Stats(4, 1, 3, 2, 0));
		Assert.Equal("Input line 3 has more than 5 characters; the limit is 5.", result.Diagnostics[0].Message);
	}
}
