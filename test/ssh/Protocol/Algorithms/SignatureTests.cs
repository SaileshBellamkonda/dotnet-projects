// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>RSA signatures of RFC 8332 section 3 and ECDSA signatures of RFC 5656 section 3.1.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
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

	// The order of the base point of nistp256 (FIPS 186-4 appendix D.1.2.3); r and s are below it and above zero.
	private static readonly BigInteger _order = BigInteger.Parse(
		"0FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551",
		NumberStyles.HexNumber,
		CultureInfo.InvariantCulture);

	[Theory]
	[InlineData("valid")]
	[InlineData("r zero")]
	[InlineData("s zero")]
	[InlineData("r order")]
	[InlineData("s above order")]
	[InlineData("negative r")]
	[InlineData("trailing value")]
	[InlineData("trailing blob")]
	[InlineData("missing s")]
	[InlineData("other name")]
	[InlineData("other curve id")]
	[InlineData("empty")]
	[Trait("Case", "TC-HOSTKEY-022")]
	public void MalformedEcdsaSignature_IsRefusedWithoutAnException(string kind)
	{
		using ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		byte[] value = ecdsa.SignData(_data, HashAlgorithmName.SHA256);
		BigInteger r = new(value.AsSpan(0, 32), isUnsigned: true, isBigEndian: true);
		BigInteger s = new(value.AsSpan(32), isUnsigned: true, isBigEndian: true);
		byte[] values = kind switch
		{
			"r zero" => Values(BigInteger.Zero, s),
			"s zero" => Values(r, BigInteger.Zero),
			"r order" => Values(_order, s),
			"s above order" => Values(r, _order + s),
			"negative r" => Values(-r, s),
			"trailing value" => [.. Values(r, s), 0],
			"missing s" => new PeerDataWriter().WriteMpint(r).ToArray(),
			_ => Values(r, s),
		};
		byte[] signature = new PeerDataWriter()
			.WriteString(kind == "other name" ? "ecdsa-sha2-nistp384" : "ecdsa-sha2-nistp256")
			.WriteString(values)
			.ToArray();
		signature = kind switch
		{
			"trailing blob" => [.. signature, 0],
			"empty" => [],
			_ => signature,
		};
		SshPublicKey key = Ecdsa(kind == "other curve id" ? "nistp384" : "nistp256", KexPoint(ecdsa));

		Assert.Equal(kind == "valid", SshEcdsaAlgorithm.NistP256.Verify(key, _data, signature));
	}

	// An owner decision (gap TRN-G27): some peers pad r and s, which is tolerated for these two values only.
	[Theory]
	[InlineData("padded r", true)]
	[InlineData("padded s", true)]
	[InlineData("padded both", true)]
	[InlineData("padded zero r", false)]
	[InlineData("padded negative s", false)]
	[InlineData("padded oversized r", false)]
	[InlineData("padded trailing value", false)]
	[Trait("Case", "TC-HOSTKEY-024")]
	public void EcdsaSignature_WithRedundantLeadingBytes_IsAcceptedOnlyForAPositiveValueOfTheCurve(string kind, bool accepted)
	{
		using ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		byte[] value = ecdsa.SignData(_data, HashAlgorithmName.SHA256);
		BigInteger r = new(value.AsSpan(0, 32), isUnsigned: true, isBigEndian: true);
		BigInteger s = new(value.AsSpan(32), isUnsigned: true, isBigEndian: true);
		byte[] values = kind switch
		{
			"padded r" => [.. Padded(r), .. Shortest(s)],
			"padded s" => [.. Shortest(r), .. Padded(s)],
			"padded zero r" => [.. Padded(BigInteger.Zero), .. Shortest(s)],
			// Redundant 0xFF bytes before a negative value.
			"padded negative s" => [.. Shortest(r), .. new PeerDataWriter().WriteString((byte[])[0xFF, 0xFF, .. (-s).ToByteArray(isUnsigned: false, isBigEndian: true)]).ToArray()],
			"padded oversized r" => [.. Padded(r + (BigInteger.One << 256)), .. Shortest(s)],
			"padded trailing value" => [.. Padded(r), .. Padded(s), 0],
			_ => [.. Padded(r), .. Padded(s)],
		};
		byte[] signature = new PeerDataWriter().WriteString("ecdsa-sha2-nistp256").WriteString(values).ToArray();

		Assert.Equal(accepted, SshEcdsaAlgorithm.NistP256.Verify(Ecdsa("nistp256", KexPoint(ecdsa)), _data, signature));

		static byte[] Shortest(BigInteger number) => new PeerDataWriter().WriteMpint(number).ToArray();

		static byte[] Padded(BigInteger number) =>
			new PeerDataWriter().WriteString((byte[])[0, 0, .. number.ToByteArray(isUnsigned: false, isBigEndian: true)]).ToArray();
	}

	[Theory]
	[InlineData("valid")]
	[InlineData("off curve")]
	[InlineData("compressed")]
	[InlineData("short")]
	[InlineData("trailing")]
	[InlineData("other curve id")]
	[Trait("Case", "TC-KEYS-003")]
	public void EcdsaPoint_ThatIsNoPointOfTheCurve_IsRefused(string kind)
	{
		using ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		byte[] value = ecdsa.SignData(_data, HashAlgorithmName.SHA256);
		byte[] point = KexPoint(ecdsa);
		point = kind switch
		{
			"off curve" => [.. point[..^1], (byte)(point[^1] ^ 1)],
			"compressed" => [(byte)(2 + (point[^1] & 1)), .. point[1..33]],
			"short" => point[..^1],
			_ => point,
		};
		SshPublicKey key = Ecdsa(kind == "other curve id" ? "nistp384" : "nistp256", point);
		key = kind == "trailing" ? new SshPublicKey { KeyType = key.KeyType, Blob = (byte[])[.. key.Blob.Span, 0] } : key;
		byte[] signature = new PeerDataWriter()
			.WriteString("ecdsa-sha2-nistp256")
			.WriteString(Values(new BigInteger(value.AsSpan(0, 32), true, true), new BigInteger(value.AsSpan(32), true, true)))
			.ToArray();

		Assert.Equal(kind == "valid", SshEcdsaKeyType.NistP256.IsValidPublicKey(key.Blob.Span));
		Assert.Equal(kind == "valid", SshEcdsaAlgorithm.NistP256.Verify(key, _data, signature));
	}

	[Theory]
	[InlineData("valid")]
	[InlineData("other data")]
	[InlineData("trailing")]
	[InlineData("name of the other hash")]
	[InlineData("name ssh-rsa")]
	[Trait("Case", "TC-HOSTKEY-017")]
	public void WrongRsaSignature_IsRefused(string kind)
	{
		using RSA rsa = RSA.Create(2048);
		RSAParameters parameters = rsa.ExportParameters(includePrivateParameters: false);
		string name = kind switch
		{
			"name of the other hash" => "rsa-sha2-512",
			"name ssh-rsa" => "ssh-rsa",
			_ => "rsa-sha2-256",
		};
		byte[] signature = new PeerDataWriter().WriteString(name).WriteString(rsa.SignData(_data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)).ToArray();
		signature = kind == "trailing" ? [.. signature, 0] : signature;
		SshPublicKey key = RsaKey(parameters.Exponent!, parameters.Modulus!);

		Assert.Equal(kind == "valid", SshRsaAlgorithm.Sha256.Verify(key, kind == "other data" ? [.. _data, 0] : _data, signature));
	}

	// RFC 8017 section 3.1: the exponent is odd, at least 3 and below the modulus, and the modulus is odd.
	[Theory]
	[InlineData("valid", true)]
	[InlineData("exponent 1", false)]
	[InlineData("even exponent", false)]
	[InlineData("even modulus", false)]
	[InlineData("trailing", false)]
	[Trait("Case", "TC-KEYS-003")]
	public void RsaKey_WithImpossibleNumbers_IsRefused(string kind, bool accepted)
	{
		BigInteger modulus = (BigInteger.One << 2047) + 1;
		byte[] blob = RsaHostKey.Encode(
			kind switch
			{
				"exponent 1" => 1,
				"even exponent" => 65536,
				_ => 65537,
			},
			kind == "even modulus" ? modulus + 1 : modulus);
		blob = kind == "trailing" ? [.. blob, 0] : blob;

		Assert.Equal(accepted, new SshRsaKeyType().IsValidPublicKey(blob));
	}

	[Fact]
	[Trait("Case", "TC-HOSTKEY-023")]
	public void SignatureOfAShortRsaKey_IsRefused()
	{
		using RSA rsa = RSA.Create(1024);
		RSAParameters parameters = rsa.ExportParameters(includePrivateParameters: false);
		byte[] signature = Named(rsa.SignData(_data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

		Assert.False(SshRsaAlgorithm.Sha256.Verify(RsaKey(parameters.Exponent!, parameters.Modulus!), _data, signature));
	}

	private static SshPublicKey RsaKey(byte[] exponent, byte[] modulus) => new()
	{
		KeyType = "ssh-rsa",
		Blob = new PeerDataWriter()
			.WriteString("ssh-rsa")
			.WriteMpint(new BigInteger(exponent, isUnsigned: true, isBigEndian: true))
			.WriteMpint(new BigInteger(modulus, isUnsigned: true, isBigEndian: true))
			.ToArray(),
	};

	private static SshPublicKey Ecdsa(string curve, byte[] point) => new()
	{
		KeyType = "ecdsa-sha2-nistp256",
		Blob = new PeerDataWriter().WriteString("ecdsa-sha2-nistp256").WriteString(curve).WriteString(point).ToArray(),
	};

	private static byte[] Values(BigInteger r, BigInteger s) => new PeerDataWriter().WriteMpint(r).WriteMpint(s).ToArray();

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
