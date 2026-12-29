// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Protocol.Fuzzing;

/// <summary>Damages an input the ways a hostile or broken peer would.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A fuzz case has to come out the same from its seed.")]
internal static class Mutator
{
	public static byte[] Bytes(Random random, int length)
	{
		byte[] bytes = new byte[length];
		random.NextBytes(bytes);

		return bytes;
	}

	/// <summary>Applies one to four changes: bits, bytes, lengths, cuts, additions and repeats.</summary>
	public static byte[] Mutate(Random random, ReadOnlySpan<byte> input)
	{
		List<byte> bytes = [.. input];

		for (int change = random.Next(1, 5); change > 0; change--)
		{
			int at = bytes.Count == 0 ? 0 : random.Next(bytes.Count);

			switch (random.Next(bytes.Count == 0 ? 1 : 7))
			{
				case 0:
					bytes.InsertRange(at, Bytes(random, random.Next(1, 40)));

					break;
				case 1:
					bytes[at] ^= (byte)(1 << random.Next(8));

					break;
				case 2:
					bytes[at] = Interesting(random);

					break;
				case 3:
					bytes.RemoveRange(at, random.Next(1, bytes.Count - at + 1));

					break;
				case 4:
					bytes.RemoveRange(at, bytes.Count - at);

					break;
				case 5:
					bytes.InsertRange(at, bytes.GetRange(at, random.Next(1, Math.Min(64, bytes.Count - at) + 1)));

					break;
				default:
					WriteLength(random, bytes, at);

					break;
			}
		}

		return [.. bytes];
	}

	// Separators, ends and the edges of the ranges the protocol allows.
	private static byte Interesting(Random random)
	{
		ReadOnlySpan<byte> values = [0x00, 0x01, 0x04, 0x0a, 0x0d, 0x20, 0x2c, 0x2d, 0x7e, 0x7f, 0x80, 0xc0, 0xff];

		return random.Next(2) == 0 ? values[random.Next(values.Length)] : (byte)random.Next(256);
	}

	// Four bytes read as a length or a count: empty, one off, or far beyond the data.
	private static void WriteLength(Random random, List<byte> bytes, int at)
	{
		if (bytes.Count < sizeof(uint))
		{
			return;
		}

		at = Math.Min(at, bytes.Count - sizeof(uint));
		ReadOnlySpan<uint> lengths = [0, 1, (uint)bytes.Count, (uint)(bytes.Count - at - sizeof(uint)), (uint)(bytes.Count - at - 3), 35000, 0x00040000, 0x7fffffff, 0x80000000, 0xfffffffc, 0xffffffff];
		byte[] value = new byte[sizeof(uint)];
		BinaryPrimitives.WriteUInt32BigEndian(value, lengths[random.Next(lengths.Length)]);

		for (int index = 0; index < value.Length; index++)
		{
			bytes[at + index] = value[index];
		}
	}
}
