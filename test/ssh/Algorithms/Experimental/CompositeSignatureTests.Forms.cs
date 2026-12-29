// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Algorithms.Experimental.Doubles;
using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.TestKit.Peers;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Algorithms.Experimental;

/// <content>Halves of other keys, and the private forms of a composite key.</content>
public sealed partial class CompositeSignatureTests
{
	[Theory]
	[InlineData("plain signature as the ML-DSA half")]
	[InlineData("half without the context")]
	[Trait("Case", "TC-PQ-045")]
	public async Task MlDsaHalf_IsBoundToTheComposite(string change)
	{
		using ServiceProvider provider = Ends.With(algorithms => algorithms.AddCompositeSignatures(Ends.OWNER));
		using SshCompositePrivateKey key = SshCompositePrivateKey.Generate();
		byte[] data = "data"u8.ToArray();
		byte[] value = Wire.Value(await key.SignAsync(NAME, data, Token), NAME);
		using MLDsa mlDsa = MlDsaOf(key);
		byte[] half = change == "half without the context"
			? mlDsa.SignData([.. "CompositeAlgorithmSignatures2025"u8, .. Encoding.ASCII.GetBytes(LABEL), 0, .. SHA512.HashData(data)])
			: mlDsa.SignData(data);
		byte[] right = mlDsa.SignData([.. "CompositeAlgorithmSignatures2025"u8, .. Encoding.ASCII.GetBytes(LABEL), 0, .. SHA512.HashData(data)], Encoding.ASCII.GetBytes(LABEL));

		// The same key, made again here, gives a half the library takes, so only the change is what it refuses.
		Assert.True(Algorithm(provider).Verify(key.PublicKey, data, Wire.Blob(NAME, [.. right, .. value[ML_DSA_SIGNATURE..]])));
		Assert.False(Algorithm(provider).Verify(key.PublicKey, data, Wire.Blob(NAME, [.. half, .. value[ML_DSA_SIGNATURE..]])));
	}

	[Fact]
	[Trait("Case", "TC-PQ-045")]
	public async Task MlDsaHalf_IsNoPlainSignature()
	{
		using ServiceProvider provider = Ends.With(algorithms => algorithms.AddMlDsa(Ends.OWNER));
		using SshCompositePrivateKey key = SshCompositePrivateKey.Generate();
		byte[] data = "data"u8.ToArray();
		byte[] value = Wire.Value(await key.SignAsync(NAME, data, Token), NAME);
		byte[] mlDsaKey = Parts(key.PublicKey.Blob).MlDsa;
		SshPublicKey plain = new() { KeyType = "ssh-mldsa-87", Blob = Wire.Blob("ssh-mldsa-87", mlDsaKey) };
		Assert.True(Ends.Registry(provider).PublicKeyAlgorithms.TryGet("ssh-mldsa-87", out ISshPublicKeyAlgorithm? algorithm));

		Assert.False(algorithm.Verify(plain, data, Wire.Blob("ssh-mldsa-87", value[..ML_DSA_SIGNATURE])));
	}

	[Fact]
	[Trait("Case", "TC-PQ-047")]
	public async Task KeyFile_ReadsTheKeyBack()
	{
		using ServiceProvider provider = Ends.With(algorithms => algorithms.AddCompositeSignatures(Ends.OWNER));
		using SshCompositePrivateKey key = SshCompositePrivateKey.Generate();

		string text = SshPrivateKeyFile.Write(key, new SshPrivateKeyWriteOptions { Unencrypted = true });
		using ISshPrivateKey read = SshPrivateKeyFile.Parse(text, Ends.Registry(provider));

		Assert.Equal(key.PublicKey.Blob.ToArray(), read.PublicKey.Blob.ToArray());
		byte[] data = "data"u8.ToArray();
		ReadOnlyMemory<byte> signature = await read.SignAsync(NAME, data, Token);
		Assert.True(Algorithm(provider).Verify(key.PublicKey, data, signature.Span));
	}

	[Theory]
	[InlineData("another version")]
	[InlineData("another curve")]
	[InlineData("trailing byte")]
	[Trait("Case", "TC-PQ-047")]
	public void DamagedStoredKey_IsRefused(string change)
	{
		using ServiceProvider provider = Ends.With(algorithms => algorithms.AddCompositeSignatures(Ends.OWNER));
		using SshCompositePrivateKey key = SshCompositePrivateKey.Generate();
		byte[] stored = key.ExportPkcs8PrivateKey().ToArray();
		byte[] changed = change switch
		{
			"trailing byte" => [.. stored, 0],
			_ => [.. stored],
		};

		if (change == "another version")
		{
			// The version is the integer right after the outer sequence.
			Assert.Equal((byte[])[2, 1, 0], changed[2..5]);
			changed[4] = 1;
		}
		else if (change == "another curve")
		{
			// The last byte of the object identifier of secp384r1 turned into the one of secp521r1.
			Assert.Equal((byte)0x22, changed[^1]);
			changed[^1] = 0x23;
		}

		Assert.True(Ends.Registry(provider).KeyTypes.TryGet(NAME, out ISshKeyType? type));
		SshKeyException refused = Assert.Throws<SshKeyException>(() => type.ImportPkcs8PrivateKey(changed));

		Assert.Equal(SshKeyFailure.Malformed, refused.Failure);

		// Cut short, it is no structure at all, and no key is made of it.
		Assert.Null(type.ImportPkcs8PrivateKey(stored.AsSpan(..^1)));
	}

	[Theory]
	[InlineData("none")]
	[InlineData("seed of another key")]
	[InlineData("scalar of another key")]
	[InlineData("trailing byte in the private value")]
	[InlineData("no scalar")]
	[Trait("Case", "TC-PQ-047")]
	public void AgentForm_HasToHoldTheHalvesOfItsPublicKey(string change)
	{
		using ServiceProvider provider = Ends.With(algorithms => algorithms.AddCompositeSignatures(Ends.OWNER));
		using SshCompositePrivateKey key = SshCompositePrivateKey.Generate();
		using SshCompositePrivateKey other = SshCompositePrivateKey.Generate();
		(byte[] publicValue, byte[] secret) = AgentFields(key);
		byte[] theirs = AgentFields(other).Secret;
		byte[] changed = change switch
		{
			"seed of another key" => [.. theirs[..32], .. secret[32..]],
			"scalar of another key" => [.. secret[..32], .. theirs[32..]],
			"trailing byte in the private value" => [.. secret, 0],
			"no scalar" => secret[..32],
			_ => secret,
		};
		byte[] data = [.. Wire.String(publicValue), .. Wire.String(changed)];
		Assert.True(Ends.Registry(provider).KeyTypes.TryGet(NAME, out ISshKeyType? type));

		if (change == "none")
		{
			using ISshPrivateKey read = type.ImportAgentPrivateKey(data, out int bytesRead);

			Assert.Equal(data.Length, bytesRead);
			Assert.Equal(key.PublicKey.Blob.ToArray(), read.PublicKey.Blob.ToArray());
		}
		else
		{
			SshKeyException refused = Assert.Throws<SshKeyException>(() => type.ImportAgentPrivateKey(data, out _));

			Assert.Equal(SshKeyFailure.Malformed, refused.Failure);
		}
	}

#pragma warning disable SYSLIB5006 // The composite class of .NET is experimental; it is a second implementation to compare with.
	[Fact]
	[Trait("Case", "TC-PQ-011")]
	public async Task CompositeClassOfThePlatform_AgreesWithTheLibrary()
	{
		Assert.SkipUnless(
			CompositeMLDsa.IsSupported && CompositeMLDsa.IsAlgorithmSupported(CompositeMLDsaAlgorithm.MLDsa87WithECDsaP384),
			"The platform has no composite ML-DSA.");
		using ServiceProvider provider = Ends.With(algorithms => algorithms.AddCompositeSignatures(Ends.OWNER));
		using SshCompositePrivateKey key = SshCompositePrivateKey.Generate();
		byte[] data = "data"u8.ToArray();
		(byte[] mlDsaKey, byte[] point) = Parts(key.PublicKey.Blob);
		using CompositeMLDsa platform = CompositeMLDsa.ImportPkcs8PrivateKey(key.ExportPkcs8PrivateKey().ToArray());
		Assert.Equal((byte[])[.. mlDsaKey, .. point], platform.ExportCompositeMLDsaPublicKey());

		// The library signs and the platform verifies: it takes the ECDSA signature in DER.
		(byte[] mlDsaSignature, byte[] ecdsa) = SignatureParts((await key.SignAsync(NAME, data, Token)).ToArray());
		byte[] composed = [.. mlDsaSignature, .. Der(ecdsa)];
		Assert.True(platform.VerifyData(data, composed));

		// The platform signs and the library verifies.
		byte[] theirs = platform.SignData(data);
		byte[] value = [.. theirs[..ML_DSA_SIGNATURE], .. Mpints(theirs.AsSpan(ML_DSA_SIGNATURE))];
		Assert.True(Algorithm(provider).Verify(key.PublicKey, data, Wire.Blob(NAME, value)));

		// And a key the platform stores is one the library reads.
		using CompositeMLDsa made = CompositeMLDsa.GenerateKey(CompositeMLDsaAlgorithm.MLDsa87WithECDsaP384);
		Assert.True(Ends.Registry(provider).KeyTypes.TryGet(NAME, out ISshKeyType? type));
		using ISshPrivateKey? read = type.ImportPkcs8PrivateKey(made.ExportPkcs8PrivateKey());
		Assert.NotNull(read);
		byte[] publicValue = Wire.Value(read.PublicKey.Blob, NAME);
		Assert.Equal((byte[])[.. publicValue[..ML_DSA_KEY], .. publicValue[(ML_DSA_KEY + sizeof(uint))..]], made.ExportCompositeMLDsaPublicKey());
	}
#pragma warning restore SYSLIB5006

	private static byte[] Der(byte[] fixedForm)
	{
		AsnWriter writer = new(AsnEncodingRules.DER);

		using (writer.PushSequence())
		{
			writer.WriteInteger(new BigInteger(fixedForm.AsSpan(0, 48), isUnsigned: true, isBigEndian: true));
			writer.WriteInteger(new BigInteger(fixedForm.AsSpan(48), isUnsigned: true, isBigEndian: true));
		}

		return writer.Encode();
	}

	// An mpint and an integer of DER hold the same bytes.
	private static byte[] Mpints(ReadOnlySpan<byte> der)
	{
		AsnDecoder.ReadSequence(der, AsnEncodingRules.DER, out int offset, out int length, out _);
		ReadOnlySpan<byte> numbers = der.Slice(offset, length);
		ReadOnlySpan<byte> r = AsnDecoder.ReadIntegerBytes(numbers, AsnEncodingRules.DER, out int consumed);
		ReadOnlySpan<byte> s = AsnDecoder.ReadIntegerBytes(numbers[consumed..], AsnEncodingRules.DER, out _);

		return [.. Wire.String(r), .. Wire.String(s)];
	}

	// The ML-DSA key of a composite key, made again from what an agent is given.
	private static MLDsa MlDsaOf(SshCompositePrivateKey key) => MLDsa.ImportMLDsaPrivateSeed(MLDsaAlgorithm.MLDsa87, AgentFields(key).Secret.AsSpan(0, 32));

	private static (byte[] PublicValue, byte[] Secret) AgentFields(SshCompositePrivateKey key)
	{
		PeerDataReader fields = new(key.ExportAgentPrivateKey());

		return (fields.ReadString().ToArray(), fields.ReadString().ToArray());
	}
}
