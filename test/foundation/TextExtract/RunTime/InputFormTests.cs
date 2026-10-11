// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Conformance;
using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// Tests that a text gives the same result whatever the form in which it is handed over (sections 3.2 and 8.5): a string, a span, a
/// reader, a reader that delivers one character at a time, and the asynchronous forms. The differences by design are the character
/// count of <c>MaxInputChars</c>, covered by the limit tests, and the message of TX1003, which a reader gives without the length of
/// the line it does not read to its end.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seeded generator makes the generated texts reproducible; nothing here is security relevant.")]
public sealed class InputFormTests(ConformanceBundle bundle) : IClassFixture<ConformanceBundle>
{
	private const string MIXED_TEMPLATE = """
		textextract 1

		field W  `[a-z]+`
		field N  `\d+`  collect placeholder "-"
		field L  `.*`   collect

		state Start
				match `{{W}}(\s+{{N}})?` then emit, fall-through
				match `{{L}}`
		""";

	/// <summary>The seeds of the generated texts.</summary>
	public static TheoryData<int> Seeds => new() { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };

	private static string RandomText(Random random)
	{
		const string ALPHABET = "abx12 \t-";
		string[] terminators = ["\n", "\r\n", "\r"];
		int lines = random.Next(0, 9);
		StringBuilder builder = new();
		for (int i = 0; i < lines; i++)
		{
			int length = random.Next(0, 13);
			for (int j = 0; j < length; j++)
			{
				builder.Append(ALPHABET[random.Next(ALPHABET.Length)]);
			}

			if (i < lines - 1 || random.Next(3) != 0)
			{
				builder.Append(terminators[random.Next(terminators.Length)]);
			}
		}

		return builder.ToString();
	}

	/// <summary>
	/// Asserts that a form gave the result of the string form. A reader form that failed on the line limit says that the line has
	/// more than the limit instead of giving its length; everything else is the same.
	/// </summary>
	private static void AssertSameAsString(ExtractResult expected, ExtractResult actual, InputForm form, ExtractOptions? options)
	{
		if (StringForms().Contains(form) || expected.Diagnostics.All(static diagnostic => diagnostic.Code != "TX1003"))
		{
			AssertSameResult(expected, actual);
			return;
		}

		Diagnostic error = Assert.Single(expected.Diagnostics);
		Diagnostic fromReader = Assert.Single(actual.Diagnostics);
		string limit = Inv((options ?? ExtractOptions.Default).Limits.MaxLineChars);
		Assert.False(actual.Succeeded);
		Assert.Empty(actual.Records);
		Assert.Equal(expected.Statistics, actual.Statistics);
		Assert.Equal("TX1003", fromReader.Code);
		Assert.Equal(error.Line, fromReader.Line);
		Assert.Equal(error.Severity, fromReader.Severity);
		Assert.Equal("Input line " + Inv(error.Line) + " has more than " + limit + " characters; the limit is " + limit + ".", fromReader.Message);
	}

	private static ExtractOptions? RandomOptions(Random random)
	{
		return random.Next(4) switch
		{
			0 => With(ExtractLimits.Default with { MaxLineChars = 3 }),
			1 => With(ExtractLimits.Default with { MaxLineChars = 6 }),
			2 => With(ExtractLimits.Default with { MaxRecords = 2 }),
			_ => null,
		};
	}

	/// <summary>Generated texts with every kind of terminator give the same result through all forms, failures included.</summary>
	/// <param name="seed">The seed of the generator.</param>
	[Theory]
	[MemberData(nameof(Seeds))]
	public void Extract_GeneratedTexts_GiveTheSameResultThroughEveryForm(int seed)
	{
		// Arrange
		TextExtractTemplate template = Compile(MIXED_TEMPLATE);
		Random random = new(seed * 7919);

		// Act & Assert
		for (int i = 0; i < 40; i++)
		{
			string text = RandomText(random);
			ExtractOptions? options = RandomOptions(random);
			ExtractResult expected = RunForm(template, text, InputForm.String, options);
			foreach (InputForm form in AllForms())
			{
				ExtractResult actual = RunForm(template, text, form, options);
				try
				{
					AssertSameAsString(expected, actual, form, options);
				}
				catch (Xunit.Sdk.XunitException exception)
				{
					throw new Xunit.Sdk.XunitException("Form " + form + " differs on the text " + Quote(text) + ": " + exception.Message, exception);
				}
			}
		}
	}

	/// <summary>Corner cases of the terminators give the same result through all forms.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[InlineData("")]
	[InlineData("\n")]
	[InlineData("\r")]
	[InlineData("\r\n")]
	[InlineData("a\r")]
	[InlineData("a\r\r")]
	[InlineData("a\r\n\r\n")]
	[InlineData("a\n\r")]
	[InlineData("\r\n\r\n")]
	[InlineData("a b 1\r\nx 22\rb\n\n12")]
	public void Extract_TerminatorCornerCases_GiveTheSameResultThroughEveryForm(string text)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		TextExtractTemplate template = Compile(MIXED_TEMPLATE);
		ExtractResult expected = template.Extract(text);

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			AssertSameResult(expected, RunForm(template, text, form));
		}
	}

	/// <summary>A text of one very long line gives the same result through all forms.</summary>
	[Fact]
	public void Extract_VeryLongLine_GivesTheSameResultThroughEveryForm()
	{
		// Arrange
		TextExtractTemplate template = Compile(MIXED_TEMPLATE);
		string text = "ab " + new string('1', 30_000) + "\nz\n";
		ExtractResult expected = template.Extract(text);

		// Act & Assert
		Assert.True(expected.Succeeded);
		foreach (InputForm form in AllForms())
		{
			AssertSameResult(expected, RunForm(template, text, form));
		}
	}

	/// <summary>A text with many lines gives the same result through all forms.</summary>
	[Fact]
	public void Extract_ManyLines_GivesTheSameResultThroughEveryForm()
	{
		// Arrange
		TextExtractTemplate template = Compile(MIXED_TEMPLATE);
		StringBuilder builder = new();
		for (int i = 0; i < 3000; i++)
		{
			builder.Append(i % 3 == 0 ? "ab " : "x ").Append(Inv(i)).Append(i % 5 == 0 ? "\r\n" : "\n");
		}

		string text = builder.ToString();
		ExtractResult expected = template.Extract(text);

		// Act & Assert
		Assert.True(expected.Succeeded);
		foreach (InputForm form in AllForms())
		{
			AssertSameResult(expected, RunForm(template, text, form));
		}
	}

	/// <summary>A <see cref="StreamReader"/> with a small buffer, whose buffer boundaries fall inside lines and between CR and LF, gives the same result.</summary>
	/// <param name="padding">The number of characters before the first terminator, which moves the CR LF pairs across the buffer boundary.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(5)]
	[InlineData(126)]
	[InlineData(127)]
	[InlineData(128)]
	[InlineData(129)]
	[InlineData(255)]
	public void Extract_StreamReaderWithSmallBuffer_GivesTheSameResult(int padding)
	{
		// Arrange
		TextExtractTemplate template = Compile(MIXED_TEMPLATE);
		string text = new string('a', padding) + "\r\nab 1\r\nx\r\r\ny 22\n\nz\r\nab 3\r\n" + new string('b', padding) + "\r\n";
		ExtractResult expected = template.Extract(text);
		using MemoryStream stream = new(Encoding.UTF8.GetBytes(text));
		using StreamReader reader = new(stream, Encoding.UTF8, false, 128);

		// Act
		ExtractResult actual = template.Extract(reader);

		// Assert
		AssertSameResult(expected, actual);
	}

	/// <summary>A reader that hands out one line for each read gives the same result as the string.</summary>
	[Fact]
	public void Extract_ObservedReader_GivesTheSameResultAsTheString()
	{
		// Arrange
		TextExtractTemplate template = Compile(MIXED_TEMPLATE);
		const string TEXT = "ab 1\nx\n\ny 22\r\nab 3\n";
		ExtractResult expected = template.Extract(TEXT);
		using ObservedReader reader = new(TEXT);

		// Act
		ExtractResult actual = template.Extract(reader);

		// Assert
		AssertSameResult(expected, actual);
		Assert.Equal(5, reader.LinesReturned);
	}

	/// <summary>
	/// Every curated fixture gives the same records, statistics and diagnostics through the template set of its catalog entry as a
	/// string, a span, a reader and an asynchronous reader.
	/// </summary>
	[Fact]
	public void Extract_EveryCuratedFixture_GivesTheSameResultThroughTheFourForms()
	{
		// Arrange
		IReadOnlyList<ConformanceFixture> fixtures = FixtureEnumerator.Enumerate(ConformanceLocations.CuratedFixturesDirectory);
		int records = 0;

		// Act & Assert
		foreach (ConformanceFixture fixture in fixtures)
		{
			TemplateSet set = bundle.LibraryFor(fixture).Find(fixture.Platform, fixture.Command)!.Set!;
			string text = Utf8Text.ReadAllText(fixture.RawPath);
			ExtractResult expected = set.Extract(text, null, TestContext.Current.CancellationToken);
			using StringReader reader = new(text);
			using StringReader asynchronous = new(text);
			try
			{
				Assert.True(expected.Succeeded);
				AssertSameResult(expected, set.Extract(text.AsSpan(), null, TestContext.Current.CancellationToken));
				AssertSameResult(expected, set.Extract(reader, null, TestContext.Current.CancellationToken));
				AssertSameResult(expected, RunAsync(set, asynchronous));
			}
			catch (Xunit.Sdk.XunitException exception)
			{
				throw new Xunit.Sdk.XunitException("The fixture " + fixture.Id + " differs: " + exception.Message, exception);
			}

			records += expected.Records.Count;
		}

		Assert.True(fixtures.Count >= 112, "Only " + Inv(fixtures.Count) + " curated fixtures were found.");
		Assert.True(records > 0, "No record was compared.");
	}
}
