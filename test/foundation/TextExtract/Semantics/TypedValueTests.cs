// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Semantics;

/// <summary>Tests of the decision of section 5 of the TextExtract specification: a field without a type annotation holds strings (or lists of strings), and nothing is typed, converted or normalized; the fields that carry <c>as</c> are tested with the typed values.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class TypedValueTests
{
	/// <summary>Text that looks like a number, a date or a Boolean stays exactly as it was written.</summary>
	/// <param name="text">The captured text.</param>
	[Theory]
	[InlineData("007")]
	[InlineData("1.50")]
	[InlineData("+5")]
	[InlineData("-0")]
	[InlineData("1e3")]
	[InlineData("0x1F")]
	[InlineData("1,234")]
	[InlineData("true")]
	[InlineData("null")]
	[InlineData("2024-01-31")]
	[InlineData("12:00:00")]
	[InlineData("NaN")]
	public void Extract_TextThatLooksTyped_StaysAString(string text)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field V  `\S+`
			field L  `\S+`  collect

			state Start
					match `v\s+{{V}}\s+{{L}}` then emit
			""");

		// Act
		ExtractResult result = template.Extract("v " + text + " " + text + "\n");

		// Assert
		ExtractRecord record = Assert.Single(result.Records);
		Assert.False(record["V"].IsList);
		Assert.Equal(text, record["V"].Text);
		Assert.True(record["L"].IsList);
		Assert.Equal([text], record["L"].Items.ToArray());
	}

	/// <summary>Every cell of every record is a text or a list of texts, and the lists exist only for <c>collect</c> fields.</summary>
	[Fact]
	public void Extract_Records_HoldOnlyTextsAndListsOfTextsMatchingTheDeclaredFields()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field S  `\d+`
			field L  `\d+`  collect

			state Start
					match `s{{S}}`
					match `l{{L}}`
					match `go` then emit
			""");

		// Act
		ExtractResult result = template.Extract("s1\nl2\nl3\ngo\ngo\ns4\ngo\n");

		// Assert
		Assert.Equal(2, result.Records.Count);
		foreach (ExtractRecord record in result.Records)
		{
			for (int i = 0; i < record.Count; i++)
			{
				Assert.Equal(template.Fields[i].IsCollect, record[i].IsList);
			}
		}
	}
}
