// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// The standard tags and the formats of their arguments.
/// </summary>
/// <remarks>
/// <para>
/// The arguments come from untrusted documents. Every format is read in one pass, or its length is checked first, so the
/// work is bounded by the length of the argument.
/// </para>
/// </remarks>
internal static partial class StandardTags
{
	/// <summary>Says whether a name is that of a standard tag, compared exactly.</summary>
	/// <param name="name">The tag name, without <c>@</c>.</param>
	/// <returns><see langword="true"/> for a standard tag.</returns>
	internal static bool IsStandard(string name)
		=> name is "duration" or "datetime" or "date" or "time" or "decimal" or "uuid" or "ip" or "uri" or "hex" or "b64" or "f64";

	/// <summary>Says whether a name can be that of a user tag: identifiers joined by dots, and no standard tag.</summary>
	/// <param name="name">The tag name, without <c>@</c>.</param>
	/// <returns><see langword="true"/> when a tagged value can have the name.</returns>
	internal static bool IsUserTagName(string name)
	{
		bool startOfSegment = true;
		foreach (char value in name)
		{
			if (startOfSegment ? !(char.IsAsciiLetter(value) || value == '_') : !(char.IsAsciiLetterOrDigit(value) || value is '_' or '-' or '.'))
			{
				return false;
			}

			startOfSegment = value == '.';
		}

		return !startOfSegment && !IsStandard(name);
	}
}
