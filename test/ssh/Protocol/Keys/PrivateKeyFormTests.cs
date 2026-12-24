// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>
/// The agent forms of private keys (RFC 9987 section 5.2), their PKCS #8 import by key type and key generation.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PrivateKeyFormTests
{
	// RFC 9987 section 5.2.4 gives n, e, d, iqmp, p and q, and leaves the comment to the message.
	[Fact]
	[Trait("Case", "TC-AGENT-003")]
	public async Task RsaAgentForm_IsReadUpToTheCommentAndWrittenAgain()
	{
		using RSA rsa = RSA.Create(2048);
		byte[] form = RsaForm(rsa.ExportParameters(includePrivateParameters: true));
		byte[] message = [.. form, .. new PeerDataWriter().WriteString("ada").ToArray()];

		using ISshPrivateKey key = new SshRsaKeyType().ImportAgentPrivateKey(message, out int bytesRead);

		Assert.Equal(form.Length, bytesRead);
		Assert.Equal(KeyFixtures.RsaBlob(rsa), key.PublicKey.Blob.ToArray());
		Assert.Equal(form, key.ExportAgentPrivateKey().ToArray());
		ReadOnlyMemory<byte> signature = await key.SignAsync("rsa-sha2-256", new byte[] { 1 }, TestContext.Current.CancellationToken);
		PeerDataReader reader = new(signature);
		reader.ReadText();
		Assert.True(rsa.VerifyData([1], reader.ReadString().Span, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
	}

	// RFC 9987 section 5.2.2 gives the curve name, Q and d.
	[Theory]
	[InlineData(256)]
	[InlineData(384)]
	[InlineData(521)]
	[Trait("Case", "TC-AGENT-004")]
	public async Task EcdsaAgentForm_IsReadUpToTheCommentAndWrittenAgain(int curve)
	{
		using ECDsa ecdsa = ECDsa.Create(Curve(curve));
		byte[] form = EcdsaForm($"nistp{curve}", ecdsa.ExportParameters(includePrivateParameters: true));
		byte[] message = [.. form, .. new PeerDataWriter().WriteString("ada").ToArray()];

		using ISshPrivateKey key = Type(curve).ImportAgentPrivateKey(message, out int bytesRead);

		Assert.Equal(form.Length, bytesRead);
		Assert.Equal(KeyFixtures.EcdsaBlob(ecdsa), key.PublicKey.Blob.ToArray());
		Assert.Equal(form, key.ExportAgentPrivateKey().ToArray());
		ReadOnlyMemory<byte> signature = await key.SignAsync(Type(curve).Name, new byte[] { 1 }, TestContext.Current.CancellationToken);
		Assert.False(signature.IsEmpty);
	}

	[Theory]
	[InlineData("rsa truncated")]
	[InlineData("rsa negative")]
	[InlineData("rsa small")]
	[InlineData("rsa other modulus")]
	[InlineData("ecdsa truncated")]
	[InlineData("ecdsa curve")]
	[InlineData("ecdsa other point")]
	[InlineData("ecdsa zero")]
	[Trait("Case", "TC-AGENT-003")]
	public void DamagedAgentForm_IsRefused(string kind)
	{
		ArgumentNullException.ThrowIfNull(kind);
		using RSA rsa = RSA.Create(kind == "rsa small" ? 1024 : 2048);
		using ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using ECDsa other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using RSA stranger = RSA.Create(2048);
		RSAParameters parameters = rsa.ExportParameters(includePrivateParameters: true);
		ECParameters values = ecdsa.ExportParameters(includePrivateParameters: true);
		ISshKeyType type = kind.StartsWith("rsa", StringComparison.Ordinal) ? new SshRsaKeyType() : SshEcdsaKeyType.NistP256;

		byte[] form = kind switch
		{
			"rsa truncated" => RsaForm(parameters)[..^5],
			"rsa negative" => new PeerDataWriter().WriteString([0x80, 0, 0, 1]).WriteRaw(RsaForm(parameters)).ToArray(),
			"rsa small" => RsaForm(parameters),
			"rsa other modulus" => RsaForm(parameters with { Modulus = stranger.ExportParameters(includePrivateParameters: false).Modulus }),
			"ecdsa truncated" => EcdsaForm("nistp256", values)[..^5],
			"ecdsa curve" => EcdsaForm("nistp384", values),
			"ecdsa other point" => EcdsaForm("nistp256", new ECParameters { Curve = values.Curve, D = values.D, Q = other.ExportParameters(false).Q }),
			_ => new PeerDataWriter().WriteString("nistp256").WriteString((byte[])[4, .. values.Q.X!, .. values.Q.Y!]).WriteMpint(BigInteger.Zero).ToArray(),
		};

		SshKeyException exception = Assert.Throws<SshKeyException>(() => type.ImportAgentPrivateKey(form, out _));

		Assert.Equal(kind == "rsa small" ? SshKeyFailure.Unsupported : SshKeyFailure.Malformed, exception.Failure);
	}

	// A type answers null for a sound structure of another algorithm, so that the next type is asked.
	[Fact]
	[Trait("Case", "TC-KEYS-016")]
	public void Pkcs8OfAnotherAlgorithm_IsLeftToAnotherType_AndGarbageIsMalformed()
	{
		using RSA rsa = RSA.Create(2048);
		using ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP384);

		Assert.Null(new SshRsaKeyType().ImportPkcs8PrivateKey(ecdsa.ExportPkcs8PrivateKey()));
		Assert.Null(SshEcdsaKeyType.NistP384.ImportPkcs8PrivateKey(rsa.ExportPkcs8PrivateKey()));
		Assert.Null(SshEcdsaKeyType.NistP256.ImportPkcs8PrivateKey(ecdsa.ExportPkcs8PrivateKey()));
		Assert.Equal(
			SshKeyFailure.Malformed,
			Assert.Throws<SshKeyException>(() => new SshRsaKeyType().ImportPkcs8PrivateKey([0x30, 0x03, 0x02, 0x01])).Failure);
	}

	[Theory]
	[InlineData(null, 3072)]
	[InlineData(2048, 2048)]
	[Trait("Case", "TC-KEYS-016")]
	public void GeneratedRsaKey_HasTheSizeAskedFor(int? size, int bits)
	{
		using ISshPrivateKey key = new SshRsaKeyType().Generate(size);
		PeerDataReader reader = new(key.PublicKey.Blob);
		reader.ReadText();
		reader.ReadString();

		ReadOnlySpan<byte> modulus = reader.ReadString().Span;

		Assert.Equal(bits, (modulus.Length - 1) * 8);
	}

	[Fact]
	[Trait("Case", "TC-KEYS-016")]
	public void SizeThatATypeDoesNotOffer_IsRefused()
	{
		foreach (int size in (int[])[1024, 2047, 2052, 16392])
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => new SshRsaKeyType().Generate(size));
		}

		Assert.Throws<ArgumentOutOfRangeException>(() => SshEcdsaKeyType.NistP256.Generate(256));

		foreach (SshEcdsaKeyType type in (SshEcdsaKeyType[])[SshEcdsaKeyType.NistP256, SshEcdsaKeyType.NistP384, SshEcdsaKeyType.NistP521])
		{
			using ISshPrivateKey key = type.Generate();
			Assert.Equal(type.Name, key.PublicKey.KeyType);
			Assert.True(type.IsValidPublicKey(key.PublicKey.Blob.Span));
		}
	}

	private static ECCurve Curve(int curve) => curve switch
	{
		384 => ECCurve.NamedCurves.nistP384,
		521 => ECCurve.NamedCurves.nistP521,
		_ => ECCurve.NamedCurves.nistP256,
	};

	private static SshEcdsaKeyType Type(int curve) => curve switch
	{
		384 => SshEcdsaKeyType.NistP384,
		521 => SshEcdsaKeyType.NistP521,
		_ => SshEcdsaKeyType.NistP256,
	};

	private static BigInteger Number(byte[]? value) => new(value, isUnsigned: true, isBigEndian: true);

	private static byte[] RsaForm(RSAParameters parameters) => new PeerDataWriter()
		.WriteMpint(Number(parameters.Modulus))
		.WriteMpint(Number(parameters.Exponent))
		.WriteMpint(Number(parameters.D))
		.WriteMpint(Number(parameters.InverseQ))
		.WriteMpint(Number(parameters.P))
		.WriteMpint(Number(parameters.Q))
		.ToArray();

	private static byte[] EcdsaForm(string curve, ECParameters parameters) => new PeerDataWriter()
		.WriteString(curve)
		.WriteString((byte[])[4, .. parameters.Q.X!, .. parameters.Q.Y!])
		.WriteMpint(Number(parameters.D))
		.ToArray();
}
