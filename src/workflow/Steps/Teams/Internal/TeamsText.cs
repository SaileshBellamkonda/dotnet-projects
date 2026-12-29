// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Workflow.Steps.Teams.Internal;

/// <summary>Readies a text of a workflow or a user for an approval card.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class TeamsText
{
	private const string CUT_MARK = " [cut]";

	/// <summary>Takes out what could change how a text reads, and cuts it to a length.</summary>
	/// <param name="text">The text.</param>
	/// <param name="maxLength">The longest result, in UTF-16 characters.</param>
	/// <param name="singleLine">Whether a line break becomes a space.</param>
	/// <returns>
	/// The text with control characters written as spaces and the characters that change the direction of writing left out. A longer text is cut
	/// between two characters and ends in <c>[cut]</c>.
	/// </returns>
	public static string Plain(string text, int maxLength, bool singleLine)
	{
		StringBuilder result = new();

		// How much of the result stays when the mark of a cut has to follow
		int kept = 0;
		foreach (Rune rune in text.EnumerateRunes())
		{
			string shown = Shown(rune, singleLine);
			if (result.Length + shown.Length > maxLength)
			{
				result.Length = kept;
				return result.Append(CUT_MARK).ToString();
			}

			_ = result.Append(shown);
			if (result.Length <= maxLength - CUT_MARK.Length)
			{
				kept = result.Length;
			}
		}

		return result.ToString();
	}

	private static string Shown(Rune rune, bool singleLine) => rune.Value switch
	{
		'\n' or 0x2028 or 0x2029 => singleLine ? " " : "\n",
		'\r' => string.Empty,

		// Marks, embeddings, overrides and isolates, which can show a text in another order than it is written
		0x061C or 0x200E or 0x200F or (>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069) => string.Empty,
		_ => Rune.IsControl(rune) ? " " : rune.ToString(),
	};
}
