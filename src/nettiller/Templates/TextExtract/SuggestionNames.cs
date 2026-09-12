// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// Makes the field names of a suggestion from the words that name the columns or keys of the sample.
/// </summary>
/// <remarks>
/// <para>
/// A name is the words in upper case with an underscore for each run of other characters, cut to forty characters. A word that leaves no letter gives a positional name (<c>COLUMN_1</c>), a word that starts with a digit
/// gets an underscore in front because a name may not start with a digit (<c>_5MIN</c>), and a name that an earlier field has, ignoring case, gets a number (<c>STATUS_2</c>). Upper case also keeps every name clear of the reserved words,
/// which are lower case.
/// </para>
/// </remarks>
internal static class SuggestionNames
{
	private const int MAX_NAME_CHARS = 40;
	private const string POSITIONAL_PREFIX = "COLUMN";

	/// <summary>Makes a unique name for each label.</summary>
	/// <param name="labels">The labels, one for each field, in order; an empty label gets a positional name.</param>
	/// <returns>The names, in the order of the labels.</returns>
	internal static List<string> Create(IReadOnlyList<string> labels)
	{
		ArgumentNullException.ThrowIfNull(labels);

		List<string> names = [];
		HashSet<string> used = new(StringComparer.OrdinalIgnoreCase);
		for (int index = 0; index < labels.Count; index++)
		{
			string name = Normalize(labels[index]);
			if (name.Length == 0)
			{
				name = POSITIONAL_PREFIX + "_" + (index + 1).ToString(CultureInfo.InvariantCulture);
			}

			string candidate = name;
			int number = 2;
			while (!used.Add(candidate))
			{
				candidate = name + "_" + number.ToString(CultureInfo.InvariantCulture);
				number++;
			}

			names.Add(candidate);
		}

		return names;
	}

	private static string Normalize(string label)
	{
		StringBuilder name = new();
		foreach (char character in label)
		{
			if (char.IsAsciiLetterOrDigit(character))
			{
				name.Append(char.ToUpperInvariant(character));
			}
			else if (name.Length > 0 && name[^1] != '_')
			{
				name.Append('_');
			}
		}

		if (name.Length > 0 && char.IsAsciiDigit(name[0]))
		{
			name.Insert(0, '_');
		}

		if (name.Length > MAX_NAME_CHARS)
		{
			name.Length = MAX_NAME_CHARS;
		}

		return name.ToString().TrimEnd('_');
	}
}
