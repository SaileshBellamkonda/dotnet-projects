// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The grammar of the name of a typed operation: 1 to 64 lower-case ASCII letters, digits, dots or hyphens.
/// </summary>
internal static class OperationNames
{
	/// <summary>The most characters a name has.</summary>
	internal const int MAX_LENGTH = 64;

	private const string INVALID_NAME_MESSAGE = "An operation name is 1 to 64 lower-case ASCII letters, digits, dots or hyphens.";

	/// <summary>Requires that a string is an operation name.</summary>
	/// <param name="name">The string.</param>
	/// <returns><paramref name="name"/>.</returns>
	/// <exception cref="ArgumentException"><paramref name="name"/> is outside the grammar; the message is fixed and never quotes the string.</exception>
	internal static string Check(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		return IsValid(name) ? name : throw new ArgumentException(INVALID_NAME_MESSAGE, nameof(name));
	}

	internal static bool IsValid([NotNullWhen(true)] string? name)
	{
		if (name is null || name.Length is 0 or > MAX_LENGTH)
		{
			return false;
		}

		foreach (char character in name)
		{
			if (!char.IsAsciiLetterLower(character) && !char.IsAsciiDigit(character) && character != '.' && character != '-')
			{
				return false;
			}
		}

		return true;
	}
}
