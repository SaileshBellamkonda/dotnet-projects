// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.CompilerServices;

namespace GoldBull.Logging;

/// <summary>
/// Unit tests for <see cref="LogValueFormatter"/>: how a collection is rendered into an interpolated string handler.
/// </summary>
/// <remarks>
/// <para>
/// Test categories:
/// <list type="bullet">
///   <item>Null, empty, single and many items</item>
///   <item>Null items and strings inside a collection</item>
///   <item>Formatting items with the handler's format provider</item>
///   <item>Nested enumerables and lazy sequences</item>
/// </list>
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class LogValueFormatterTests
{
	private static string Render(System.Collections.IEnumerable? values, string culture = "en-US")
	{
		DefaultInterpolatedStringHandler handler = new(0, 0, CultureInfo.GetCultureInfo(culture));

		LogValueFormatter.AppendEnumerable(ref handler, values);

		return handler.ToStringAndClear();
	}

	#region Constants

	/// <summary>
	/// Verifies that the text written for a null value is <c>(null)</c>.
	/// </summary>
	[Fact]
	public void NullText_IsParenthesizedNull()
	{
		// Assert
		Assert.Equal("(null)", LogValueFormatter.NULL_TEXT);
	}

	#endregion

	#region Null, empty and populated collections

	/// <summary>
	/// Verifies that a null collection is written as <c>(null)</c>.
	/// </summary>
	[Fact]
	public void AppendEnumerable_WithANullCollection_WritesNullText()
	{
		// Act
		string text = Render(null);

		// Assert
		Assert.Equal("(null)", text);
	}

	/// <summary>
	/// Verifies that an empty collection is written as an empty pair of brackets.
	/// </summary>
	[Fact]
	public void AppendEnumerable_WithAnEmptyCollection_WritesEmptyBrackets()
	{
		// Act
		string text = Render(Array.Empty<int>());

		// Assert
		Assert.Equal("[]", text);
	}

	/// <summary>
	/// Verifies that a single item is written without a separator.
	/// </summary>
	[Fact]
	public void AppendEnumerable_WithOneItem_WritesTheItemInBrackets()
	{
		// Act
		string text = Render(new List<int> { 42 });

		// Assert
		Assert.Equal("[42]", text);
	}

	/// <summary>
	/// Verifies that several items are separated by a comma and a space.
	/// </summary>
	[Fact]
	public void AppendEnumerable_WithManyItems_SeparatesThemWithCommaAndSpace()
	{
		// Act
		string text = Render(new List<int> { 1, 2, 3 });

		// Assert
		Assert.Equal("[1, 2, 3]", text);
	}

	/// <summary>
	/// Verifies that a sequence produced lazily is enumerated exactly once.
	/// </summary>
	[Fact]
	public void AppendEnumerable_WithALazySequence_EnumeratesItOnce()
	{
		// Arrange
		int enumerations = 0;

		IEnumerable<int> Numbers()
		{
			enumerations++;
			yield return 1;
			yield return 2;
		}

		// Act
		string text = Render(Numbers());

		// Assert
		Assert.Equal("[1, 2]", text);
		Assert.Equal(1, enumerations);
	}

	#endregion

	#region Null items and strings

	/// <summary>
	/// Verifies that a null item is written as <c>(null)</c> in its place.
	/// </summary>
	[Fact]
	public void AppendEnumerable_WithNullItems_WritesNullTextForEachOfThem()
	{
		// Act
		string text = Render(new object?[] { 1, null, 3, null });

		// Assert
		Assert.Equal("[1, (null), 3, (null)]", text);
	}

	/// <summary>
	/// Verifies that a collection of only a null item is written as a single <c>(null)</c> in brackets.
	/// </summary>
	[Fact]
	public void AppendEnumerable_WithOnlyANullItem_WritesBracketedNullText()
	{
		// Act
		string text = Render(new object?[] { null });

		// Assert
		Assert.Equal("[(null)]", text);
	}

	/// <summary>
	/// Verifies that strings inside the collection are items, not collections of characters.
	/// </summary>
	[Fact]
	public void AppendEnumerable_WithStringItems_WritesEachStringWhole()
	{
		// Act
		string text = Render(new[] { "ab", "cd", string.Empty });

		// Assert
		Assert.Equal("[ab, cd, ]", text);
	}

	/// <summary>
	/// Verifies the documented behavior when a string itself is passed as the collection: it is enumerated, so each character
	/// becomes an item. Callers pass collections; the generator never routes a string here.
	/// </summary>
	[Fact]
	public void AppendEnumerable_WithAStringAsTheCollection_WritesItsCharacters()
	{
		// Act
		string text = Render("abc");

		// Assert
		Assert.Equal("[a, b, c]", text);
	}

	#endregion

	#region Format provider

	/// <summary>
	/// Verifies that items are formatted with the handler's provider: a German handler writes a decimal comma.
	/// </summary>
	[Fact]
	public void AppendEnumerable_WithAGermanHandler_FormatsItemsWithACommaDecimalSeparator()
	{
		// Act
		string text = Render(new List<decimal> { 1234.5m }, "de-DE");

		// Assert
		Assert.Equal("[1234,5]", text);
	}

	/// <summary>
	/// Verifies that the same item is formatted with a decimal point when the handler carries an English provider.
	/// </summary>
	[Fact]
	public void AppendEnumerable_WithAnEnglishHandler_FormatsItemsWithAPointDecimalSeparator()
	{
		// Act
		string text = Render(new List<decimal> { 1234.5m }, "en-US");

		// Assert
		Assert.Equal("[1234.5]", text);
	}

	/// <summary>
	/// Verifies that every item of a mixed collection is formatted with the handler's provider.
	/// </summary>
	[Fact]
	public void AppendEnumerable_WithMixedItemsAndAGermanHandler_FormatsEveryFormattableItem()
	{
		// Arrange
		CultureInfo german = CultureInfo.GetCultureInfo("de-DE");
		DateTime date = new(2026, 10, 29, 8, 30, 0, DateTimeKind.Unspecified);

		// Act
		string text = Render(new object[] { 0.25, date, "x" }, "de-DE");

		// Assert
		Assert.Equal($"[{0.25.ToString(german)}, {date.ToString(german)}, x]", text);
		Assert.StartsWith("[0,25, 29.10.2026", text, StringComparison.Ordinal);
	}

	#endregion

	#region Nested enumerables

	/// <summary>
	/// Verifies the documented behavior for a nested collection: an item is rendered through its own <c>ToString</c> and is not
	/// expanded, so an array shows its type name.
	/// </summary>
	[Fact]
	public void AppendEnumerable_WithANestedCollection_WritesTheItemsToStringInsteadOfExpandingIt()
	{
		// Arrange
		int[] nested = [1, 2];

		// Act
		string text = Render(new object[] { nested, 3 });

		// Assert
		Assert.Equal("[System.Int32[], 3]", text);
	}

	/// <summary>
	/// Verifies that a nested object with its own <c>ToString</c> is rendered with it.
	/// </summary>
	[Fact]
	public void AppendEnumerable_WithANestedObjectOverridingToString_WritesThatText()
	{
		// Act
		string text = Render(new object[] { new KeyValuePair<string, int>("a", 1) });

		// Assert
		Assert.Equal("[[a, 1]]", text);
	}

	#endregion
}
