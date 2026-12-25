// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections.Paging;

/// <summary>Reads the address of the next page from the values of a <c>Link</c> header, as RFC 8288 writes them.</summary>
internal static class LinkHeader
{
	/// <summary>Finds the first link whose relation is <c>next</c>.</summary>
	/// <param name="value">One value of the header, which can hold several links.</param>
	/// <returns>The target as written, or <see langword="null"/> when no link has the relation.</returns>
	public static string? Next(string value)
	{
		int position = 0;
		while ((position = value.IndexOf('<', position)) >= 0)
		{
			int end = value.IndexOf('>', position);
			if (end < 0)
			{
				break;
			}

			string target = value[(position + 1)..end];
			position = end + 1;
			if (HasNextRelation(value, ref position))
			{
				return target;
			}
		}

		return null;
	}

	// Reads the parameters of one link up to the comma that ends it. Only the first "rel" of a link counts.
	private static bool HasNextRelation(string value, ref int position)
	{
		bool? next = null;
		while (position < value.Length && value[position] != ',')
		{
			if (value[position] is ';' or ' ' or '\t')
			{
				position++;
				continue;
			}

			int start = position;
			while (position < value.Length && value[position] is not ('=' or ';' or ','))
			{
				position++;
			}

			string name = value[start..position].Trim();
			string parameter = string.Empty;
			if (position < value.Length && value[position] == '=')
			{
				position++;
				parameter = ReadValue(value, ref position);
			}

			if (name.Equals("rel", StringComparison.OrdinalIgnoreCase))
			{
				next ??= parameter.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains("next", StringComparer.OrdinalIgnoreCase);
			}
		}

		return next is true;
	}

	// A quoted value can hold commas, semicolons and angle brackets
	private static string ReadValue(string value, ref int position)
	{
		while (position < value.Length && value[position] is ' ' or '\t')
		{
			position++;
		}

		if (position < value.Length && value[position] == '"')
		{
			StringBuilder text = new();
			for (position++; position < value.Length && value[position] != '"'; position++)
			{
				if (value[position] == '\\' && position + 1 < value.Length)
				{
					position++;
				}

				_ = text.Append(value[position]);
			}

			position++;
			return text.ToString();
		}

		int start = position;
		while (position < value.Length && value[position] is not (';' or ','))
		{
			position++;
		}

		return value[start..position].Trim();
	}
}
