// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Certificates.Types;
using GoldBull.Ssh.Extensions.Experimental.Doubles;
using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.TestKit.Peers;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Extensions.Experimental.KeyFormat;

/// <summary>The revision of RFC 4716 (draft-josefsson-ssh-rfc4716-00).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KeyFormatTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	[Trait("Case", "TC-EXT-017")]
	public async Task StableReader_RefusesACertificateBody()
	{
		byte[] blob = await CertificateAsync();
		using ServiceProvider provider = Registry(certificates: false);

		SshKeyException refused = Assert.Throws<SshKeyException>(
			() => SshPublicKeyFile.Parse(Armour(blob), provider.GetRequiredService<ISshRegistry>()));

		Assert.Equal(SshKeyFailure.Unsupported, refused.Failure);
	}

	[Fact]
	[Trait("Case", "TC-EXT-018")]
	public async Task Certificate_SurvivesTheFileFormatByteForByte()
	{
		byte[] blob = await CertificateAsync();
		using ServiceProvider provider = Registry(certificates: true);
		SshPublicKeyFile file = new()
		{
			Key = new SshPublicKey { KeyType = SshCertificateAlgorithmNames.ECDSA_SHA2_NISTP256, Blob = blob },
			Comment = "a certificate",
		};

		SshPublicKeyFile read = SshRfc4716RevisionFile.Parse(file.Write(), provider.GetRequiredService<ISshRegistry>());

		Assert.Equal(blob, read.Key.Blob.ToArray());
		Assert.Equal(SshCertificateAlgorithmNames.ECDSA_SHA2_NISTP256, read.Key.KeyType);
		Assert.Equal("a certificate", read.Comment);
	}

	// A certificate body is read only when it is a whole certificate, and no more is read than the limit.
	[Theory]
	[InlineData("cut")]
	[InlineData("trailing")]
	[InlineData("large")]
	[InlineData("long-line")]
	[InlineData("long-header")]
	[Trait("Case", "TC-EXT-018")]
	public async Task MalformedOrOversizedFile_IsRefused(string fault)
	{
		byte[] blob = await CertificateAsync();
		using ServiceProvider provider = Registry(certificates: true);
		string text = fault switch
		{
			"cut" => Armour(blob[..^5]),
			"trailing" => Armour([.. blob, 0]),
			"large" => Armour(blob),
			"long-line" => Armour(blob).Replace("KEY ----\n", "KEY ----\nComment: " + new string('c', 80) + "\n", StringComparison.Ordinal),
			_ => Armour(blob).Replace("KEY ----\n", "KEY ----\nComment: " + string.Concat(Enumerable.Repeat(new string('c', 60) + "\\\n", 20)) + "\n", StringComparison.Ordinal),
		};
		SshKeyFileOptions? options = fault == "large" ? new SshKeyFileOptions { MaximumFileSize = 64 } : null;

		SshKeyException refused = Assert.Throws<SshKeyException>(
			() => SshRfc4716RevisionFile.Parse(text, provider.GetRequiredService<ISshRegistry>(), options));

		Assert.Equal(fault == "large" ? SshKeyFailure.LimitExceeded : SshKeyFailure.Malformed, refused.Failure);
		using MemoryStream stream = new(Encoding.UTF8.GetBytes(text));
		await Assert.ThrowsAsync<SshKeyException>(
			async () => await SshRfc4716RevisionFile.ReadAsync(stream, provider.GetRequiredService<ISshRegistry>(), options, Token));
	}

	[Fact]
	[Trait("Case", "TC-EXT-019")]
	public void Fingerprint_StaysSha256()
	{
		using SshEcdsaPrivateKey key = TestKeys.Ecdsa();
		byte[] blob = key.PublicKey.Blob.ToArray();

		string fingerprint = SshFingerprint.Compute(blob);

		Assert.Equal("SHA256:" + Convert.ToBase64String(SHA256.HashData(blob)).TrimEnd('='), fingerprint);
	}

	private static ServiceProvider Registry(bool certificates)
	{
		ServiceCollection services = new();
		ISshBuilder builder = services.AddSsh();

		if (certificates)
		{
			builder.ConfigureAlgorithms(algorithms => algorithms.AddCertificates(Ends.OWNER));
		}

		return services.BuildServiceProvider();
	}

	/// <summary>Writes the RFC 4716 form of a blob by hand, 70 characters a line.</summary>
	private static string Armour(byte[] blob)
	{
		IEnumerable<string> lines = Convert.ToBase64String(blob).Chunk(70).Select(line => new string(line));

		return $"---- BEGIN SSH2 PUBLIC KEY ----\n{string.Join('\n', lines)}\n---- END SSH2 PUBLIC KEY ----\n";
	}

	/// <summary>A user certificate of a new ECDSA key, signed by a new authority (draft-ietf-sshm-cert-03 section 2).</summary>
	private static async Task<byte[]> CertificateAsync()
	{
		using SshEcdsaPrivateKey subject = TestKeys.Ecdsa();
		using SshEcdsaPrivateKey authority = TestKeys.Ecdsa();
		PeerDataReader fields = new(subject.PublicKey.Blob);
		fields.ReadString();
		byte[] curve = fields.ReadString().ToArray();
		byte[] point = fields.ReadString().ToArray();
		byte[] signed = new PeerDataWriter()
			.WriteString(SshCertificateAlgorithmNames.ECDSA_SHA2_NISTP256)
			.WriteString(RandomNumberGenerator.GetBytes(32))
			.WriteString(curve)
			.WriteString(point)
			.WriteUInt64(1)
			.WriteUInt32(1)
			.WriteString("rfc4716")
			.WriteString(Array.Empty<byte>())
			.WriteUInt64(0)
			.WriteUInt64(ulong.MaxValue)
			.WriteString(Array.Empty<byte>())
			.WriteString(Array.Empty<byte>())
			.WriteString(Array.Empty<byte>())
			.WriteString(authority.PublicKey.Blob.ToArray())
			.ToArray();
		ReadOnlyMemory<byte> signature = await authority.SignAsync("ecdsa-sha2-nistp256", signed, Token);

		return [.. signed, .. new PeerDataWriter().WriteString(signature.ToArray()).ToArray()];
	}
}
