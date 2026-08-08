// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// The closed table of the type words that may follow <c>as</c> in a field of a template of format version 2 or later.
/// </summary>
/// <remarks>
/// <para>
/// A type word is written in lower case and compared case-sensitively. The table has eleven words, of which <c>decimal</c>,
/// <c>cidr4</c> and <c>cidr6</c> are words of format version 3 only, and no word for <see cref="FieldType.Text"/>: a field is a
/// text field by not having an <c>as</c> option. The words are not keywords and are not reserved; they are read only as the word
/// after <c>as</c>.
/// </para>
/// </remarks>
internal static class FieldTypeWords
{
	/// <summary>
	/// Looks up the type that a word names.
	/// </summary>
	/// <param name="word">The word to look up, compared case-sensitively.</param>
	/// <param name="formatVersion">The format version in force; the words of version 3 are not in the table of an older version.</param>
	/// <param name="type">The type of the word, or <see cref="FieldType.Text"/> when the word is not in the table.</param>
	/// <returns><see langword="true"/> when the word is a type word of the version.</returns>
	internal static bool TryParse(string word, int formatVersion, out FieldType type)
	{
		type = word switch
		{
			"int" => FieldType.Int,
			"uint" => FieldType.UInt,
			"bool" => FieldType.Bool,
			"ipv4" => FieldType.IPv4,
			"ipv6" => FieldType.IPv6,
			"mac" => FieldType.Mac,
			"duration" => FieldType.Duration,
			"bytes" => FieldType.Bytes,
			"decimal" when formatVersion >= 3 => FieldType.Decimal,
			"cidr4" when formatVersion >= 3 => FieldType.Cidr4,
			"cidr6" when formatVersion >= 3 => FieldType.Cidr6,
			_ => FieldType.Text,
		};
		return type != FieldType.Text;
	}

	/// <summary>
	/// Gets the word that names a type.
	/// </summary>
	/// <param name="type">The type.</param>
	/// <returns>The lower-case word, or the empty text for <see cref="FieldType.Text"/>, which has none.</returns>
	internal static string GetWord(FieldType type) => type switch
	{
		FieldType.Int => "int",
		FieldType.UInt => "uint",
		FieldType.Bool => "bool",
		FieldType.IPv4 => "ipv4",
		FieldType.IPv6 => "ipv6",
		FieldType.Mac => "mac",
		FieldType.Duration => "duration",
		FieldType.Bytes => "bytes",
		FieldType.Decimal => "decimal",
		FieldType.Cidr4 => "cidr4",
		FieldType.Cidr6 => "cidr6",
		_ => string.Empty,
	};
}
