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

/// <summary>
/// Tests of how a template set reads a <see cref="TextReader"/> (sections 3.11, 7.3 and 8.6): a set of several templates reads the
/// lines of the reader first, counting each line as its length plus one, and stops at the first line over <c>MaxInputChars</c> or
/// <c>MaxLineChars</c>; a set of one template streams the reader like the template itself; neither disposes the reader. The vectors
/// E.SETRUN-3 to E.SETRUN-5.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "Test code: xUnit1030 forbids ConfigureAwait(false) in test methods.")]
public sealed class SetReaderTests
{
	private const string FIVE_NUMBERS = "11\n22\n33\n44\n55\n";

	/// <summary>Key <c>ID</c>; the line <c>end</c> stops the template.</summary>
	private const string KEYED_ID_STOPPING = """
		textextract 1
		field ID `\d+` key
		state Start
				match `end` then stop
				match `{{ID}}` then emit
		""";

	/// <summary>Key <c>ID</c>, field <c>TAG</c>; the line <c>end</c> stops the template.</summary>
	private const string KEYED_ID_TAG_STOPPING = """
		textextract 1
		field ID `\d+` key
		field TAG `\S*`
		state Start
				match `end` then stop
				match `{{ID}}\s*{{TAG}}` then emit
		""";

	/// <summary>Key <c>ID</c>; the line <c>2</c> aborts the template.</summary>
	private const string KEYED_ID_ABORTING = """
		textextract 1
		field ID `\d+` key
		state Start
				match `2` then abort
				match `{{ID}}` then emit
		""";

	/// <summary>Key <c>ID</c>; the line <c>end</c> finishes the template.</summary>
	private const string KEYED_ID_FINISHING = """
		textextract 1
		field ID `\d+` key
		state Start
				match `end` then finish
				match `{{ID}}` then emit
		""";

	private static TemplateSet CreateSet(string[] templates, string[]? names)
	{
		TextExtractTemplate[] compiled = [.. templates.Select(static text => Compile(text))];
		TemplateSetResult created = TemplateSet.Create("set", compiled, names);
		Assert.True(created.Succeeded, "The set was not created: " + Describe(created.Diagnostics));
		Assert.NotNull(created.Set);
		return created.Set;
	}

	private static ExtractResult Read(TemplateSet extractor, TextReader reader, bool asynchronous, ExtractOptions? options = null)
	{
		return asynchronous ? RunAsync(extractor, reader, options) : extractor.Extract(reader, options);
	}

	private static ExtractOptions InputLimit(int maxInputChars)
	{
		return With(ExtractLimits.Default with { MaxInputChars = maxInputChars });
	}

	/// <summary>E.SETRUN-3: a set of two templates reads the reader up to the line that exceeds the count, fails with that line and no source, and no template has run.</summary>
	/// <param name="asynchronous">Whether the asynchronous form is used.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Extract_ESetrun3_ReaderOverTheLimit_FailsAtTheLineThatExceedsTheCount(bool asynchronous)
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID, KEYED_ID_TAG], ["first", "second"]);
		using ObservedReader reader = new(FIVE_NUMBERS);

		// Act
		ExtractResult result = Read(set, reader, asynchronous, InputLimit(10));

		// Assert
		AssertFailed(set, result, ["TX1002 4:0"], Stats(0, 0, 0, 0, 0));
		Assert.Equal("The input exceeds 10 characters.", result.Diagnostics[0].Message);
		Assert.Null(result.Diagnostics[0].Source);
		Assert.Equal(4, reader.LinesReturned);
		Assert.Equal("55\n", reader.ReadToEnd());
		Assert.False(reader.IsDisposed);
	}

	/// <summary>E.SETRUN-3 through the other reader forms: the same result, whatever the way the reader delivers its text.</summary>
	[Fact]
	public void Extract_ESetrun3_EveryReaderForm_GivesTheSameFailure()
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID, KEYED_ID_TAG], ["first", "second"]);

		// Act & Assert
		EveryForm(
			set,
			FIVE_NUMBERS,
			ReaderForms(),
			result => AssertFailed(set, result, ["TX1002 4:0"], Stats(0, 0, 0, 0, 0)),
			InputLimit(10));
	}

	/// <summary>E.SETRUN-4: a set of one template streams the reader like the template: three lines are examined, the fourth fails, the diagnostic names the template.</summary>
	/// <param name="asynchronous">Whether the asynchronous form is used.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Extract_ESetrun4_SetOfOneTemplate_StreamsTheReaderAndNamesTheTemplate(bool asynchronous)
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID], ["only"]);
		using ObservedReader reader = new(FIVE_NUMBERS);

		// Act
		ExtractResult result = Read(set, reader, asynchronous, InputLimit(10));

		// Assert
		AssertFailed(set, result, ["TX1002 4:0 (Source only)"], Stats(3, 0, 3, 3, 0));
		Assert.Equal("The input exceeds 10 characters.", result.Diagnostics[0].Message);
		Assert.Equal(4, reader.LinesReturned);
		Assert.Equal("55\n", reader.ReadToEnd());
		Assert.False(reader.IsDisposed);
	}

	/// <summary>E.SETRUN-4 through every reader form.</summary>
	[Fact]
	public void Extract_ESetrun4_EveryReaderForm_GivesTheSameFailure()
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID], ["only"]);

		// Act & Assert
		EveryForm(
			set,
			FIVE_NUMBERS,
			ReaderForms(),
			result => AssertFailed(set, result, ["TX1002 4:0 (Source only)"], Stats(3, 0, 3, 3, 0)),
			InputLimit(10));
	}

	/// <summary>E.SETRUN-5: the same input as a string (or span) fails before the first line, with line 0, and the first template reports it.</summary>
	[Fact]
	public void Extract_ESetrun5_StringOverTheLimit_FailsBeforeTheFirstLine()
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID, KEYED_ID_TAG], ["first", "second"]);

		// Act & Assert
		EveryForm(
			set,
			FIVE_NUMBERS,
			StringForms(),
			result =>
			{
				AssertFailed(set, result, ["TX1002 0:0 (Source first)"], Stats(0, 0, 0, 0, 0));
				Assert.Equal("The input exceeds 10 characters.", result.Diagnostics[0].Message);
			},
			InputLimit(10));
	}

	/// <summary>The count of a reader is the length of each line plus one: a text of exactly the limit with a final terminator passes as a string and as a reader.</summary>
	[Fact]
	public void Extract_TextOfExactlyTheLimitWithFinalTerminator_PassesInEveryForm()
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID, KEYED_ID_TAG], ["first", "second"]);

		// Act & Assert
		EveryForm(
			set,
			"1234\n5678\n",
			AllForms(),
			result => AssertSucceeded(result, "{\"ID\": \"1234\", \"TAG\": \"\"}\n{\"ID\": \"5678\", \"TAG\": \"\"}", []),
			InputLimit(10));
	}

	/// <summary>A text of exactly the limit without a final terminator passes as a string and fails as a reader, which assumes a terminator (E.TX1002.c, E.TX1002.d for sets).</summary>
	[Fact]
	public void Extract_TextOfExactlyTheLimitWithoutFinalTerminator_PassesAsStringAndFailsAsReader()
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID, KEYED_ID_TAG], ["first", "second"]);
		const string TEXT = "1234\n56789";

		// Act & Assert
		EveryForm(
			set,
			TEXT,
			StringForms(),
			result => Assert.True(result.Succeeded, Describe(result.Diagnostics)),
			InputLimit(10));
		EveryForm(
			set,
			TEXT,
			ReaderForms(),
			result => AssertFailed(set, result, ["TX1002 2:0"], Stats(0, 0, 0, 0, 0)),
			InputLimit(10));
	}

	/// <summary>The count of a reader sees one character for a CR LF terminator: a text that is over the limit as a string passes as a reader.</summary>
	[Fact]
	public void Extract_CrLfText_IsCountedWithOneCharacterPerTerminatorByAReader()
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID, KEYED_ID_TAG], ["first", "second"]);
		const string TEXT = "12\r\n34\r\n";

		// Act & Assert
		EveryForm(
			set,
			TEXT,
			StringForms(),
			result => AssertFailed(set, result, ["TX1002 0:0 (Source first)"], Stats(0, 0, 0, 0, 0)),
			InputLimit(7));
		EveryForm(
			set,
			TEXT,
			ReaderForms(),
			result => Assert.True(result.Succeeded, Describe(result.Diagnostics)),
			InputLimit(7));
	}

	/// <summary>A set of several templates reads the reader to its end exactly once, and does not dispose it.</summary>
	/// <param name="asynchronous">Whether the asynchronous form is used.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Extract_SeveralTemplates_ReadTheReaderOnceToItsEndWithoutDisposingIt(bool asynchronous)
	{
		// Arrange
		TemplateSet set = CreateSet([HOSTS, ADDRESSES], ["hosts", "addresses"]);
		using ObservedReader reader = new(Fence(HOSTS_AND_ADDRESSES_TEXT));

		// Act
		ExtractResult result = Read(set, reader, asynchronous);

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		Assert.Equal(3, result.Records.Count);
		Assert.Equal(6, reader.LinesReturned);
		Assert.Equal(string.Empty, reader.ReadToEnd());
		Assert.False(reader.IsDisposed);
	}

	/// <summary>A set of one template reads the reader to its end, like the template, and does not dispose it.</summary>
	/// <param name="asynchronous">Whether the asynchronous form is used.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Extract_SetOfOneTemplate_ReadsTheReaderToItsEndWithoutDisposingIt(bool asynchronous)
	{
		// Arrange
		TemplateSet set = CreateSet([HOSTS], ["hosts"]);
		using ObservedReader reader = new(Fence(HOSTS_AND_ADDRESSES_TEXT));

		// Act
		ExtractResult result = Read(set, reader, asynchronous);

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		Assert.Equal(6, reader.LinesReturned);
		Assert.Equal(string.Empty, reader.ReadToEnd());
		Assert.False(reader.IsDisposed);
	}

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

	/// <summary>An empty line is a line: a reader of one empty line gives each template one line read, in every form.</summary>
	[Fact]
	public void Extract_ReaderOfOneEmptyLine_IsOneLineForEveryTemplate()
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID, KEYED_ID_TAG], ["first", "second"]);

		// Act & Assert
		EveryForm(
			set,
			"\n",
			AllForms(),
			result => AssertSucceeded(result, string.Empty, ["TX1010 0:0 (Source first)", "TX1010 0:0 (Source second)"], Stats(2, 2, 0, 0, 0)));
	}

	/// <summary>An empty reader has no line: nothing is read, nothing is reported.</summary>
	[Fact]
	public void Extract_EmptyReader_HasNoLine()
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID, KEYED_ID_TAG], ["first", "second"]);

		// Act & Assert
		EveryForm(
			set,
			string.Empty,
			ReaderForms(),
			result => AssertSucceeded(result, string.Empty, [], Stats(0, 0, 0, 0, 0)));
	}

	/// <summary><c>ExtractAsync</c> reads through <c>ReadAsync(Memory{char}, CancellationToken)</c> and hands it its token, for a set of several templates and for a set of one.</summary>
	/// <param name="templateCount">The number of templates of the set.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public async Task ExtractAsync_Reader_IsReadThroughReadAsyncWithTheToken(int templateCount)
	{
		// Arrange
		string[] templates = templateCount == 1 ? [HOSTS] : [HOSTS, ADDRESSES];
		TemplateSet set = CreateSet(templates, null);
		using CancellationTokenSource source = new();
		using AsyncOnlyReader reader = new(Fence(HOSTS_AND_ADDRESSES_TEXT));

		// Act
		ExtractResult result = await set.ExtractAsync(reader, null, source.Token);

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		Assert.NotEmpty(reader.Tokens);
		Assert.All(reader.Tokens, token => Assert.Equal(source.Token, token));
		Assert.False(reader.IsDisposed);
	}

	/// <summary>The result over a reader is the result over the same text as a string, for a set of several templates.</summary>
	[Fact]
	public void Extract_Reader_GivesTheResultOfTheSameTextAsString()
	{
		// Arrange
		TemplateSet set = CreateSet([HOSTS, ADDRESSES], ["hosts", "addresses"]);
		string text = Fence(HOSTS_AND_ADDRESSES_TEXT);
		ExtractResult fromString = set.Extract(text);

		// Act & Assert
		foreach (InputForm form in ReaderForms())
		{
			AssertSameResult(fromString, RunForm(set, text, form));
		}
	}
}
