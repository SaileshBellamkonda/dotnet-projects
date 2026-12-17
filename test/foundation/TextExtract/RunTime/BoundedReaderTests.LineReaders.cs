// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Running;
using GoldBull.TextExtract.Shared;
using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Shared.FormRuns;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

public sealed partial class BoundedReaderTests
{
	/// <summary>A reader that overrides only the reading of lines gives the result of the same lines as a text, for a template and a set.</summary>
	/// <param name="asynchronous">Whether the asynchronous form is used.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Extract_ReaderThatOverridesOnlyReadLine_GivesTheResultOfItsLines(bool asynchronous)
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);
		TemplateSet set = TemplateSet.Create("set", [Compile(KEYED_ID), Compile(KEYED_ID_TAG)], ["first", "second"]).Set!;
		using LineOnlyReader forTemplate = new("11", string.Empty, "22");
		using LineOnlyReader forSet = new("11", "22");

		// Act
		ExtractResult result = Read(template, forTemplate, asynchronous);
		ExtractResult fromSet = Read(set, forSet, asynchronous);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(3, result.Statistics.LinesRead);
		AssertSameResult(template.Extract("11\n\n22\n"), result);
		Assert.True(fromSet.Succeeded);
		Assert.Equal(2, fromSet.Records.Count);
		AssertSameResult(set.Extract("11\n22\n"), fromSet);
	}

	/// <summary>
	/// The lines of a reader that overrides only the reading of lines have the limits and the count of any reader: the same limit
	/// refuses the same line.
	/// </summary>
	/// <param name="maxInput">The input limit.</param>
	/// <param name="maxLine">The line limit.</param>
	/// <param name="text">The text, which ends with a line feed.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="line">The expected input line.</param>
	[Theory]
	[MemberData(nameof(RefusedLines))]
	public void Extract_LineOverALimitFromAReaderThatOverridesOnlyReadLine_IsRefusedAsFromAnyReader(int maxInput, int maxLine, string text, string code, int line)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(code);
		TextExtractTemplate template = Compile(ANY_LINE);
		ExtractOptions options = With(ExtractLimits.Default with { MaxInputChars = maxInput, MaxLineChars = maxLine });
		string[] lines = text[..^1].Split('\n');
		ExtractResult expected = RunForm(template, text, InputForm.Reader, options);

		bool[] modes = [false, true];

		// Act & Assert
		foreach (bool asynchronous in modes)
		{
			using LineOnlyReader reader = new(lines);
			ExtractResult result = Read(template, reader, asynchronous, options);
			AssertFailure(template, result, code, line);
			AssertSameResult(expected, result);
		}
	}

	/// <summary>An over-long line of a reader that overrides only the reading of lines ends the reading there, for a template and a set.</summary>
	/// <param name="asynchronous">Whether the asynchronous form is used.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Extract_OverLongLineFromAReaderThatOverridesOnlyReadLine_EndsTheReading(bool asynchronous)
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);
		TemplateSet set = TemplateSet.Create("set", [Compile(KEYED_ID), Compile(KEYED_ID_TAG)], ["first", "second"]).Set!;
		ExtractOptions options = With(ExtractLimits.Default with { MaxLineChars = 5 });
		using LineOnlyReader forTemplate = new("11", "toolongline", "33");
		using LineOnlyReader forSet = new("11", "toolongline", "33");

		// Act
		ExtractResult result = Read(template, forTemplate, asynchronous, options);
		ExtractResult fromSet = Read(set, forSet, asynchronous, options);

		// Assert
		AssertFailure(template, result, "TX1003", 2, "Input line 2 has more than 5 characters; the limit is 5.");
		Assert.Equal(Stats(1, 0, 1, 1, 0), result.Statistics);
		Assert.Equal(2, forTemplate.LinesReturned);
		AssertFailed(set, fromSet, ["TX1003 2:0 (Source first)"], Stats(1, 0, 1, 1, 0));
		Assert.Equal(2, forSet.LinesReturned);
	}

	/// <summary>A reader that overrides only the asynchronous reading of lines is read through it, with the token of the call.</summary>
	/// <param name="templateCount">The number of templates of the set.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public async Task ExtractAsync_ReaderThatOverridesOnlyReadLineAsync_IsReadThroughItWithTheToken(int templateCount)
	{
		// Arrange
		TextExtractTemplate[] templates = templateCount == 1 ? [Compile(KEYED_ID)] : [Compile(KEYED_ID), Compile(KEYED_ID_TAG)];
		TemplateSet set = TemplateSet.Create("set", templates, null).Set!;
		using CancellationTokenSource source = new();
		using LineTaskOnlyReader reader = new("11", "22");

		// Act
		ExtractResult result = await set.ExtractAsync(reader, null, source.Token);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(2, result.Records.Count);
		Assert.Equal(3, reader.Tokens.Count);
		Assert.All(reader.Tokens, token => Assert.Equal(source.Token, token));
	}

	/// <summary>
	/// A reader that overrides only <see cref="TextReader.ReadLine"/>, so that every read of characters returns none. It counts the
	/// lines it handed out.
	/// </summary>
	private sealed class LineOnlyReader(params IReadOnlyList<string> lines) : TextReader
	{
		/// <summary>Gets the number of lines handed out.</summary>
		internal int LinesReturned { get; private set; }

		public override string? ReadLine() => LinesReturned < lines.Count ? lines[LinesReturned++] : null;
	}

	/// <summary>
	/// A reader that overrides only <see cref="TextReader.ReadLineAsync(CancellationToken)"/>, and records the token of each call.
	/// </summary>
	private sealed class LineTaskOnlyReader(params IReadOnlyList<string> lines) : TextReader
	{
		/// <summary>Gets the tokens of the calls, in order.</summary>
		internal List<CancellationToken> Tokens { get; } = [];

		public override ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
		{
			Tokens.Add(cancellationToken);
			return new ValueTask<string?>(Tokens.Count <= lines.Count ? lines[Tokens.Count - 1] : null);
		}
	}
}
