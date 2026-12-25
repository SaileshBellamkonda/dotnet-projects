// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>Public values that are not points of their curve, made from a valid uncompressed point.</summary>
internal static class InvalidPoints
{
	/// <summary>
	/// Makes a point of one kind: <c>short</c> lacks its last byte, <c>off</c> is not on the curve, <c>infinity</c> is the
	/// single zero byte and <c>prime</c> has the field prime as its x coordinate.
	/// </summary>
	public static byte[] Of(string kind, byte[] valid) => kind switch
	{
		"short" => valid[..^1],
		"off" => [.. valid[..^1], (byte)(valid[^1] ^ 1)],
		"infinity" => [0],
		_ => [4, .. Prime((valid.Length - 1) / 2), .. valid.AsSpan(1 + ((valid.Length - 1) / 2))],
	};

	// The field primes of the NIST curves, by the length of a coordinate.
	private static byte[] Prime(int length) => Convert.FromHexString(length switch
	{
		32 => "FFFFFFFF00000001000000000000000000000000FFFFFFFFFFFFFFFFFFFFFFFF",
		48 => "FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFEFFFFFFFF0000000000000000FFFFFFFF",
		_ => "01" + new string('F', 130),
	});
}
