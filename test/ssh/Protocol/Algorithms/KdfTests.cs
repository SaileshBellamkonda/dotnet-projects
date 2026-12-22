// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>Key derivation of RFC 4253 section 7.2.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class KdfTests
{
	private static readonly byte[] _exchangeHash = [.. Enumerable.Range(0, 32).Select(static value => (byte)value)];
	private static readonly byte[] _sessionId = [.. Enumerable.Range(100, 32).Select(static value => (byte)value)];

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-KEX-011")]
	public void EachKey_HashesSecretHashLetterAndSession(bool asString)
	{
		byte[] secret = [0x80, 1, 2, 3];
		byte[] encoded = asString ? KexPeer.Str(secret) : KexPeer.Mpint(secret);
		SshKeyDerivation derivation = new();

		foreach (SshKeyPurpose purpose in Enum.GetValues<SshKeyPurpose>())
		{
			byte[] key = new byte[32];
			derivation.DeriveKey(ToyHash.Sha256, encoded, _exchangeHash, purpose, _sessionId, key);

			Assert.Equal(SHA256.HashData([.. encoded, .. _exchangeHash, (byte)purpose, .. _sessionId]), key);
		}
	}

	[Fact]
	[Trait("Case", "TC-KEX-012")]
	public void LongKey_IsExtendedFromTheOutputSoFar()
	{
		byte[] encoded = KexPeer.Mpint([1, 2, 3, 4]);
		byte[] key = new byte[80];

		new SshKeyDerivation().DeriveKey(ToyHash.Sha256, encoded, _exchangeHash, SshKeyPurpose.IntegrityKeyClientToServer, _sessionId, key);

		byte[] first = SHA256.HashData([.. encoded, .. _exchangeHash, (byte)'E', .. _sessionId]);
		byte[] second = SHA256.HashData([.. encoded, .. _exchangeHash, .. first]);
		byte[] third = SHA256.HashData([.. encoded, .. _exchangeHash, .. first, .. second]);
		Assert.Equal((byte[])[.. first, .. second, .. third.Take(16)], key);
	}
}
