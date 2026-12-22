// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>RSA signatures of RFC 8332 section 3 and ECDSA signatures of RFC 5656 section 3.1.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class SignatureTests
{
	private static readonly byte[] _data = "an exchange hash"u8.ToArray();

	[Theory]
	[InlineData(256)]
	[InlineData(512)]
	[Trait("Case", "TC-HOSTKEY-017")]
	public async Task RsaSignature_IsPkcs1WithTheHashOfItsName(int size)
	{
		using RSA rsa = RSA.Create(2048);
		using SshRsaPrivateKey key = new(rsa);
		string name = $"rsa-sha2-{size}";
		HashAlgorithmName hash = size == 256 ? HashAlgorithmName.SHA256 : HashAlgorithmName.SHA512;

		ReadOnlyMemory<byte> signature = await key.SignAsync(name, _data, TestContext.Current.CancellationToken);

		PeerDataReader reader = new(signature);
		Assert.Equal(name, reader.ReadText());
		byte[] value = reader.ReadString().ToArray();
		Assert.Equal(0, reader.Remaining);
		Assert.True(rsa.VerifyData(_data, value, hash, RSASignaturePadding.Pkcs1));
		Assert.True(Rsa(size).Verify(key.PublicKey, _data, signature.Span));
	}

	[Fact]
	[Trait("Case", "TC-HOSTKEY-018")]
	public async Task RsaSignature_HasTheLengthOfTheModulus_AndAShorterOneIsAccepted()
	{
		using RSA rsa = RSA.Create(2048);
		using SshRsaPrivateKey key = new(rsa);
		byte[] data = new byte[4];
		byte[] value = [1];

		// PKCS #1 v1.5 signatures are deterministic, so other data gives another signature.
		for (int counter = 0; value[0] != 0 && counter < 10_000; counter++)
		{
			BinaryPrimitives.WriteInt32BigEndian(data, counter);
			PeerDataReader reader = new(await key.SignAsync("rsa-sha2-256", data, TestContext.Current.CancellationToken));
			reader.ReadText();
			value = reader.ReadString().ToArray();
			Assert.Equal(256, value.Length);
		}

		Assert.Equal(0, value[0]);
		Assert.True(Rsa(256).Verify(key.PublicKey, data, Named(value[1..])));
		Assert.False(Rsa(256).Verify(key.PublicKey, data, Named([0, .. value])));
	}

	[Theory]
	[InlineData(256)]
	[InlineData(384)]
	[InlineData(521)]
	[Trait("Case", "TC-HOSTKEY-021")]
	public async Task EcdsaKey_UsesTheHashOfItsCurve(int curve)
	{
		(ECCurve parameters, HashAlgorithmName hash, SshEcdsaAlgorithm algorithm) = curve switch
		{
			256 => (ECCurve.NamedCurves.nistP256, HashAlgorithmName.SHA256, SshEcdsaAlgorithm.NistP256),
			384 => (ECCurve.NamedCurves.nistP384, HashAlgorithmName.SHA384, SshEcdsaAlgorithm.NistP384),
			_ => (ECCurve.NamedCurves.nistP521, HashAlgorithmName.SHA512, SshEcdsaAlgorithm.NistP521),
		};
		using ECDsa ecdsa = ECDsa.Create(parameters);
		using SshEcdsaPrivateKey key = new(ecdsa);
		string name = $"ecdsa-sha2-nistp{curve}";

		ReadOnlyMemory<byte> signature = await key.SignAsync(name, _data, TestContext.Current.CancellationToken);

		PeerDataReader blob = new(key.PublicKey.Blob);
		Assert.Equal(name, blob.ReadText());
		Assert.Equal($"nistp{curve}", blob.ReadText());
		Assert.Equal(KexPoint(ecdsa), blob.ReadString().ToArray());
		Assert.Equal(0, blob.Remaining);
		PeerDataReader reader = new(signature);
		Assert.Equal(name, reader.ReadText());
		PeerDataReader values = new(reader.ReadString());
		int length = (ecdsa.KeySize + 7) / 8;
		byte[] fixedForm = [.. Fixed(values.ReadString().Span, length), .. Fixed(values.ReadString().Span, length)];
		Assert.Equal(0, values.Remaining);
		Assert.True(ecdsa.VerifyData(_data, fixedForm, hash));
		Assert.True(algorithm.Verify(key.PublicKey, _data, signature.Span));
	}

	[Theory]
	[InlineData(2047, false)]
	[InlineData(2048, true)]
	[InlineData(16384, true)]
	[InlineData(16385, false)]
	[Trait("Case", "TC-HOSTKEY-023")]
	public void RsaModulus_OutsideTheBounds_IsRefused(int bits, bool accepted)
	{
		byte[] blob = RsaHostKey.Encode(65537, (BigInteger.One << (bits - 1)) + 1);

		Assert.Equal(accepted, new SshRsaKeyType().IsValidPublicKey(blob));
	}

	private static SshRsaAlgorithm Rsa(int size) => size == 256 ? SshRsaAlgorithm.Sha256 : SshRsaAlgorithm.Sha512;

	private static byte[] Named(byte[] value) => new PeerDataWriter().WriteString("rsa-sha2-256").WriteString(value).ToArray();

	private static byte[] KexPoint(ECDsa key)
	{
		ECPoint point = key.ExportParameters(includePrivateParameters: false).Q;

		return [4, .. point.X!, .. point.Y!];
	}

	// An mpint without its sign byte, at the width .NET takes.
	private static byte[] Fixed(ReadOnlySpan<byte> mpint, int length)
	{
		ReadOnlySpan<byte> value = mpint.TrimStart((byte)0);

		return [.. new byte[length - value.Length], .. value];
	}
}
