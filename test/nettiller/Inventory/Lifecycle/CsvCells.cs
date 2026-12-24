// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// A strict RFC 4180 reader for the writer tests: it fails the test on a quote a spreadsheet would read another way, so that a cell the writer did not quote
/// cannot pass. It gives the cells of all rows, because the tests do not depend on where the writer puts a section.
/// </summary>
internal static class CsvCells
{
	public static List<string> Read(string text)
	{
		List<string> cells = [];
		int position = 0;
		while (position < text.Length)
		{
			cells.Add(text[position] == '"' ? ReadQuoted(text, ref position) : ReadPlain(text, ref position));
			if (position < text.Length)
			{
				SkipSeparator(text, ref position);
			}
		}

		return cells;
	}

	private static string ReadQuoted(string text, ref int position)
	{
		StringBuilder cell = new();
		position++;
		while (true)
		{
			Assert.True(position < text.Length, "A quoted cell is not closed.");
			if (text[position] != '"')
			{
				cell.Append(text[position++]);
			}
			else if (position + 1 < text.Length && text[position + 1] == '"')
			{
				cell.Append('"');
				position += 2;
			}
			else
			{
				position++;
				return cell.ToString();
			}
		}
	}

	private static string ReadPlain(string text, ref int position)
	{
		int start = position;
		while (position < text.Length && text[position] is not (',' or '\r' or '\n'))
		{
			Assert.True(text[position] != '"', "A quote stands in a cell that is not quoted.");
			position++;
		}

		return text[start..position];
	}

	private static void SkipSeparator(string text, ref int position)
	{
		if (text[position] == ',' || text[position] == '\n')
		{
			position++;
			return;
		}

		Assert.True(text.AsSpan(position).StartsWith("\r\n", StringComparison.Ordinal), "A cell is followed by something that ends neither a cell nor a row.");
		position += 2;
	}
}
