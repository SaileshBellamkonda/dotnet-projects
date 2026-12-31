// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using Org.BouncyCastle.Math;

namespace GoldBull.Ssh.Algorithms.BouncyCastle;

/// <summary>
/// One ephemeral finite-field Diffie-Hellman key pair and the agreement with it.
/// </summary>
/// <remarks>
/// <para>
/// The private exponent has 512 bits, more than twice the security strength of every group used (RFC 4419 section 6.2).
/// </para>
/// <para>
/// Specification: RFC 4253 section 8; RFC 8268 section 4; RFC 4419 sections 3 and 6.2.
/// </para>
/// </remarks>
internal sealed class SshDiffieHellman
{
	private const int EXPONENT_SIZE = 64;

	private readonly BigInteger _prime;
	private readonly BigInteger _exponent;

	/// <summary>Initializes a new instance of the <see cref="SshDiffieHellman"/> class.</summary>
	/// <param name="prime">The modulus, an odd prime of at least 1024 bits.</param>
	/// <param name="generator">The generator.</param>
	/// <param name="random">The source of the private exponent.</param>
	public SshDiffieHellman(BigInteger prime, BigInteger generator, ISshRandom random)
	{
		byte[] bytes = new byte[EXPONENT_SIZE];
		random.Fill(bytes);

		// The top bit keeps the exponent far above 1.
		bytes[0] |= 0x80;
		_exponent = new BigInteger(1, bytes);
		CryptographicOperations.ZeroMemory(bytes);
		_prime = prime;
		PublicValue = generator.ModPow(_exponent, prime);
	}

	/// <summary>Gets the public value.</summary>
	/// <value>The generator raised to the private exponent.</value>
	public BigInteger PublicValue { get; }

	/// <summary>Computes the shared secret.</summary>
	/// <param name="peerValue">The public value of the peer, which is untrusted.</param>
	/// <returns>The secret, without a sign byte.</returns>
	/// <exception cref="SshException">Thrown unless both the value and the secret are above 1 and below p - 1.</exception>
	public byte[] Agree(BigInteger peerValue)
	{
		RequireInRange(peerValue, _prime, "The peer's public value is not acceptable.");
		BigInteger secret = peerValue.ModPow(_exponent, _prime);
		RequireInRange(secret, _prime, "The shared secret is not acceptable.");
		return secret.ToByteArrayUnsigned();
	}

	/// <summary>Fails unless 1 &lt; value &lt; prime - 1.</summary>
	/// <param name="value">The value.</param>
	/// <param name="prime">The modulus.</param>
	/// <param name="message">What to say when it is not.</param>
	/// <exception cref="SshException">Thrown when the value is outside the range.</exception>
	public static void RequireInRange(BigInteger value, BigInteger prime, string message)
	{
		if (value.CompareTo(BigInteger.One) <= 0 || value.CompareTo(prime.Subtract(BigInteger.One)) >= 0)
		{
			throw SshExchangeData.Failed(message);
		}
	}
}
