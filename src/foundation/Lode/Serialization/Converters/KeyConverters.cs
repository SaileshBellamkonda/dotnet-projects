// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

namespace GoldBull.Lode.Serialization.Converters;

/// <summary>
/// The key forms of the integer types, <see cref="char"/> and <see cref="System.Guid"/>.
/// </summary>
/// <remarks>
/// <para>
/// Supports the code that the source generator emits. It is not for direct use.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
[SuppressMessage(
	"Naming",
	"CA1720:Identifiers should not contain type names",
	Justification = "Each property is named after the type it converts.")]
public static class KeyConverters
{
	/// <summary>Gets the key form of <see cref="sbyte"/>.</summary>
	/// <value>The digits, without sign for a positive number or leading zeros.</value>
	public static LodeKeyInfo<sbyte> SByte { get; } = Integer<sbyte>();

	/// <summary>Gets the key form of <see cref="byte"/>.</summary>
	/// <value>The digits, without sign for a positive number or leading zeros.</value>
	public static LodeKeyInfo<byte> Byte { get; } = Integer<byte>();

	/// <summary>Gets the key form of <see cref="short"/>.</summary>
	/// <value>The digits, without sign for a positive number or leading zeros.</value>
	public static LodeKeyInfo<short> Int16 { get; } = Integer<short>();

	/// <summary>Gets the key form of <see cref="ushort"/>.</summary>
	/// <value>The digits, without sign for a positive number or leading zeros.</value>
	public static LodeKeyInfo<ushort> UInt16 { get; } = Integer<ushort>();

	/// <summary>Gets the key form of <see cref="int"/>.</summary>
	/// <value>The digits, without sign for a positive number or leading zeros.</value>
	public static LodeKeyInfo<int> Int32 { get; } = Integer<int>();

	/// <summary>Gets the key form of <see cref="uint"/>.</summary>
	/// <value>The digits, without sign for a positive number or leading zeros.</value>
	public static LodeKeyInfo<uint> UInt32 { get; } = Integer<uint>();

	/// <summary>Gets the key form of <see cref="long"/>.</summary>
	/// <value>The digits, without sign for a positive number or leading zeros.</value>
	public static LodeKeyInfo<long> Int64 { get; } = Integer<long>();

	/// <summary>Gets the key form of <see cref="ulong"/>.</summary>
	/// <value>The digits, without sign for a positive number or leading zeros.</value>
	public static LodeKeyInfo<ulong> UInt64 { get; } = Integer<ulong>();

	/// <summary>Gets the key form of <see cref="Int128"/>.</summary>
	/// <value>The digits, without sign for a positive number or leading zeros.</value>
	public static LodeKeyInfo<Int128> Int128 { get; } = Integer<Int128>();

	/// <summary>Gets the key form of <see cref="UInt128"/>.</summary>
	/// <value>The digits, without sign for a positive number or leading zeros.</value>
	public static LodeKeyInfo<UInt128> UInt128 { get; } = Integer<UInt128>();

	/// <summary>Gets the key form of <see cref="BigInteger"/>.</summary>
	/// <value>The digits, without sign for a positive number or leading zeros.</value>
	public static LodeKeyInfo<BigInteger> BigInteger { get; } = Integer<BigInteger>();

	/// <summary>Gets the key form of <see cref="char"/>.</summary>
	/// <value>One UTF-16 code unit.</value>
	public static LodeKeyInfo<char> Char { get; } = new(
		(string text, out char key) =>
		{
			key = text.Length == 1 ? text[0] : default;
			return text.Length == 1;
		},
		key => new string(key, 1));

	/// <summary>Gets the key form of <see cref="System.Guid"/>.</summary>
	/// <value>Lower case with hyphens.</value>
	public static LodeKeyInfo<Guid> Guid { get; } = new(
		(string text, out Guid key) => System.Guid.TryParseExact(text, "D", out key) && string.Equals(key.ToString("D"), text, StringComparison.Ordinal),
		key => key.ToString("D"));

	private static LodeKeyInfo<T> Integer<T>()
		where T : IBinaryInteger<T>
		=> new(
			(string text, [MaybeNullWhen(false)] out T key) =>
				T.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out key)
				&& string.Equals(key.ToString(null, CultureInfo.InvariantCulture), text, StringComparison.Ordinal),
			key => key.ToString(null, CultureInfo.InvariantCulture));
}
