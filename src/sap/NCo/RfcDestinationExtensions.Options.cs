// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo;

public static partial class RfcDestinationExtensions
{
	/// <summary>The length of one row of the <c>OPTIONS</c> table of <c>RFC_READ_TABLE</c> (<c>RFC_DB_OPT-TEXT</c>).</summary>
	private const int OPTIONS_ROW_LENGTH = 72;

	/// <summary>
	/// Splits a <c>WHERE</c> clause into rows for the <c>OPTIONS</c> table of <c>RFC_READ_TABLE</c>.
	/// </summary>
	/// <param name="query">The <c>WHERE</c> clause.</param>
	/// <returns>Rows of at most 72 characters that together are <paramref name="query"/>, without blanks that carry no meaning.</returns>
	/// <exception cref="ArgumentException">
	/// Thrown when a word outside a quoted value is too long for one row, or when a row that continues a quoted value has a <c>"</c>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// SAP rejects a name or an operator that continues on the next row, so a row ends at white space outside a quoted value. A quoted value may continue on the next row, and is
	/// cut only when no such white space leads to progress. No later row starts with <c>*</c>, which SAP reads as a comment line, even inside a quoted value.
	/// </para>
	/// </remarks>
	internal static IReadOnlyList<string> SplitIntoOptionRows(string query)
	{
		// Blanks around the clause mean nothing.
		query = query.Trim();
		List<string> rows = [];
		int start = 0;
		char openQuote = '\0';
		while (query.Length - start > OPTIONS_ROW_LENGTH)
		{
			int limit = start + OPTIONS_ROW_LENGTH;
			int wordCut = -1;
			int valueCut = -1;
			char quoteAtValueCut = '\0';
			char quote = openQuote;
			bool hasText = false;

			// 'quote' and 'hasText' describe the row that would end before index i.
			for (int i = start; i <= limit; i++)
			{
				if (i > start && query[i] != '*')
				{
					if (quote != '\0')
					{
						valueCut = i;
						quoteAtValueCut = quote;
					}
					else if (hasText && (char.IsWhiteSpace(query[i]) || char.IsWhiteSpace(query[i - 1])))
					{
						wordCut = i;
					}
				}

				char current = query[i];
				hasText |= !char.IsWhiteSpace(current);
				if (quote == '\0' && current is '\'' or '`')
				{
					quote = current;
				}
				else if (current == quote)
				{
					quote = '\0';
				}
			}

			int cut = wordCut >= 0 ? wordCut : valueCut;
			if (cut < 0)
			{
				// The clause is not quoted in the message: it may hold data.
				throw new ArgumentException($"The query has a word of more than {OPTIONS_ROW_LENGTH} characters outside a quoted value, which RFC_READ_TABLE cannot take.", nameof(query));
			}

			AddRow(query[start..cut]);
			openQuote = wordCut >= 0 ? '\0' : quoteAtValueCut;
			start = cut;

			// One blank separates two words; more of them could fill a row on their own.
			while (openQuote == '\0' && char.IsWhiteSpace(query[start]) && char.IsWhiteSpace(query[start + 1]))
			{
				start++;
			}
		}

		AddRow(query[start..]);
		return rows;

		// SAP starts a comment at '"' on a row that continues a quoted value, and can then drop the conditions that follow.
		void AddRow(string row)
		{
			if (openQuote != '\0' && row.Contains('"', StringComparison.Ordinal))
			{
				throw new ArgumentException($"The query has a '\"' too far into a quoted value of more than {OPTIONS_ROW_LENGTH} characters, which RFC_READ_TABLE cannot take.", nameof(query));
			}

			rows.Add(row);
		}
	}
}
