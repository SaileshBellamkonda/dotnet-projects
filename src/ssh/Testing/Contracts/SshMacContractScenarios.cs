// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using static GoldBull.Ssh.Testing.Contracts.SshContractViolationException;

namespace GoldBull.Ssh.Testing.Contracts;

/// <summary>The scenarios every <see cref="ISshMacAlgorithm"/> passes.</summary>
/// <remarks>
/// <para>
/// The scenarios cannot tell whether a MAC computes what its specification says, or compares in constant time.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.4.
/// </para>
/// </remarks>
public static class SshMacContractScenarios
{
	private const uint SEQUENCE = 7;

	/// <summary>Gets the scenarios.</summary>
	/// <value>The declaration, the agreement of both sides, the copy of the key and the refusal of changes.</value>
	public static IReadOnlyList<SshContractScenario<ISshMacAlgorithm>> All { get; } =
	[
		new("Declaration_IsConsistent", "A MAC declares a name, a key length and a tag length.", Declaration),
		new("Tag_OfOneSide_IsAcceptedByTheOther", "Two objects of one key compute the same tag, and each verifies the other's.", Agreement),
		new("Key_ZeroedAfterCreation_ChangesNothing", "An object copies the key, which the caller then zeroes.", CopiesKey),
		new("Changes_AreRefused", "A tag is refused when the packet, the tag, the sequence number or the key differs.", Changes),
	];

	private static Task Declaration(ISshMacAlgorithm algorithm, CancellationToken cancellationToken)
	{
		Require(SshCipherContractScenarios.IsName(algorithm.Name), "The name is not 1 to 64 printable US-ASCII characters without space or comma.");
		Require(algorithm.KeyLength > 0, "The key length is not positive.");
		Require(algorithm.TagLength > 0, "The tag length is not positive.");

		return Task.CompletedTask;
	}

	private static Task Agreement(ISshMacAlgorithm algorithm, CancellationToken cancellationToken)
	{
		byte[] key = RandomNumberGenerator.GetBytes(algorithm.KeyLength);
		using ISshMac sender = algorithm.Create(key);
		using ISshMac receiver = algorithm.Create(key);

		foreach (int length in (int[])[16, 64, 4096])
		{
			byte[] packet = RandomNumberGenerator.GetBytes(length);
			byte[] tag = new byte[algorithm.TagLength];
			byte[] again = new byte[algorithm.TagLength];
			sender.Compute(SEQUENCE, packet, tag);
			receiver.Compute(SEQUENCE, packet, again);

			Require(tag.AsSpan().SequenceEqual(again), "Two objects of one key compute different tags.");
			Require(receiver.Verify(SEQUENCE, packet, tag), "A right tag is refused.");
		}

		return Task.CompletedTask;
	}

	private static Task CopiesKey(ISshMacAlgorithm algorithm, CancellationToken cancellationToken)
	{
		byte[] key = RandomNumberGenerator.GetBytes(algorithm.KeyLength);
		byte[] other = [.. key];
		using ISshMac sender = algorithm.Create(key);
		using ISshMac receiver = algorithm.Create(other);
		CryptographicOperations.ZeroMemory(key);
		RandomNumberGenerator.Fill(other);
		byte[] packet = RandomNumberGenerator.GetBytes(64);
		byte[] tag = new byte[algorithm.TagLength];
		sender.Compute(SEQUENCE, packet, tag);

		Require(receiver.Verify(SEQUENCE, packet, tag), "Changing the key after creation changed the object.");

		return Task.CompletedTask;
	}

	private static Task Changes(ISshMacAlgorithm algorithm, CancellationToken cancellationToken)
	{
		byte[] key = RandomNumberGenerator.GetBytes(algorithm.KeyLength);
		using ISshMac mac = algorithm.Create(key);
		using ISshMac stranger = algorithm.Create(RandomNumberGenerator.GetBytes(algorithm.KeyLength));
		byte[] packet = RandomNumberGenerator.GetBytes(64);
		byte[] tag = new byte[algorithm.TagLength];
		mac.Compute(SEQUENCE, packet, tag);

		Require(!mac.Verify(SEQUENCE + 1, packet, tag), "The tag of another sequence number is accepted.");
		Require(!stranger.Verify(SEQUENCE, packet, tag), "The tag of another key is accepted.");

		foreach (int offset in (int[])[0, packet.Length - 1])
		{
			byte[] changed = [.. packet];
			changed[offset] ^= 1;
			Require(!mac.Verify(SEQUENCE, changed, tag), "A changed packet is accepted.");
		}

		foreach (int offset in (int[])[0, tag.Length - 1])
		{
			byte[] changed = [.. tag];
			changed[offset] ^= 1;
			Require(!mac.Verify(SEQUENCE, packet, changed), "A changed tag is accepted.");
		}

		return Task.CompletedTask;
	}
}
