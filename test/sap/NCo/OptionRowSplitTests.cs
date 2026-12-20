// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo;

/// <summary>
/// Tests of the split of a <c>WHERE</c> clause into the 72-character <c>OPTIONS</c> rows of <c>RFC_READ_TABLE</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OptionRowSplitTests
{
	/// <summary>
	/// Verifies that a clause of up to 72 characters stays in one row.
	/// </summary>
	/// <param name="length">The length of the clause.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(72)]
	public void SplitIntoOptionRows_ShortClause_KeepsOneRow(int length)
	{
		// Arrange
		string query = new('A', length);

		// Act
		IReadOnlyList<string> rows = RfcDestinationExtensions.SplitIntoOptionRows(query);

		// Assert
		Assert.Equal(query, Assert.Single(rows));
	}

	/// <summary>
	/// Verifies that no row break falls inside a name or an operator, wherever the 72nd character is.
	/// </summary>
	[Fact]
	public void SplitIntoOptionRows_AnyAlignment_BreaksOnlyAtWhiteSpaceOrInsideAQuotedValue()
	{
		for (int length = 1; length <= 72; length++)
		{
			// Arrange
			string query = new string('F', length) + " = 1 OR "
				+ string.Join(" OR ", Enumerable.Repeat("SPRAS <> 'E' AND LANDX = 'United Kingdom' AND NAME1 LIKE 'O''Brien *%'", 4));

			// Act
			IReadOnlyList<string> rows = RfcDestinationExtensions.SplitIntoOptionRows(query);

			// Assert
			AssertValidRows(query, rows);
		}
	}

	/// <summary>
	/// Verifies that blanks that would fill rows on their own are left out, and that one still separates the words.
	/// </summary>
	/// <param name="blanks">The number of blanks around and inside the clause.</param>
	[Theory]
	[InlineData(71)]
	[InlineData(72)]
	[InlineData(200)]
	public void SplitIntoOptionRows_LongRunsOfBlanks_KeepTheWordsApart(int blanks)
	{
		// Arrange
		string gap = new(' ', blanks);
		string query = $"{gap}SPRAS = 'E'{gap}OR{gap}SPRAS = 'D'{gap}";

		// Act
		IReadOnlyList<string> rows = RfcDestinationExtensions.SplitIntoOptionRows(query);

		// Assert
		Assert.All(rows, static row => Assert.False(string.IsNullOrWhiteSpace(row)));
		Assert.All(rows, static row => Assert.InRange(row.Length, 1, 72));
		Assert.Equal(["SPRAS", "=", "'E'", "OR", "SPRAS", "=", "'D'"], string.Concat(rows).Split(' ', StringSplitOptions.RemoveEmptyEntries));
	}

	/// <summary>
	/// Verifies that a quoted value longer than a row continues on the next row, and that no row starts with the comment character.
	/// </summary>
	[Fact]
	public void SplitIntoOptionRows_LongQuotedValue_SplitsTheValueWithoutACommentRow()
	{
		// Arrange
		string query = "TEXT = '" + new string('x', 64) + "**" + new string('y', 100) + "'";

		// Act
		IReadOnlyList<string> rows = RfcDestinationExtensions.SplitIntoOptionRows(query);

		// Assert
		Assert.Equal("TEXT = ", rows[0]);
		AssertValidRows(query, rows);
	}

	/// <summary>
	/// Verifies that a word too long for a row is rejected without quoting the clause.
	/// </summary>
	[Fact]
	public void SplitIntoOptionRows_WordLongerThanARow_ThrowsWithoutTheClause()
	{
		// Arrange
		string query = "SECRET = " + new string('9', 73);

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => RfcDestinationExtensions.SplitIntoOptionRows(query));

		// Assert
		Assert.Equal("query", exception.ParamName);
		Assert.DoesNotContain("SECRET", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a <c>"</c> on a row that continues a quoted value, which SAP reads as a comment, is rejected, and that one on the first row of the value is kept.
	/// </summary>
	[Fact]
	public void SplitIntoOptionRows_QuoteMarkOnAContinuedRow_Throws()
	{
		// Arrange
		string later = "A = 'x' AND B = '" + new string('y', 100) + "\"'";
		string early = "A = 'x\"" + new string('y', 100) + "'";

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => RfcDestinationExtensions.SplitIntoOptionRows(later));
		IReadOnlyList<string> rows = RfcDestinationExtensions.SplitIntoOptionRows(early);

		// Assert
		Assert.Equal("query", exception.ParamName);
		AssertValidRows(early, rows);
	}

	/// <summary>
	/// Asserts that <paramref name="rows"/> are rows that SAP reads as <paramref name="query"/>.
	/// </summary>
	/// <param name="query">The clause that was split.</param>
	/// <param name="rows">The rows.</param>
	private static void AssertValidRows(string query, IReadOnlyList<string> rows)
	{
		Assert.Equal(query, string.Concat(rows));
		Assert.All(rows, static row => Assert.InRange(row.Length, 1, 72));
		Assert.All(rows.Skip(1), static row => Assert.False(row.StartsWith('*'), "A row starts with the comment character."));

		int position = 0;
		foreach (string row in rows.Take(rows.Count - 1))
		{
			position += row.Length;
			bool insideValue = query[..position].Count(static c => c == '\'') % 2 == 1;
			bool betweenWords = char.IsWhiteSpace(query[position]) || char.IsWhiteSpace(query[position - 1]);
			Assert.True(insideValue || betweenWords, $"A row break splits a word at position {position}.");
		}
	}
}
