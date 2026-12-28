// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Csv;

/// <summary>Verifies the dialect of <see cref="CsvReader"/> against RFC 4180 and that each limit holds.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CsvReaderTests
{
	private static readonly CsvReaderOptions NoHeader = new() { HasHeader = false };

	/// <summary>Verifies quoting, embedded separators and line breaks, and the three line endings.</summary>
	/// <param name="content">The CSV content.</param>
	/// <param name="expected">The rows, fields joined by <c>|</c> and rows by <c>;</c>.</param>
	[Theory]
	[InlineData("a,b,c", "a|b|c")]
	[InlineData("a,b\r\nc,d\r\n", "a|b;c|d")]
	[InlineData("a\nb\rc", "a;b;c")]
	[InlineData("a,,\r\n,", "a||;|")]
	[InlineData("\"a,b\",c", "a,b|c")]
	[InlineData("\"say \"\"hi\"\"\",x", "say \"hi\"|x")]
	[InlineData("\"line 1\r\nline 2\",x", "line 1\r\nline 2|x")]
	[InlineData("\"\",\"\"\"\"", "|\"")]
	[InlineData(" a , b ", " a | b ")]
	[InlineData("a\r\n\r\nb", "a;;b")]
	[InlineData("\uFEFFa,b", "a|b")]
	public async Task ReadRow_Rfc4180Content_ReturnsTheFields(string content, string expected)
	{
		string rows = await ReadAllAsync(content, NoHeader).ConfigureAwait(true);

		Assert.Equal(expected, rows);
	}

	/// <summary>Verifies that trimming removes blanks around a field and nothing between quotation marks.</summary>
	/// <param name="content">The CSV content.</param>
	/// <param name="delimiter">The delimiter.</param>
	/// <param name="expected">The rows.</param>
	[Theory]
	[InlineData(" a ,\tb c\t", ',', "a|b c")]
	[InlineData("  \" a \"  , b", ',', " a |b")]
	[InlineData("   ,x", ',', "|x")]
	[InlineData(" a \t\t b ", '\t', "a||b")]
	public async Task ReadRow_Trim_RemovesBlanksOutsideQuotes(string content, char delimiter, string expected)
	{
		string rows = await ReadAllAsync(content, new() { HasHeader = false, Trim = true, Delimiter = delimiter }).ConfigureAwait(true);

		Assert.Equal(expected, rows);
	}

	/// <summary>Verifies that another delimiter is used and the comma is then plain text.</summary>
	[Fact]
	public async Task ReadRow_OtherDelimiter_SplitsOnIt()
	{
		string rows = await ReadAllAsync("a;b,c;\"d;e\"", new() { HasHeader = false, Delimiter = ';' }).ConfigureAwait(true);

		Assert.Equal("a|b,c|d;e", rows);
	}

	/// <summary>Verifies that nothing gives no row.</summary>
	[Fact]
	public async Task ReadRow_EmptyContent_ReturnsNull()
	{
		using StringReader text = new("");
		CsvReader reader = new(text);

		Assert.Null(await reader.ReadHeaderAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Null(await reader.ReadRowAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	/// <summary>Verifies that the header is kept apart from the rows, whether it is asked for first or not.</summary>
	/// <param name="headerFirst">Whether the header is read before the first row.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ReadRow_WithHeader_SkipsIt(bool headerFirst)
	{
		using StringReader text = new("name,age\r\nAnn,7");
		CsvReader reader = new(text);
		if (headerFirst)
		{
			await reader.ReadHeaderAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		}

		IReadOnlyList<string>? row = await reader.ReadRowAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		IReadOnlyList<string>? header = await reader.ReadHeaderAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(["Ann", "7"], row);
		Assert.Equal(["name", "age"], header);
		Assert.Null(await reader.ReadRowAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	/// <summary>Verifies that without a header there is none and the first row is data.</summary>
	[Fact]
	public async Task ReadHeader_NoHeader_ReturnsNullAndKeepsTheFirstRow()
	{
		using StringReader text = new("a");
		CsvReader reader = new(text, NoHeader);

		Assert.Null(await reader.ReadHeaderAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(["a"], await reader.ReadRowAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	/// <summary>Verifies that content outside RFC 4180 is refused.</summary>
	/// <param name="content">The CSV content.</param>
	/// <param name="reason">The expected reason.</param>
	[Theory]
	[InlineData("a\"b", CsvError.UnexpectedQuote)]
	[InlineData(" \"a\"", CsvError.UnexpectedQuote)]
	[InlineData("\"a\"b", CsvError.TextAfterClosingQuote)]
	[InlineData("\"a\" ,b", CsvError.TextAfterClosingQuote)]
	[InlineData("\"a", CsvError.UnterminatedQuotedField)]
	[InlineData("\"a\"\"", CsvError.UnterminatedQuotedField)]
	public async Task ReadRow_MalformedContent_Throws(string content, CsvError reason)
	{
		CsvException exception = await Assert.ThrowsAsync<CsvException>(() => ReadAllAsync(content, NoHeader)).ConfigureAwait(true);

		Assert.Equal(reason, exception.Reason);
		Assert.Equal(1, exception.Row);
	}

	/// <summary>Verifies that content at each limit is read and one more character, field or row is refused.</summary>
	/// <param name="accepted">Content that is exactly at the limits.</param>
	/// <param name="refused">Content that passes one of them.</param>
	/// <param name="reason">The expected reason.</param>
	[Theory]
	[InlineData("ab,\"d\"\"e\"", "abcd", CsvError.FieldTooLong)]
	[InlineData("abc", "\"a\r\nb\"", CsvError.FieldTooLong)]
	[InlineData("a,b,c", "a,b,c,", CsvError.TooManyFields)]
	[InlineData("abc,def,g", "abc,def,gh", CsvError.RowTooLong)]
	[InlineData("a\r\nb\r\nc\r\n", "a\r\nb\r\nc\r\nd", CsvError.TooManyRows)]
	[InlineData("abc,def\r\nabc,def\r\n", "abc,def\r\nabc,def\r\na", CsvError.ContentTooLong)]
	public async Task ReadRow_Limits_HoldExactly(string accepted, string refused, CsvError reason)
	{
		CsvReaderOptions options = new()
		{
			HasHeader = false,
			MaxFieldLength = 3,
			MaxFieldCount = 3,
			MaxRowLength = 9,
			MaxRowCount = 3,
			MaxContentLength = 18,
		};

		await ReadAllAsync(accepted, options).ConfigureAwait(true);
		CsvException exception = await Assert.ThrowsAsync<CsvException>(() => ReadAllAsync(refused, options)).ConfigureAwait(true);

		Assert.Equal(reason, exception.Reason);
	}

	/// <summary>Verifies that the header row does not count as a row.</summary>
	[Fact]
	public async Task ReadRow_RowLimit_DoesNotCountTheHeader()
	{
		string rows = await ReadAllAsync("h\r\n1", new() { MaxRowCount = 1 }).ConfigureAwait(true);

		Assert.Equal("1", rows);
	}

	/// <summary>Verifies that an endless field, row or content is refused after little more than the limit was taken.</summary>
	/// <param name="start">What the content starts with.</param>
	/// <param name="repeated">The character that never stops.</param>
	/// <param name="reason">The expected reason.</param>
	[Theory]
	[InlineData("", 'a', CsvError.FieldTooLong)]
	[InlineData("\"", 'a', CsvError.FieldTooLong)]
	[InlineData("", ',', CsvError.TooManyFields)]
	[InlineData("\"a\"", ' ', CsvError.RowTooLong)]
	public async Task ReadRow_EndlessContent_FailsWithoutTakingItAll(string start, char repeated, CsvError reason)
	{
		ArgumentNullException.ThrowIfNull(start);
		using EndlessReader text = new(start, repeated);
		CsvReader reader = new(text, new() { HasHeader = false, Trim = true, MaxFieldLength = 100, MaxFieldCount = 100, MaxRowLength = 10_000 });

		CsvException exception = await Assert.ThrowsAsync<CsvException>(
			async () => await reader.ReadRowAsync(TestContext.Current.CancellationToken).ConfigureAwait(true)).ConfigureAwait(true);

		Assert.Equal(reason, exception.Reason);
		Assert.InRange(text.CharactersRead, 1, 20_000);
	}

	/// <summary>Verifies that a reader that failed does not go on in the middle of a row.</summary>
	[Fact]
	public async Task ReadRow_AfterAFailure_Throws()
	{
		using StringReader text = new("a\"b,c\r\nd");
		CsvReader reader = new(text, NoHeader);
		await Assert.ThrowsAsync<CsvException>(
			async () => await reader.ReadRowAsync(TestContext.Current.CancellationToken).ConfigureAwait(true)).ConfigureAwait(true);

		await Assert.ThrowsAsync<InvalidOperationException>(
			async () => await reader.ReadRowAsync(TestContext.Current.CancellationToken).ConfigureAwait(true)).ConfigureAwait(true);
	}

	/// <summary>Verifies that rows are the same when the source hands out one character at a time.</summary>
	[Fact]
	public async Task ReadRow_OneCharacterAtATime_ReturnsTheSameRows()
	{
		using TrickleReader text = new("\"a\"\"\",b\r\n\r\nc");
		CsvReader reader = new(text, NoHeader);

		Assert.Equal(["a\"", "b"], await reader.ReadRowAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal([""], await reader.ReadRowAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(["c"], await reader.ReadRowAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Null(await reader.ReadRowAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	/// <summary>Verifies that options that make no dialect or no limit are refused.</summary>
	[Fact]
	public void Constructor_InvalidOptions_Throws()
	{
		using StringReader text = new("");

		Assert.Throws<ArgumentException>(() => new CsvReader(text, new() { Delimiter = '"' }));
		Assert.Throws<ArgumentException>(() => new CsvReader(text, new() { Delimiter = '\n' }));
		Assert.Throws<ArgumentOutOfRangeException>(() => new CsvReader(text, new() { MaxFieldLength = 0 }));
		Assert.Throws<ArgumentNullException>(() => new CsvReader(null!));
	}

	private static async Task<string> ReadAllAsync(string content, CsvReaderOptions options)
	{
		using StringReader text = new(content);
		CsvReader reader = new(text, options);
		List<string> rows = [];
		while (await reader.ReadRowAsync(TestContext.Current.CancellationToken).ConfigureAwait(true) is { } row)
		{
			rows.Add(string.Join('|', row));
		}

		return string.Join(';', rows);
	}

	private sealed class EndlessReader(string start, char repeated) : TextReader
	{
		public long CharactersRead { get; private set; }

		public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
		{
			for (int index = 0; index < buffer.Length; index++)
			{
				buffer.Span[index] = CharactersRead < start.Length ? start[(int)CharactersRead] : repeated;
				CharactersRead++;
			}

			return ValueTask.FromResult(buffer.Length);
		}
	}

	private sealed class TrickleReader(string content) : TextReader
	{
		private int _position;

		public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
		{
			if (_position == content.Length)
			{
				return ValueTask.FromResult(0);
			}

			buffer.Span[0] = content[_position++];
			return ValueTask.FromResult(1);
		}
	}
}
