// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Model;

/// <summary>
/// Tests of the value kinds, of equality and of user tags.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DataModelTests
{
	/// <summary>A list with one value of every kind, in the order of <see cref="LodeKind"/>.</summary>
	internal const string EVERY_KIND = "[null, true, 1, 1.5, @f64(\"nan\"), \"s\", b\"\", 2026-12-12T09:30:00Z, 2026-12-12, 09:30:00, 1s, "
		+ "@uuid(\"6f1c2c4e-0a3b-4c55-9d52-1d1f0f6c9a11\"), @ip(\"10.0.0.1\"), @uri(\"a\"), [], {}, @Off]";

	/// <summary>Every kind of value can be written in a data document.</summary>
	[Fact]
	[Trait("Case", "TC-MODEL-001")]
	[Trait("Category", "Pending")]
	public void Read_ShouldGiveEveryValueOneKind()
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(EVERY_KIND);

		// Assert
		LodeList list = Assert.IsType<LodeList>(outcome.AssertRead());
		LodeKind[] kinds = [.. list.Items.Select(i => i.Kind)];
		Assert.Equal(Enum.GetValues<LodeKind>(), kinds);
	}

	/// <summary>An Integer, a Number, a String and a tagged decimal are four different values.</summary>
	/// <param name="first">The index of one value.</param>
	/// <param name="second">The index of another.</param>
	[Theory]
	[Trait("Case", "TC-MODEL-002")]
	[Trait("Category", "Pending")]
	[InlineData(0, 1)]
	[InlineData(0, 2)]
	[InlineData(0, 3)]
	[InlineData(1, 2)]
	[InlineData(1, 3)]
	[InlineData(2, 3)]
	public void Equals_ShouldNotMatchValuesOfDifferentKindsOrForms(int first, int second)
	{
		// Act
		IReadOnlyList<LodeNode> values = Values("[1, 1.0, \"1\", @decimal(\"1\")]");

		LodeKind[] kinds = [.. values.Select(v => v.Kind)];

		// Assert
		Assert.Equal([LodeKind.Integer, LodeKind.Number, LodeKind.String, LodeKind.Number], kinds);
		Assert.False(values[first].Equals(values[second]));
	}

	/// <summary>A trailing zero changes a Number.</summary>
	/// <param name="text">The document.</param>
	[Theory]
	[Trait("Case", "TC-MODEL-003")]
	[Trait("Category", "Pending")]
	[InlineData("[19.9, 19.90]")]
	public void Equals_ShouldDistinguishNumbersWithOtherDigits(string text)
	{
		// Act
		IReadOnlyList<LodeNode> values = Values(text);

		// Assert
		Assert.False(values[0].Equals(values[1]));
	}

	/// <summary>Numbers compare by normalized digits and exponent.</summary>
	/// <param name="text">The document.</param>
	[Theory]
	[Trait("Case", "TC-MODEL-003")]
	[Trait("Category", "Pending")]
	[InlineData("[1E+3, 1e3]")]
	public void Equals_ShouldMatchNumbersOfOneNormalizedText(string text)
	{
		// Act
		IReadOnlyList<LodeNode> values = Values(text);

		// Assert
		Assert.True(values[0].Equals(values[1]));
	}

	/// <summary>NaN equals NaN, zero offsets are one offset and fractions of zero do not count.</summary>
	/// <param name="text">The document.</param>
	[Theory]
	[Trait("Case", "TC-MODEL-004")]
	[Trait("Category", "Pending")]
	[InlineData("[@f64(\"nan\"), @f64(\"nan\")]")]
	[InlineData("[2026-12-12T09:30:00Z, 2026-12-12T09:30:00+00:00]")]
	[InlineData("[2026-12-12T09:30:00Z, 2026-12-12T09:30:00-00:00]")]
	[InlineData("[10:00:00, 10:00:00.000]")]
	public void Equals_ShouldMatchNansZeroOffsetsAndTimes(string text)
	{
		// Act
		IReadOnlyList<LodeNode> values = Values(text);

		// Assert
		Assert.True(values[0].Equals(values[1]));
	}

	/// <summary>One instant with two offsets is two values, and strings are not normalized.</summary>
	/// <param name="text">The document.</param>
	[Theory]
	[Trait("Case", "TC-MODEL-004")]
	[Trait("Category", "Pending")]
	[InlineData("[2026-12-12T10:00:00+01:00, 2026-12-12T09:00:00Z]")]
	[InlineData("[\"\u00e9\", \"e\u0301\"]")]
	public void Equals_ShouldDistinguishOffsetsAndUnnormalizedStrings(string text)
	{
		// Act
		IReadOnlyList<LodeNode> values = Values(text);

		// Assert
		Assert.False(values[0].Equals(values[1]));
	}

	/// <summary>Two maps with the same entries are equal.</summary>
	/// <param name="text">The document.</param>
	[Theory]
	[Trait("Case", "TC-MODEL-005")]
	[Trait("Category", "Pending")]
	[InlineData("[{a: 1; b: 2}, {b: 2; a: 1}]")]
	public void Equals_ShouldIgnoreTheOrderOfAMap(string text)
	{
		// Act
		IReadOnlyList<LodeNode> values = Values(text);

		// Assert
		Assert.True(values[0].Equals(values[1]));
	}

	/// <summary>Lists compare in order.</summary>
	/// <param name="text">The document.</param>
	[Theory]
	[Trait("Case", "TC-MODEL-005")]
	[Trait("Category", "Pending")]
	[InlineData("[[1, 2], [2, 1]]")]
	public void Equals_ShouldKeepTheOrderOfAList(string text)
	{
		// Act
		IReadOnlyList<LodeNode> values = Values(text);

		// Assert
		Assert.False(values[0].Equals(values[1]));
	}

	/// <summary>A map keeps its entries as written.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-MODEL-005")]
	[Trait("Category", "Pending")]
	[InlineData("{b: 2; a: 1}", "{b: 2, a: 1}")]
	public void Read_ShouldKeepTheWrittenOrderOfAMap(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>Equal values have equal hashes and count once in a set.</summary>
	/// <param name="text">The document.</param>
	[Theory]
	[Trait("Case", "TC-MODEL-006")]
	[Trait("Category", "Pending")]
	[InlineData("[1E+3, 1e3]")]
	[InlineData("[@f64(\"nan\"), @f64(\"nan\")]")]
	[InlineData("[2026-12-12T09:30:00Z, 2026-12-12T09:30:00+00:00]")]
	[InlineData("[2026-12-12T09:30:00Z, 2026-12-12T09:30:00-00:00]")]
	[InlineData("[10:00:00, 10:00:00.000]")]
	[InlineData("[{a: 1; b: 2}, {b: 2; a: 1}]")]
	public void GetHashCode_ShouldMatchEquality(string text)
	{
		// Act
		IReadOnlyList<LodeNode> values = Values(text);

		// Assert
		Assert.Equal(values[0].GetHashCode(), values[1].GetHashCode());
		Assert.Single(new HashSet<LodeNode>(values));
	}

	/// <summary>No payload, a null payload and an empty map are three values.</summary>
	[Fact]
	[Trait("Case", "TC-MODEL-007")]
	[Trait("Category", "Pending")]
	public void Read_ShouldTellATagWithoutPayloadFromOneWithAPayload()
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read("[@Empty, @Empty(), @Empty(null), @Empty({}), @a.b.C(\"x\")]");

		// Assert
		outcome.AssertData("[@Empty, @Empty, @Empty(null), @Empty({}), @a.b.C(\"x\")]");
		IReadOnlyList<LodeNode> values = Assert.IsType<LodeList>(outcome.AssertRead()).Items;
		Assert.True(values[0].Equals(values[1]));
		Assert.False(values[0].Equals(values[2]));
		Assert.False(values[0].Equals(values[3]));
		Assert.False(values[2].Equals(values[3]));
	}

	/// <summary>A tag that differs in case is no standard tag.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-MODEL-008")]
	[Trait("Category", "Pending")]
	[InlineData("[@DateTime(\"x\"), @Duration(1)]", "[@DateTime(\"x\"), @Duration(1)]")]
	public void Read_ShouldTreatTagNamesAsCaseSensitive(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A glued parenthesis starts a payload that may span lines.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-MODEL-009")]
	[Trait("Category", "Pending")]
	[InlineData("a: @Get({\n  path: \"/\"\n})", "{a: @Get({path: \"/\"})}")]
	public void Read_ShouldReadAPayloadOverLines(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A parenthesis after a space does not belong to the tag.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-MODEL-009")]
	[Trait("Category", "Pending")]
	[InlineData("a: @Empty (1)", 1, 11)]
	public void Read_ShouldNotTakeASpacedParenthesisAsPayload(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0203", line, column);
	}

	/// <summary>A tag has at most one payload.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-MODEL-010")]
	[Trait("Category", "Pending")]
	[InlineData("a: @t(1, 2)", 1, 8)]
	public void Read_ShouldRefuseASecondPayload(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0207", line, column);
	}

	/// <summary>An unknown tag is kept with its payload.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-MODEL-011")]
	[Trait("Category", "Pending")]
	[InlineData("a: @Foo({x: 1})", "{a: @Foo({x: 1})}")]
	public void Read_ShouldKeepAnUnknownTag(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>Unknown tags can be rejected.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-MODEL-012")]
	[Trait("Category", "Pending")]
	[InlineData("a: @Foo", 1, 4)]
	public void Read_ShouldRefuseAnUnknownTagOnRequest(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { RejectUnknownTags = true });

		// Assert
		outcome.AssertError("GBLD0305", line, column);
	}

	/// <summary>Standard tags are not unknown.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-MODEL-012")]
	[Trait("Category", "Pending")]
	[InlineData("a: @duration(\"1s\")", "{a: ticks:10000000}")]
	public void Read_ShouldStillReadAStandardTagWhenUnknownTagsAreRefused(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { RejectUnknownTags = true });

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A program cannot build a map with a key twice.</summary>
	[Fact]
	[Trait("Case", "TC-MODEL-013")]
	public void LodeMap_ShouldRefuseADuplicateKey()
	{
		// Arrange
		KeyValuePair<string, LodeNode>[] entries = LodeInput.Attempt<KeyValuePair<string, LodeNode>[]>(() => [new("a", new LodeInteger(1)), new("a", new LodeInteger(2))]);

		// Act
		Exception? exception = Record.Exception(() => new LodeMap(entries));

		// Assert
		Assert.IsType<ArgumentException>(exception);
	}

	/// <summary>A program cannot build a tagged value named like a standard tag.</summary>
	[Fact]
	[Trait("Case", "TC-MODEL-013")]
	public void LodeTagged_ShouldRefuseTheNameOfAStandardTag()
	{
		// Act
		Exception? exception = Record.Exception(() => new LodeTagged("duration", null));

		// Assert
		Assert.IsType<ArgumentException>(exception);
	}

	private static IReadOnlyList<LodeNode> Values(string text)
		=> Assert.IsType<LodeList>(LodeInput.Read(text).AssertRead()).Items;
}
