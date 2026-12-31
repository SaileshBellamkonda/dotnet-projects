// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// The equality of the default comparer, with hash codes of numbers, characters and identifiers that a sender cannot
/// predict. The hash codes the runtime gives these types are fixed, so chosen keys could all share one.
/// </summary>
/// <typeparam name="T">The type compared; other values keep their own hash codes, which for strings are random already.</typeparam>
internal sealed class SeededComparer<T> : IEqualityComparer<T>
{
	/// <summary>Gets the one instance.</summary>
	/// <value>The comparer.</value>
	public static SeededComparer<T> Instance { get; } = new();

	/// <inheritdoc/>
	public bool Equals(T? x, T? y)
		=> EqualityComparer<T>.Default.Equals(x, y);

	/// <inheritdoc/>
	public int GetHashCode([DisallowNull] T obj)
	{
		// HashCode is seeded for each process; every bit of the value goes into it.
		switch ((object)obj)
		{
			case Enum value:
				return Hash(value.GetTypeCode() == TypeCode.UInt64
					? Convert.ToUInt64(value, CultureInfo.InvariantCulture)
					: unchecked((ulong)Convert.ToInt64(value, CultureInfo.InvariantCulture)));
			case char value:
				return Hash(value);
			case sbyte value:
				return Hash(unchecked((ulong)value));
			case byte value:
				return Hash(value);
			case short value:
				return Hash(unchecked((ulong)value));
			case ushort value:
				return Hash(value);
			case int value:
				return Hash(unchecked((ulong)value));
			case uint value:
				return Hash(value);
			case long value:
				return Hash(unchecked((ulong)value));
			case ulong value:
				return Hash(value);
			case Int128 value:
				return HashCode.Combine(Hash(unchecked((ulong)value)), Hash(unchecked((ulong)(value >> 64))));
			case UInt128 value:
				return HashCode.Combine(Hash(unchecked((ulong)value)), Hash(unchecked((ulong)(value >> 64))));
			case BigInteger value:
				return Hash(value.ToByteArray());
			case Guid value:
				return Hash(value.ToByteArray());
			default:
				return EqualityComparer<T>.Default.GetHashCode(obj);
		}
	}

	private static int Hash(ulong value)
		=> HashCode.Combine(unchecked((uint)value), (uint)(value >> 32));

	private static int Hash(byte[] value)
	{
		HashCode hash = default;
		hash.AddBytes(value);
		return hash.ToHashCode();
	}
}
