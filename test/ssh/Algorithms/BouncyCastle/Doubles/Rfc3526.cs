// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

namespace GoldBull.Ssh.Algorithms.BouncyCastle.Doubles;

/// <summary>
/// The primes of RFC 2409 section 6.2 and RFC 3526, computed from the formula those documents give, and mpint helpers on
/// .NET numbers, so that the tests do not take their expectations from the library under test.
/// </summary>
internal static class Rfc3526
{
	private static readonly Lazy<Dictionary<int, BigInteger>> _primes = new(static () => new Dictionary<int, BigInteger>
	{
		[1024] = Prime(1024, 129093),
		[2048] = Prime(2048, 124476),
		[3072] = Prime(3072, 1690314),
		[4096] = Prime(4096, 240904),
		[6144] = Prime(6144, 929484),
		[8192] = Prime(8192, 4743158),
	});

	public static BigInteger Prime(int bits) => _primes.Value[bits];

	public static byte[] Mpint(BigInteger value) => value.IsZero ? [] : value.ToByteArray(isUnsigned: false, isBigEndian: true);

	// p = 2^n - 2^(n-64) - 1 + 2^64 * (floor(2^(n-130) pi) + c)
	private static BigInteger Prime(int bits, int offset) =>
		(BigInteger.One << bits) - (BigInteger.One << (bits - 64)) - 1 + ((Pi(bits - 130) + offset) << 64);

	// floor(2^precision pi) by Machin's formula, with guard bits.
	private static BigInteger Pi(int precision)
	{
		BigInteger one = BigInteger.One << (precision + 64);
		return ((16 * ArcTangent(5, one)) - (4 * ArcTangent(239, one))) >> 64;
	}

	private static BigInteger ArcTangent(int inverse, BigInteger one)
	{
		BigInteger power = one / inverse;
		BigInteger sum = power;
		int square = inverse * inverse;
		for (int divisor = 3, sign = -1; !power.IsZero; divisor += 2, sign = -sign)
		{
			power /= square;
			sum += sign * (power / divisor);
		}

		return sum;
	}
}
