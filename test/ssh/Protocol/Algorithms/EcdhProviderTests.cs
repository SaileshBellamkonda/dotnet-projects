// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>The elliptic curve part of the key exchanges (RFC 5656 sections 4 and 6).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EcdhProviderTests
{
	[Theory]
	[InlineData(256, 32)]
	[InlineData(384, 48)]
	[InlineData(521, 64)]
	[Trait("Case", "TC-KEX-004")]
	[Trait("Category", "Pending")]
	public void Hash_FollowsTheCurve(int curve, int length)
	{
		SshEcdhKeyExchange method = curve switch
		{
			256 => SshEcdhKeyExchange.NistP256,
			384 => SshEcdhKeyExchange.NistP384,
			_ => SshEcdhKeyExchange.NistP521,
		};

		Assert.Equal(length, method.Hash.HashLength);
	}

	[Theory]
	[InlineData(256, 32)]
	[InlineData(384, 48)]
	[InlineData(521, 66)]
	[Trait("Case", "TC-KEX-006")]
	public void PublicPoint_IsUncompressed_AndCompressedPointsAreRefused(int size, int length)
	{
		ECCurve curve = size switch
		{
			256 => ECCurve.NamedCurves.nistP256,
			384 => ECCurve.NamedCurves.nistP384,
			_ => ECCurve.NamedCurves.nistP521,
		};
		using SshEcdhKeyPair ours = new(curve);
		using ECDiffieHellman peer = ECDiffieHellman.Create(curve);
		byte[] point = KexPeer.Point(peer);

		Assert.Equal(1 + (2 * length), ours.PublicPoint.Length);
		Assert.Equal(4, ours.PublicPoint.Span[0]);
		Assert.Equal(KexPeer.Agree(peer, ours.PublicPoint.Span), ours.ComputeSharedSecret(point));

		byte[] compressed = [(byte)(2 + (point[^1] & 1)), .. point.AsSpan(1, length)];
		SshException exception = Assert.Throws<SshException>(() => ours.ComputeSharedSecret(compressed));

		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, exception.DisconnectReason);
	}

	[Theory]
	[InlineData("short")]
	[InlineData("off")]
	[InlineData("infinity")]
	[InlineData("prime")]
	[Trait("Case", "TC-KEX-007")]
	public void InvalidPoint_IsRefused(string kind)
	{
		using SshEcdhKeyPair ours = new(ECCurve.NamedCurves.nistP256);
		using ECDiffieHellman peer = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
		byte[] point = InvalidPoints.Of(kind, KexPeer.Point(peer));

		SshException exception = Assert.Throws<SshException>(() => ours.ComputeSharedSecret(point));

		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, exception.DisconnectReason);
	}

	// P-256 has points with x = 0, and x = p names the same field element. A coordinate must be below p (SEC 1
	// section 3.2.2.1, which RFC 5656 section 4 requires), so the second spelling is refused.
	[Fact]
	[Trait("Case", "TC-KEX-007")]
	public void CoordinateThatIsNotReduced_IsRefused()
	{
		using ECDiffieHellman peer = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
		ECCurve explicitCurve = peer.ExportExplicitParameters(includePrivateParameters: false).Curve;
		BigInteger p = new(explicitCurve.Prime, isUnsigned: true, isBigEndian: true);
		BigInteger b = new(explicitCurve.B, isUnsigned: true, isBigEndian: true);
		BigInteger root = BigInteger.ModPow(b, (p + 1) / 4, p);
		Assert.Equal(b, root * root % p);
		byte[] y = new byte[32];
		byte[] bytes = root.ToByteArray(isUnsigned: true, isBigEndian: true);
		bytes.CopyTo(y.AsSpan(y.Length - bytes.Length));
		using SshEcdhKeyPair ours = new(ECCurve.NamedCurves.nistP256);

		Assert.Equal(32, ours.ComputeSharedSecret([4, .. new byte[32], .. y]).Length);
		SshException exception = Assert.Throws<SshException>(() => ours.ComputeSharedSecret([4, .. InvalidPoints.Of("prime", [4, .. new byte[64]])[1..33], .. y]));

		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, exception.DisconnectReason);
	}

	[Fact]
	[Trait("Case", "TC-KEX-006")]
	public void OtherCurve_IsRefused_AndADisposedPairAgreesOnNothing()
	{
		Assert.Throws<ArgumentException>(() => new SshEcdhKeyPair(ECCurve.NamedCurves.brainpoolP256r1));
		using ECDiffieHellman peer = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
		SshEcdhKeyPair ours = new(ECCurve.NamedCurves.nistP256);
		ours.Dispose();
		ours.Dispose();

		Assert.Throws<ObjectDisposedException>(() => ours.ComputeSharedSecret(KexPeer.Point(peer)));
	}
}
