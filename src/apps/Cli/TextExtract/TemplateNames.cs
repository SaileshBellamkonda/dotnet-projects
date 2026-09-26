// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The syntax of a template name: the file name of a legacy template without its extension.
/// </summary>
internal static class TemplateNames
{
	/// <summary>
	/// The longest valid template name, in characters.
	/// </summary>
	internal const int MAX_LENGTH = 128;

	/// <summary>
	/// Determines whether a name is a valid template name.
	/// </summary>
	/// <param name="name">The name, without the extension of the legacy file.</param>
	/// <returns>
	/// <see langword="true"/> when the name has at most <see cref="MAX_LENGTH"/> characters, starts with an ASCII letter,
	/// an ASCII digit or <c>_</c> and continues with those and <c>-</c> and <c>.</c>; otherwise <see langword="false"/>.
	/// </returns>
	internal static bool IsValid(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		if (name.Length is 0 or > MAX_LENGTH)
		{
			return false;
		}

		if (!char.IsAsciiLetterOrDigit(name[0]) && name[0] != '_')
		{
			return false;
		}

		for (int i = 1; i < name.Length; i++)
		{
			char c = name[i];
			if (!char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.'))
			{
				return false;
			}
		}

		return true;
	}
}
