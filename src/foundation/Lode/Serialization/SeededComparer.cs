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
		// HashCode is seeded for each process; every bit of the value goes into it.
		=> (object)obj switch
		{
			Enum value => Hash(value.GetTypeCode() == TypeCode.UInt64
				? Convert.ToUInt64(value, CultureInfo.InvariantCulture)
				: unchecked((ulong)Convert.ToInt64(value, CultureInfo.InvariantCulture))),
			char value => Hash(value),
			sbyte value => Hash(unchecked((ulong)value)),
			byte value => Hash(value),
			short value => Hash(unchecked((ulong)value)),
			ushort value => Hash(value),
			int value => Hash(unchecked((ulong)value)),
			uint value => Hash(value),
			long value => Hash(unchecked((ulong)value)),
			ulong value => Hash(value),
			Int128 value => HashCode.Combine(Hash(unchecked((ulong)value)), Hash(unchecked((ulong)(value >> 64)))),
			UInt128 value => HashCode.Combine(Hash(unchecked((ulong)value)), Hash(unchecked((ulong)(value >> 64)))),
			BigInteger value => Hash(value.ToByteArray()),
			Guid value => Hash(value.ToByteArray()),
			_ => EqualityComparer<T>.Default.GetHashCode(obj),
		};

	private static int Hash(ulong value)
		=> HashCode.Combine(unchecked((uint)value), (uint)(value >> 32));

	private static int Hash(byte[] value)
	{
		HashCode hash = default;
		hash.AddBytes(value);
		return hash.ToHashCode();
	}
}
