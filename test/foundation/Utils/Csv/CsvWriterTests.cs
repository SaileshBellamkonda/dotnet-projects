// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Csv;

/// <summary>Verifies the quoting, the formula escaping and the limits of <see cref="CsvWriter"/>.</summary>
/// <remarks>The characters that start a formula follow the OWASP guidance on CSV injection.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CsvWriterTests
{
	/// <summary>Verifies that a field is quoted exactly when reading it back needs it.</summary>
	/// <param name="field">The field.</param>
	/// <param name="expected">What is written for it.</param>
	[Theory]
	[InlineData("plain text", "plain text")]
	[InlineData("", "")]
	[InlineData(null, "")]
	[InlineData("a,b", "\"a,b\"")]
	[InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
	[InlineData("a\r\nb", "\"a\r\nb\"")]
	[InlineData(" a", "\" a\"")]
	[InlineData("a\t", "\"a\t\"")]
	[InlineData("\uFEFFa", "\"\uFEFFa\"")]
	public async Task WriteRow_Field_IsQuotedWhenNeeded(string? field, string expected)
	{
		string content = await WriteAsync(new(), [field]).ConfigureAwait(true);

		Assert.Equal(expected + "\r\n", content);
	}

	/// <summary>Verifies that text a spreadsheet could run is prefixed.</summary>
	/// <param name="field">The field.</param>
	/// <param name="expected">What is written for it.</param>
	[Theory]
	[InlineData("=1+2", "'=1+2")]
	[InlineData("+1", "'+1")]
	[InlineData("-1", "'-1")]
	[InlineData("@SUM(A1)", "'@SUM(A1)")]
	[InlineData("\tx", "\"'\tx\"")]
	[InlineData("\rx", "\"'\rx\"")]
	[InlineData("=HYPERLINK(\"u\",\"v\")", "\"'=HYPERLINK(\"\"u\"\",\"\"v\"\")\"")]
	// A leading line feed and the full-width forms of = + - @ start a formula too (OWASP, CSV injection)
	[InlineData("\nx", "\"'\nx\"")]
	[InlineData("\uFF1D1", "'\uFF1D1")]
	[InlineData("\uFF0B1", "'\uFF0B1")]
	[InlineData("\uFF0D1", "'\uFF0D1")]
	[InlineData("\uFF20x", "'\uFF20x")]
	[InlineData("a=1", "a=1")]
	public async Task WriteRow_FormulaText_IsPrefixed(string field, string expected)
	{
		string content = await WriteAsync(new(), [field]).ConfigureAwait(true);

		Assert.Equal(expected + "\r\n", content);
	}

	/// <summary>
	/// Verifies that with formula escaping a field holding a character that some spreadsheet splits on is quoted, whatever
	/// the delimiter: split there, the rest of the field would start a cell of its own, which may be a formula.
	/// </summary>
	/// <param name="delimiter">The delimiter of the writer.</param>
	/// <param name="field">The field.</param>
	[Theory]
	[InlineData(',', "a;=1")]
	[InlineData(',', "a\t=1")]
	[InlineData(';', "a,=1")]
	[InlineData('\t', "a;=1")]
	public async Task WriteRow_ACharacterThatSplitsElsewhere_IsQuotedWhenFormulasAreEscaped(char delimiter, string field)
	{
		string escaped = await WriteAsync(new() { Delimiter = delimiter }, [field]).ConfigureAwait(true);
		string asGiven = await WriteAsync(new() { Delimiter = delimiter, EscapeFormulas = false }, [field]).ConfigureAwait(true);

		Assert.Equal($"\"{field}\"\r\n", escaped);
		Assert.Equal(field + "\r\n", asGiven);
	}

	/// <summary>Verifies that without escaping the text is written as it is.</summary>
	[Fact]
	public async Task WriteRow_EscapingOff_WritesTheText()
	{
		string content = await WriteAsync(new() { EscapeFormulas = false }, ["=1", "-2"]).ConfigureAwait(true);

		Assert.Equal("=1,-2\r\n", content);
	}

	/// <summary>Verifies that a column named as verbatim, such as a number, is not prefixed and the others are.</summary>
	[Fact]
	public async Task WriteRow_VerbatimColumns_AreNotPrefixed()
	{
		using StringWriter text = new();
		CsvWriter writer = new(text);

		await writer.WriteRowAsync(["-5", "-5", "-a,b"], new HashSet<int> { 0, 2 }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal("-5,'-5,\"-a,b\"\r\n", text.ToString());
	}

	/// <summary>Verifies that what is written reads back as the same fields.</summary>
	/// <param name="delimiter">The delimiter.</param>
	/// <param name="trim">Whether the reader trims.</param>
	[Theory]
	[InlineData(',', false)]
	[InlineData(';', true)]
	[InlineData('\t', true)]
	public async Task WriteRow_ReadBack_GivesTheSameFields(char delimiter, bool trim)
	{
		string[] fields = ["a,b", "c;d", "e\tf", "\"", "\r\n", " g ", "", "\uFEFF"];

		string content = await WriteAsync(new() { Delimiter = delimiter, EscapeFormulas = false }, fields, [""]).ConfigureAwait(true);
		using StringReader source = new(content);
		CsvReader reader = new(source, new() { Delimiter = delimiter, Trim = trim, HasHeader = false });

		Assert.Equal(fields, await reader.ReadRowAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal([""], await reader.ReadRowAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Null(await reader.ReadRowAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	/// <summary>Verifies that a row past a limit is refused and nothing of it is written.</summary>
	/// <param name="refused">The fields of the refused row, joined by <c>|</c>.</param>
	/// <param name="reason">The expected reason.</param>
	[Theory]
	[InlineData("abcde", CsvError.FieldTooLong)]
	[InlineData("=abc", CsvError.FieldTooLong)]
	[InlineData("a|b|c|d", CsvError.TooManyFields)]
	[InlineData("abc|\"\"", CsvError.RowTooLong)]
	public async Task WriteRow_PastARowLimit_WritesNothingOfIt(string refused, CsvError reason)
	{
		using StringWriter text = new();
		CsvWriter writer = new(text, new() { MaxFieldLength = 4, MaxFieldCount = 3, MaxRowLength = 9 });
		await writer.WriteRowAsync(["=ab"], TestContext.Current.CancellationToken).ConfigureAwait(true);
		string before = text.ToString();

		CsvException exception = await Assert.ThrowsAsync<CsvException>(
			async () => await writer.WriteRowAsync(refused.Split('|'), TestContext.Current.CancellationToken).ConfigureAwait(true)).ConfigureAwait(true);

		Assert.Equal(reason, exception.Reason);
		Assert.Equal(2, exception.Row);
		Assert.Equal(before, text.ToString());
	}

	/// <summary>Verifies the limits on the number of rows and on the whole content.</summary>
	/// <param name="maxRows">The row limit.</param>
	/// <param name="maxContent">The content limit.</param>
	/// <param name="reason">The expected reason.</param>
	[Theory]
	[InlineData(2, 100, CsvError.TooManyRows)]
	[InlineData(100, 8, CsvError.ContentTooLong)]
	[InlineData(100, 11, CsvError.ContentTooLong)]
	public async Task WriteRow_PastATotalLimit_Throws(long maxRows, long maxContent, CsvError reason)
	{
		using StringWriter text = new();
		CsvWriter writer = new(text, new() { MaxRowCount = maxRows, MaxContentLength = maxContent });
		await writer.WriteRowAsync(["ab"], TestContext.Current.CancellationToken).ConfigureAwait(true);
		await writer.WriteRowAsync(["cd"], TestContext.Current.CancellationToken).ConfigureAwait(true);

		CsvException exception = await Assert.ThrowsAsync<CsvException>(
			async () => await writer.WriteRowAsync(["ef"], TestContext.Current.CancellationToken).ConfigureAwait(true)).ConfigureAwait(true);

		Assert.Equal(reason, exception.Reason);
		Assert.Equal("ab\r\ncd\r\n", text.ToString());
	}

	/// <summary>Verifies that a row without fields is refused, as it would read back as one empty field.</summary>
	[Fact]
	public async Task WriteRow_NoFields_Throws()
	{
		using StringWriter text = new();
		CsvWriter writer = new(text);

		await Assert.ThrowsAsync<ArgumentException>(
			async () => await writer.WriteRowAsync([], TestContext.Current.CancellationToken).ConfigureAwait(true)).ConfigureAwait(true);
	}

	/// <summary>Verifies that options that make no dialect or no limit are refused.</summary>
	[Fact]
	public void Constructor_InvalidOptions_Throws()
	{
		using StringWriter text = new();

		Assert.Throws<ArgumentException>(() => new CsvWriter(text, new() { Delimiter = '\r' }));
		Assert.Throws<ArgumentOutOfRangeException>(() => new CsvWriter(text, new() { MaxContentLength = 0 }));
		Assert.Throws<ArgumentNullException>(() => new CsvWriter(null!));
	}

	private static async Task<string> WriteAsync(CsvWriterOptions options, params IReadOnlyList<string?>[] rows)
	{
		using StringWriter text = new();
		CsvWriter writer = new(text, options);
		foreach (IReadOnlyList<string?> row in rows)
		{
			await writer.WriteRowAsync(row, TestContext.Current.CancellationToken).ConfigureAwait(true);
		}

		return text.ToString();
	}
}
