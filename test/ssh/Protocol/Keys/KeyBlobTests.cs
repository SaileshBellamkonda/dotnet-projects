// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>Public key blobs, fingerprints and plugged-in key types (RFC 4253 section 6.6; RFC 5656 section 3.1).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class KeyBlobTests
{
	[Theory]
	[InlineData(0)]
	[InlineData(256)]
	[InlineData(384)]
	[InlineData(521)]
	[Trait("Case", "TC-KEYS-001")]
	public void PublicBlob_HasTheLayoutOfItsType_AndReadsBack(int curve)
	{
		using RSA rsa = RSA.Create(2048);
		using ECDsa ecdsa = ECDsa.Create(curve switch
		{
			384 => ECCurve.NamedCurves.nistP384,
			521 => ECCurve.NamedCurves.nistP521,
			_ => ECCurve.NamedCurves.nistP256,
		});
		using ISshPrivateKey key = curve == 0 ? new SshRsaPrivateKey(rsa) : new SshEcdsaPrivateKey(ecdsa);
		byte[] expected = curve == 0 ? KeyFixtures.RsaBlob(rsa) : KeyFixtures.EcdsaBlob(ecdsa);

		SshPublicKeyFile read = SshPublicKeyFile.Parse(new SshPublicKeyFile { Key = key.PublicKey }.Write(), KeyFixtures.Registry());

		Assert.Equal(expected, key.PublicKey.Blob.ToArray());
		Assert.Equal(expected, read.Key.Blob.ToArray());
		Assert.Equal(curve == 0 ? "ssh-rsa" : $"ecdsa-sha2-nistp{curve}", read.Key.KeyType);
	}

	[Fact]
	[Trait("Case", "TC-KEYS-002")]
	public void DssBlob_IsUnsupported()
	{
		byte[] blob = new PeerDataWriter().WriteString("ssh-dss").WriteMpint(23).WriteMpint(11).WriteMpint(4).WriteMpint(8).ToArray();

		SshKeyException exception = Assert.Throws<SshKeyException>(() => SshPublicKeyFile.Parse(KeyFixtures.File(blob), KeyFixtures.Registry()));

		Assert.Equal(SshKeyFailure.Unsupported, exception.Failure);
	}

	[Theory]
	[InlineData("truncated")]
	[InlineData("trailing")]
	[InlineData("overlong")]
	[InlineData("unknown")]
	[InlineData("curve")]
	[InlineData("off curve")]
	[Trait("Case", "TC-KEYS-003")]
	public void MalformedBlob_IsRejected(string kind)
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		byte[] valid = KeyFixtures.EcdsaBlob(key);
		PeerDataReader reader = new(valid);
		reader.ReadString();
		reader.ReadString();
		byte[] point = reader.ReadString().ToArray();
		byte[] blob = kind switch
		{
			"truncated" => valid[..^10],
			"trailing" => [.. valid, 0],
			"overlong" => [0xff, 0xff, 0xff, 0xff, .. valid.AsSpan(4)],
			"unknown" => new PeerDataWriter().WriteString("unknown@goldbull.test").WriteString(point).ToArray(),
			"curve" => new PeerDataWriter().WriteString("ecdsa-sha2-nistp256").WriteString("nistp384").WriteString(point).ToArray(),
			_ => [.. valid[..^1], (byte)(valid[^1] ^ 1)],
		};

		Assert.ThrowsAny<SshKeyException>(() => SshPublicKeyFile.Parse(KeyFixtures.File(blob), KeyFixtures.Registry()));
	}

	[Fact]
	[Trait("Case", "TC-KEYS-014")]
	[SuppressMessage("Security", "CA5351:Do Not Use Broken Cryptographic Algorithms", Justification = "RFC 4716 section 4 defines the MD5 form.")]
	public void Fingerprints_AreSha256ByDefault_AndTheMd5Form()
	{
		byte[] blob = KeyFixtures.PublicKey().Blob.ToArray();

		string expected = "SHA256:" + Convert.ToBase64String(SHA256.HashData(blob)).TrimEnd('=');

		Assert.Equal(expected, SshFingerprint.Compute(blob));
		Assert.Equal(expected, SshFingerprint.Sha256(blob));
		Assert.Equal(
			string.Join(':', MD5.HashData(blob).Select(static value => value.ToString("x2", System.Globalization.CultureInfo.InvariantCulture))),
			SshFingerprint.Md5(blob),
			ignoreCase: true);
	}

	[Fact]
	[Trait("Case", "TC-KEYS-015")]
	public void PluggedKeyType_ReadsAndWritesItsFiles_AndIsUnknownWithoutIt()
	{
		byte[] value = [.. Enumerable.Range(1, 32).Select(static number => (byte)number)];
		using ConsumerKeyType.Key key = new(value);
		ConsumerKeyType type = new();
		TestRegistry registry = TestRegistry.Default();
		registry.KeyTypes.Add(type);
		string publicFile = new SshPublicKeyFile { Key = key.PublicKey }.Write();
		string privateFile = SshPrivateKeyFile.Write(key, new SshPrivateKeyWriteOptions { Passphrase = "passphrase".AsMemory(), Iterations = 1000 });

		Assert.Equal(key.PublicKey.Blob.ToArray(), SshPublicKeyFile.Parse(publicFile, registry).Key.Blob.ToArray());
		using ISshPrivateKey read = SshPrivateKeyFile.Parse(privateFile, registry, "passphrase");
		Assert.Equal(key.PublicKey.Blob.ToArray(), read.PublicKey.Blob.ToArray());
		Assert.Equal(
			"SHA256:" + Convert.ToBase64String(SHA256.HashData(value)).TrimEnd('='),
			SshFingerprint.Sha256(type.GetFingerprintInput(key.PublicKey).Span));

		registry.KeyTypes.Remove(ConsumerKeyType.NAME);

		Assert.Equal(SshKeyFailure.Unsupported, Assert.Throws<SshKeyException>(() => SshPublicKeyFile.Parse(publicFile, registry)).Failure);
		Assert.Equal(SshKeyFailure.Unsupported, Assert.Throws<SshKeyException>(() => SshPrivateKeyFile.Parse(privateFile, registry, "passphrase")).Failure);
	}
}
