// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Values;

/// <summary>
/// Tests of the contracts of <see cref="FieldValue"/> (section 8.3 of the TextExtract specification), grouped by what they exercise: construction from text,
/// construction from items, the default value, equality, hash consistency and <see cref="FieldValue.ToString"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed partial class FieldValueTests
{
	private const string COMPOSED = "é";
	private const string DECOMPOSED = "é";

	/// <summary>Pairs of texts that differ; the comparison of two scalars is ordinal, so case, white space and Unicode normalization all count.</summary>
	public static TheoryData<string, string> DifferentTexts => new()
	{
		{ "abc", "ABC" },
		{ "a", "a " },
		{ "a", " a" },
		{ "a", "b" },
		{ string.Empty, " " },
		{ COMPOSED, DECOMPOSED },
	};

	/// <summary>Pairs of lists whose values must differ: another order, another length, another case, a repeated item, an empty item against no item.</summary>
	private static readonly (string[] Left, string[] Right)[] DIFFERENT_LISTS =
	[
		(["a", "b"], ["b", "a"]),
		(["a", "b"], ["a"]),
		(["a"], ["a", "b"]),
		(["a"], ["A"]),
		(["a", "a"], ["a"]),
		([string.Empty], []),
		(["a", "b"], ["a", "b", string.Empty]),
		([COMPOSED], [DECOMPOSED]),
	];

	// ---- Construction from text ---------------------------------------------------------------------------------

	/// <summary>A scalar keeps its text exactly as given, white space and control characters included, and has no items.</summary>
	/// <param name="text">The text to wrap.</param>
	[Theory]
	[InlineData("")]
	[InlineData("x")]
	[InlineData("  padded  ")]
	[InlineData("tab\there")]
	[InlineData("two\nlines")]
	[InlineData("é")]
	public void FromText_AnyText_ProducesAScalarThatKeepsItVerbatim(string text)
	{
		// Act
		FieldValue value = FieldValue.FromText(text);

		// Assert
		Assert.Equal(text, value.Text);
		Assert.NotNull(value.Items);
		Assert.Empty(value.Items);
		Assert.False(value.IsList);
	}

	/// <summary>A null text is refused with <see cref="ArgumentNullException"/>.</summary>
	[Fact]
	public void FromText_NullText_ThrowsArgumentNullException()
	{
		// Arrange
		string? text = null;

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => FieldValue.FromText(text!));
	}

	// ---- Construction from items --------------------------------------------------------------------------------

	/// <summary>A list keeps its items in the given order, repeated and empty items included, and has the empty text.</summary>
	[Fact]
	public void FromItems_SeveralItems_ProducesAListThatKeepsOrderAndRepeats()
	{
		// Act
		FieldValue value = FieldValue.FromItems(["b", string.Empty, "a", "b"]);

		// Assert
		Assert.Equal(4, value.Items.Count);
		Assert.Equal("b", value.Items[0]);
		Assert.Equal(string.Empty, value.Items[1]);
		Assert.Equal("a", value.Items[2]);
		Assert.Equal("b", value.Items[3]);
		Assert.Equal(string.Empty, value.Text);
		Assert.True(value.IsList);
	}

	/// <summary>No items make an empty list, which is still a list, with no items and the empty text.</summary>
	[Fact]
	public void FromItems_NoItems_ProducesAnEmptyList()
	{
		// Act
		FieldValue value = FieldValue.FromItems([]);

		// Assert
		Assert.NotNull(value.Items);
		Assert.Empty(value.Items);
		Assert.Equal(string.Empty, value.Text);
		Assert.True(value.IsList);
	}

	/// <summary>A null list is refused with <see cref="ArgumentNullException"/>.</summary>
	[Fact]
	public void FromItems_NullList_ThrowsArgumentNullException()
	{
		// Arrange
		IReadOnlyList<string>? items = null;

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => FieldValue.FromItems(items!));
	}

	/// <summary>A null item is refused with <see cref="ArgumentException"/> wherever it stands in the list.</summary>
	/// <param name="position">The position of the null item in a list of three.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void FromItems_ListWithANullItem_ThrowsArgumentException(int position)
	{
		// Arrange
		string[] items = ["a", "b", "c"];
		items[position] = null!;

		// Act & Assert
		Assert.ThrowsAny<ArgumentException>(() => FieldValue.FromItems(items));
	}

	/// <summary>The list is copied: emptying the caller's list afterwards leaves the value as it was.</summary>
	[Fact]
	public void FromItems_CallerEmptiesTheListAfterwards_ValueKeepsItsItems()
	{
		// Arrange
		List<string> source = ["one", "two"];
		FieldValue value = FieldValue.FromItems(source);

		// Act
		source.Clear();

		// Assert
		Assert.Equal(2, value.Items.Count);
		Assert.Equal("one", value.Items[0]);
		Assert.Equal("two", value.Items[1]);
		Assert.Equal(FieldValue.FromItems(["one", "two"]), value);
	}

	/// <summary>The list is copied: overwriting the elements of a caller's array afterwards leaves the value as it was.</summary>
	[Fact]
	public void FromItems_CallerOverwritesTheArrayAfterwards_ValueKeepsItsItems()
	{
		// Arrange
		string[] source = ["one", "two"];
		FieldValue value = FieldValue.FromItems(source);

		// Act
		source[0] = "changed";
		source[1] = "changed";

		// Assert
		Assert.Equal(["one", "two"], value.Items.ToArray());
	}

	/// <summary>The items of a list cannot be modified through the interface that exposes them.</summary>
	[Fact]
	public void Items_OfAList_CannotBeModifiedThroughTheInterface()
	{
		// Arrange
		FieldValue value = FieldValue.FromItems(["a"]);

		// Act & Assert
		AssertReadOnly(value.Items, "x");
		Assert.Equal(["a"], value.Items.ToArray());
	}

	// ---- The default value --------------------------------------------------------------------------------------

	/// <summary><c>default(FieldValue)</c> is the empty scalar; the facts are checked in the order in which section 8.3 lists them.</summary>
	[Fact]
	public void Default_FieldValue_IsTheEmptyScalar()
	{
		// Arrange & Act
		FieldValue value = default;

		// Assert
		Assert.False(value.IsList);
		Assert.Equal(string.Empty, value.Text);
		Assert.Empty(value.Items);
		Assert.NotNull(value.Text);
		Assert.NotNull(value.Items);
	}

	/// <summary><see cref="FieldValue.Text"/> and <see cref="FieldValue.Items"/> are never null, whatever the kind of the value.</summary>
	[Fact]
	public void TextAndItems_OfEveryKindOfValue_AreNeverNull()
	{
		// Arrange
		FieldValue[] values =
		[
			default,
			FieldValue.FromText(string.Empty),
			FieldValue.FromText("x"),
			FieldValue.FromItems([]),
			FieldValue.FromItems(["x"]),
		];

		// Act & Assert
		foreach (FieldValue value in values)
		{
			Assert.NotNull(value.Text);
			Assert.NotNull(value.Items);
		}
	}

	// ---- ToString -----------------------------------------------------------------------------------------------

	/// <summary><see cref="FieldValue.ToString"/> of a scalar is its text, quotes and backslashes untouched.</summary>
	/// <param name="text">The text of the scalar.</param>
	[Theory]
	[InlineData("")]
	[InlineData("hello world")]
	[InlineData("say \"hi\"")]
	[InlineData("back\\slash")]
	public void ToString_Scalar_IsTheText(string text)
	{
		// Arrange
		FieldValue value = FieldValue.FromText(text);

		// Act
		string rendered = value.ToString();

		// Assert
		Assert.Equal(text, rendered);
	}

	/// <summary><see cref="FieldValue.ToString"/> of the default value is the empty text.</summary>
	[Fact]
	public void ToString_DefaultValue_IsEmpty()
	{
		// Act
		string rendered = default(FieldValue).ToString();

		// Assert
		Assert.Equal(string.Empty, rendered);
	}

	/// <summary><see cref="FieldValue.ToString"/> of a list writes the items in double quotes, separated by a comma and a space, inside square brackets.</summary>
	[Fact]
	public void ToString_List_WritesQuotedItemsSeparatedByCommasInBrackets()
	{
		// Act
		string several = FieldValue.FromItems(["a", "b", "c"]).ToString();
		string single = FieldValue.FromItems(["a"]).ToString();
		string emptyItem = FieldValue.FromItems([string.Empty]).ToString();

		// Assert
		Assert.Equal("[\"a\", \"b\", \"c\"]", several);
		Assert.Equal("[\"a\"]", single);
		Assert.Equal("[\"\"]", emptyItem);
	}

	/// <summary><see cref="FieldValue.ToString"/> of an empty list is a pair of square brackets.</summary>
	[Fact]
	public void ToString_EmptyList_IsAPairOfBrackets()
	{
		// Act
		string rendered = FieldValue.FromItems([]).ToString();

		// Assert
		Assert.Equal("[]", rendered);
	}

	/// <summary>A double quote and a backslash inside an item are written with a backslash before them.</summary>
	[Fact]
	public void ToString_ItemWithAQuoteAndABackslash_EscapesBothWithABackslash()
	{
		// Arrange
		FieldValue value = FieldValue.FromItems(["say \"hi\"", "back\\slash"]);

		// Act
		string rendered = value.ToString();

		// Assert
		Assert.Equal("[\"say \\\"hi\\\"\", \"back\\\\slash\"]", rendered);
	}

	// ---- Immutability -------------------------------------------------------------------------------------------

	/// <summary>Using every member of a value leaves it equal to a copy taken before.</summary>
	[Fact]
	public void Members_UsedOneAfterTheOther_NeverChangeTheValue()
	{
		// Arrange
		FieldValue value = FieldValue.FromItems(["a", "b"]);
		FieldValue copy = value;

		// Act
		_ = value.ToString();
		_ = value.GetHashCode();
		_ = value.Text;
		_ = value.Items.Count;
		_ = value.IsList;

		// Assert
		Assert.True(copy == value);
		Assert.Equal(["a", "b"], value.Items.ToArray());
		Assert.Equal(string.Empty, value.Text);
	}
}
