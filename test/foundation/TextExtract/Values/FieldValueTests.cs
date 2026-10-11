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
public sealed class FieldValueTests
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

	// ---- Equality -----------------------------------------------------------------------------------------------

	/// <summary>The default value equals the empty scalar made from an empty text, by every way of comparing.</summary>
	[Fact]
	public void Equals_DefaultAndTheEmptyScalar_AreEqual()
	{
		// Arrange
		FieldValue empty = FieldValue.FromText(string.Empty);

		// Act & Assert
		Assert.True(default(FieldValue).Equals(empty));
		Assert.True(empty.Equals(default(FieldValue)));
		Assert.True(default(FieldValue) == empty);
		Assert.False(default(FieldValue) != empty);
	}

	/// <summary>Two scalars with the same text are equal by every way of comparing, and a value equals itself.</summary>
	[Fact]
	public void Equals_ScalarsWithTheSameText_AreEqualByEveryOperator()
	{
		// Arrange
		FieldValue first = FieldValue.FromText("abc");
		FieldValue second = FieldValue.FromText("ab" + "c");

		// Act & Assert
		Assert.True(first == second);
		Assert.False(first != second);
		Assert.True(first.Equals(second));
		Assert.True(second.Equals(first));
		Assert.True(first.Equals((object)second));
		Assert.True(first.Equals(first));
	}

	/// <summary>Two scalars with different text are not equal: the comparison is ordinal, so case, white space and normalization count.</summary>
	/// <param name="left">The text of the first scalar.</param>
	/// <param name="right">The text of the second scalar.</param>
	[Theory]
	[MemberData(nameof(DifferentTexts))]
	public void Equals_ScalarsWithDifferentText_AreNotEqual(string left, string right)
	{
		// Arrange
		FieldValue first = FieldValue.FromText(left);
		FieldValue second = FieldValue.FromText(right);

		// Act & Assert
		Assert.False(first.Equals(second));
		Assert.False(second.Equals(first));
		Assert.False(first == second);
		Assert.True(first != second);
	}

	/// <summary>Two lists with the same length and ordinally equal items in the same order are equal, empty lists included.</summary>
	[Fact]
	public void Equals_ListsWithTheSameItemsInTheSameOrder_AreEqual()
	{
		// Arrange
		FieldValue first = FieldValue.FromItems(["a", string.Empty, "b"]);
		List<string> items = ["a", string.Empty, "b"];
		FieldValue second = FieldValue.FromItems(items);
		List<string> noItems = [];

		// Act & Assert
		Assert.True(first == second);
		Assert.True(first.Equals(second));
		Assert.True(second.Equals((object)first));
		Assert.True(FieldValue.FromItems([]) == FieldValue.FromItems([]));
		Assert.False(FieldValue.FromItems([]) != FieldValue.FromItems(noItems));
	}

	/// <summary>Two lists that differ in order, length, case, repetition, or in an empty item against none are not equal.</summary>
	[Fact]
	public void Equals_ListsThatDiffer_AreNotEqual()
	{
		// Act & Assert
		foreach ((string[] left, string[] right) in DIFFERENT_LISTS)
		{
			FieldValue first = FieldValue.FromItems(left);
			FieldValue second = FieldValue.FromItems(right);
			string label = "[" + string.Join('|', left) + "] against [" + string.Join('|', right) + "]";
			Assert.False(first.Equals(second), label);
			Assert.False(second.Equals(first), label);
			Assert.False(first == second, label);
			Assert.True(first != second, label);
		}
	}

	/// <summary>A scalar is never equal to a list, even when its text is the only item of the list, whichever side is asked.</summary>
	[Fact]
	public void Equals_ScalarAndListHoldingTheSameText_AreNotEqual()
	{
		// Arrange
		FieldValue scalar = FieldValue.FromText("x");
		FieldValue list = FieldValue.FromItems(["x"]);

		// Act & Assert
		Assert.True(scalar != list);
		Assert.True(list != scalar);
		Assert.False(scalar == list);
		Assert.False(list.Equals(scalar));
		Assert.False(scalar.Equals(list));
		Assert.False(scalar.Equals((object)list));
		Assert.False(list.Equals((object)scalar));
	}

	/// <summary>The empty scalar is not equal to the empty list, nor is the default value.</summary>
	[Fact]
	public void Equals_EmptyListAndEmptyScalar_AreNotEqual()
	{
		// Arrange
		FieldValue emptyList = FieldValue.FromItems([]);

		// Act & Assert
		Assert.NotEqual(FieldValue.FromText(string.Empty), emptyList);
		Assert.NotEqual(emptyList, FieldValue.FromText(string.Empty));
		Assert.True(default(FieldValue) != emptyList);
		Assert.False(emptyList.Equals(default(FieldValue)));
	}

	/// <summary>The untyped <c>Equals</c> is true only for an equal <see cref="FieldValue"/>: a null, a string or a number never matches.</summary>
	[Fact]
	public void Equals_BoxedArgument_IsTrueOnlyForAnEqualFieldValue()
	{
		// Arrange
		FieldValue value = FieldValue.FromText("x");
		object equalValue = FieldValue.FromText("x");
		object otherValue = FieldValue.FromItems(["x"]);

		// Act & Assert
		Assert.False(value.Equals(null));
		Assert.False(value.Equals("x"));
		Assert.False(value.Equals(42));
		Assert.False(value.Equals(otherValue));
		Assert.True(value.Equals(equalValue));
	}

	// ---- Hash consistency ---------------------------------------------------------------------------------------

	/// <summary>Values that are equal give the same hash code, whether they are scalars, lists, empty or the default value.</summary>
	[Fact]
	public void GetHashCode_EqualValues_GiveTheSameHashCode()
	{
		// Arrange
		List<string> items = ["a", "b"];
		List<string> noItems = [];
		(FieldValue Left, FieldValue Right)[] equalPairs =
		[
			(FieldValue.FromText("abc"), FieldValue.FromText("abc")),
			(default, FieldValue.FromText(string.Empty)),
			(FieldValue.FromItems(["a", "b"]), FieldValue.FromItems(items)),
			(FieldValue.FromItems([]), FieldValue.FromItems(noItems)),
			(FieldValue.FromItems([string.Empty]), FieldValue.FromItems([string.Empty])),
		];

		// Act & Assert
		foreach ((FieldValue left, FieldValue right) in equalPairs)
		{
			Assert.True(left.Equals(right));
			Assert.Equal(left.GetHashCode(), right.GetHashCode());
		}
	}

	/// <summary>The hash code of a value does not change from one call to the next.</summary>
	[Fact]
	public void GetHashCode_SameValueCalledTwice_IsStable()
	{
		// Arrange
		FieldValue list = FieldValue.FromItems(["a", "b"]);
		FieldValue scalar = FieldValue.FromText("a");

		// Act
		int firstList = list.GetHashCode();
		int firstScalar = scalar.GetHashCode();

		// Assert
		Assert.Equal(firstList, list.GetHashCode());
		Assert.Equal(firstScalar, scalar.GetHashCode());
	}

	/// <summary>Values work as keys of a set: equal values collapse into one entry and values that are not equal stay apart.</summary>
	[Fact]
	public void HashSet_OfValues_FollowsValueEquality()
	{
		// Arrange
		HashSet<FieldValue> set =
		[
			default,
			FieldValue.FromText(string.Empty),
			FieldValue.FromItems([]),
			FieldValue.FromItems([]),
			FieldValue.FromText("x"),
			FieldValue.FromItems(["x"]),
			FieldValue.FromItems(["x"]),
			FieldValue.FromText("x"),
		];

		// Act & Assert
		Assert.Equal(4, set.Count);
		Assert.Contains(FieldValue.FromText("x"), set);
		Assert.Contains(FieldValue.FromItems(["x"]), set);
		Assert.Contains(FieldValue.FromItems([]), set);
		Assert.Contains(default(FieldValue), set);
		Assert.DoesNotContain(FieldValue.FromText("y"), set);
	}

	/// <summary>A separately built equal value finds the entry of a dictionary, and a scalar does not find the entry of a list.</summary>
	[Fact]
	public void Dictionary_KeyedByValues_FindsEntriesByEquality()
	{
		// Arrange
		List<string> sameItems = ["x", "y"];
		Dictionary<FieldValue, string> map = new()
		{
			[FieldValue.FromText("x")] = "scalar",
			[FieldValue.FromItems(["x", "y"])] = "list",
		};

		// Act
		bool foundScalar = map.TryGetValue(FieldValue.FromText("x"), out string? scalarEntry);
		bool foundList = map.TryGetValue(FieldValue.FromItems(sameItems), out string? listEntry);
		bool foundOther = map.ContainsKey(FieldValue.FromItems(["x"]));

		// Assert
		Assert.True(foundScalar);
		Assert.Equal("scalar", scalarEntry);
		Assert.True(foundList);
		Assert.Equal("list", listEntry);
		Assert.False(foundOther);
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
