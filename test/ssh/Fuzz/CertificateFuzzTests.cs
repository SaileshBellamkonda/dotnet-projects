// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Certificates.Types;
using GoldBull.Ssh.Certificates.X509;
using GoldBull.Ssh.Signatures;

namespace GoldBull.Ssh.Fuzz;

/// <summary>
/// What carries somebody's word for a key or for a file: certificates, the X.509 key blob (RFC 6187 section 2.1), OCSP
/// responses (RFC 6960 section 4.2) and signature files.
/// </summary>
public sealed class CertificateFuzzTests
{
	[Fact]
	public async Task Certificates()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		List<byte[]> seeds = [];

		foreach (ISshSigner subject in new ISshSigner[] { Seeds.Rsa, Seeds.Ecdsa })
		{
			seeds.Add(await CertificateAsync(subject.PublicKey, token));
		}

		await Fuzzer.RunAsync(
			seeds,
			static input => _ = SshCertificate.Parse(input),
			20_000,
			typeof(SshKeyException));
	}

	[Fact]
	public async Task X509KeyBlobsAndOcspResponses()
	{
		const string format = "x509v3-ecdsa-sha2-nistp256";
		using X509Seeds x509 = new();
		byte[] response = x509.Response;
		byte[] blob = Seeds.Fields((ref writer) =>
		{
			writer.WriteString(format);
			writer.WriteUInt32(2);
			writer.WriteString(x509.Leaf.RawData);
			writer.WriteString(x509.Authority.RawData);
			writer.WriteUInt32(1);
			writer.WriteString(response);
		});

		Assert.Equal(SshX509RevocationStatus.Good, SshX509OcspResponse.Read(response, x509.Leaf, x509.Authority, X509Seeds.Now));

		await Fuzzer.RunAsync([blob], static input => _ = SshX509Blob.Read(input, new SshX509Limits()), 20_000, typeof(SshException));
		await Fuzzer.RunAsync(
			[blob],
			static input => SshX509PublicKey.Parse(new SshPublicKey { KeyType = format, Blob = input }).Dispose(),
			10_000,
			typeof(SshKeyException));
		await Fuzzer.RunAsync(
			[response],
			input => _ = SshX509OcspResponse.Read(input, x509.Leaf, x509.Authority, X509Seeds.Now),
			20_000);
	}

	[Fact]
	public async Task SignatureFiles()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		byte[] message = Seeds.Utf8("a signed file");
		using MemoryStream signed = new(message);
		string file = await SshSignatureFile.SignAsync(signed, Seeds.Ecdsa, "fuzz", cancellationToken: token);
		SshSignatureFileVerificationOptions options = new()
		{
			Namespace = "fuzz",
			TrustedKeys = [Seeds.Ecdsa.PublicKey],
			Algorithms = ["ecdsa-sha2-nistp256"],
			Registry = Seeds.Registry,
		};

		// The text of the file, then what its base64 holds, which a change of the text seldom reaches.
		await Fuzzer.RunAsync(
			[Seeds.Utf8(file)],
			async (input, caseToken) =>
			{
				using MemoryStream data = new(message);
				_ = await SshSignatureFile.VerifyAsync(data, System.Text.Encoding.UTF8.GetString(input), options, caseToken);
			},
			10_000,
			typeof(SshSignatureFileException));
		await Fuzzer.RunAsync(
			[SshSignatureArmor.Read(file)],
			async (input, caseToken) =>
			{
				using MemoryStream data = new(message);
				_ = await SshSignatureFile.VerifyAsync(data, Armor(input), options, caseToken);
			},
			10_000,
			typeof(SshSignatureFileException));

		static string Armor(byte[] content) => $"-----BEGIN SSH SIGNATURE-----\n{Convert.ToBase64String(content)}\n-----END SSH SIGNATURE-----\n";
	}

	// The fields of a certificate in their order: nonce, the subject's own public fields, then what the authority says.
	private static async Task<byte[]> CertificateAsync(SshPublicKey subject, CancellationToken cancellationToken)
	{
		byte[] fields = subject.Blob[(4 + subject.KeyType.Length)..].ToArray();
		byte[] signed = Seeds.Join(
			Seeds.Fields((ref writer) =>
			{
				writer.WriteString(subject.KeyType + "-cert");
				writer.WriteString(RandomNumberGenerator.GetBytes(32));
			}),
			fields,
			Seeds.Fields(static (ref writer) =>
			{
				writer.WriteUInt64(1);
				writer.WriteUInt32(1);
				writer.WriteString("fuzz certificate");
				writer.WriteString(Seeds.Fields(static (ref list) => list.WriteString("alice")));
				writer.WriteUInt64(0);
				writer.WriteUInt64(ulong.MaxValue);
				writer.WriteString(Option("force-command", "uptime"));
				writer.WriteString(Option("permit-pty", value: null));
				writer.WriteString("");
				writer.WriteString(Seeds.Ecdsa.PublicKey.Blob.Span);
			}));
		ReadOnlyMemory<byte> signature = await Seeds.Ecdsa.SignAsync("ecdsa-sha2-nistp256", signed, cancellationToken);

		return Seeds.Join(signed, Seeds.Fields((ref writer) => writer.WriteString(signature.Span)));

		static byte[] Option(string name, string? value) => Seeds.Fields((ref writer) =>
		{
			writer.WriteString(name);
			writer.WriteString(value is null ? [] : Seeds.Fields((ref inner) => inner.WriteString(value)));
		});
	}
}
