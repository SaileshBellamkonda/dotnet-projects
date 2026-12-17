// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Values;

public sealed partial class FieldValueTests
{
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
}
