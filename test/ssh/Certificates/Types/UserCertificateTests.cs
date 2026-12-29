// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

using GoldBull.Ssh.Agent;
using GoldBull.Ssh.Certificates.Types.Doubles;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;

namespace GoldBull.Ssh.Certificates.Types;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class UserCertificateTests : CertificateTestBase
{
	[Fact]
	[Trait("Case", "TC-CERT-001")]
	public async Task WithoutTheVerb_NoNameIsOfferedAndTheCertificateIsRefused()
	{
		CertificateServer on = await StartServerAsync();
		CertificateServer off = await StartServerAsync(new ServerSetup
		{
			Certificates = false,
			Users = new SshCertificatePublicKeyVerifier(Trust(), Time),
		});
		TestCertificate certificate = UserCertificate();
		CertificateCredential credential = new(certificate.KeyType, certificate.Issue(Authority), certificate.Subject);
		ISshConnection control = await LogOnAsync(on, credential);
		string offeredWhenOn = OfferedHostKeyAlgorithms(on.Network.ReceivedByServer);

		await RefusedAsync(off, certificate);

		Assert.Contains("ecdsa-sha2-nistp256-cert", SignatureAlgorithms(control));
		Assert.Contains("ecdsa-sha2-nistp256-cert", offeredWhenOn, StringComparison.Ordinal);
		await Assert.ThrowsAsync<SshAuthenticationException>(() => ConnectAsync(
			BuildClient(off, certificates: false),
			"server.example.com",
			new SshPublicKeyAuthenticationMethod(credential)));
		Assert.DoesNotContain("-cert", OfferedHostKeyAlgorithms(off.Network.ReceivedByServer), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("rsa", 3072)]
	[InlineData("ecdsa", 256)]
	[InlineData("ecdsa", 384)]
	[InlineData("ecdsa", 521)]
	[Trait("Case", "TC-CERT-002")]
	public async Task EachKeyType_AuthenticatesWithTheSignerOfTheLibrary(string family, int bits)
	{
		SubjectKey subject = Own(family == "rsa" ? SubjectKey.Rsa(bits) : SubjectKey.Ecdsa(bits));
		TestCertificate certificate = UserCertificate(subject);
		SshCertificate parsed = SshCertificate.Parse(certificate.Issue(Authority));
		using ISshPrivateKey key = subject.ToPrivateKey();
		SshCertificateSigner signer = new(parsed, key);
		CertificateServer server = await StartServerAsync();

		await LogOnAsync(server, signer);

		Assert.Equal(certificate.KeyType, parsed.PublicKey.KeyType);
		Assert.Equal(certificate.KeyType, signer.PublicKey.KeyType);
		Assert.Equal(family == "rsa" ? "rsa-sha2-512-cert" : certificate.KeyType, signer.Algorithms[0]);
		Assert.Equal(["alice"], parsed.Principals);
		Assert.Equal(SshCertificateRole.User, parsed.Role);
	}

	[Theory]
	[InlineData("rsa", "ssh-rsa-cert-v01@openssh.com")]
	[InlineData("ecdsa", "ecdsa-sha2-nistp256-cert-v01@openssh.com")]
	[Trait("Case", "TC-CERT-003")]
	public async Task VendorName_IsAcceptedWithTheSameNameInside(string family, string type)
	{
		TestCertificate certificate = UserCertificate(Own(family == "rsa" ? SubjectKey.Rsa() : SubjectKey.Ecdsa())) with { Type = type };
		byte[] blob = certificate.Issue(Authority);
		CertificateServer server = await StartServerAsync();

		await LogOnAsync(server, certificate, blob);

		Assert.Equal(type, SshCertificate.Parse(blob).PublicKey.KeyType);
	}

	[Fact]
	[Trait("Case", "TC-CERT-004")]
	public async Task Ed25519Certificate_IsRefusedAndNeverOffered()
	{
		CertificateServer server = await StartServerAsync();
		ISshConnection control = await LogOnAsync(server, UserCertificate());
		SubjectKey holder = Own(SubjectKey.Ecdsa());
		byte[] blob = new PeerDataWriter()
			.WriteString("ssh-ed25519-cert")
			.WriteString(RandomNumberGenerator.GetBytes(32))
			.WriteString(RandomNumberGenerator.GetBytes(32))
			.WriteUInt64(1)
			.WriteUInt32(1)
			.WriteString("ed25519")
			.WriteString(new PeerDataWriter().WriteString("alice").ToArray())
			.WriteUInt64(0)
			.WriteUInt64(ulong.MaxValue)
			.WriteString(string.Empty)
			.WriteString(string.Empty)
			.WriteString(string.Empty)
			.WriteString(Authority.PublicKey().Blob.Span)
			.WriteString(RandomNumberGenerator.GetBytes(64))
			.ToArray();

		await Assert.ThrowsAsync<SshAuthenticationException>(
			() => LogOnAsync(server, new CertificateCredential("ssh-ed25519-cert", blob, holder)));

		Assert.Contains("ecdsa-sha2-nistp256-cert", SignatureAlgorithms(control));
		Assert.DoesNotContain("ssh-ed25519-cert", SignatureAlgorithms(control));
	}

	[Theory]
	[InlineData("nonce")]
	[InlineData("serial")]
	[InlineData("role")]
	[InlineData("principals")]
	[InlineData("validity")]
	[InlineData("options")]
	[InlineData("signature key")]
	[Trait("Case", "TC-CERT-006")]
	public async Task ChangedField_IsRefusedOnTheSignatureOfTheAuthority(string field)
	{
		TestCertificate certificate = UserCertificate() with { Serial = 0x0102030405060708, Extensions = [("permit-pty", [])] };
		byte[] blob = certificate.Issue(Authority);
		CertificateServer server = await StartServerAsync();
		await LogOnAsync(server, certificate, blob);
		byte[] changed = [.. blob];
		changed[OffsetOf(blob, certificate, field)] ^= 0x01;

		await RefusedAsync(server, certificate, changed);
	}

	[Fact]
	[Trait("Case", "TC-CERT-008")]
	public async Task RequestSignedWithAnotherKey_IsRefused()
	{
		TestCertificate certificate = UserCertificate();
		byte[] blob = certificate.Issue(Authority);
		CertificateServer server = await StartServerAsync();
		await LogOnAsync(server, certificate, blob);

		await Assert.ThrowsAsync<SshAuthenticationException>(
			() => LogOnAsync(server, new CertificateCredential(certificate.KeyType, blob, Own(SubjectKey.Ecdsa()))));
	}

	[Fact]
	[Trait("Case", "TC-CERT-010")]
	public async Task HostCertificate_AuthenticatesNoUser()
	{
		CertificateServer server = await StartServerAsync();

		await RefusedAsync(server, UserCertificate() with { Role = 2 });
	}

	[Fact]
	[Trait("Case", "TC-CERT-013")]
	public async Task UserNameThatIsNoPrincipal_IsRefused()
	{
		CertificateServer server = await StartServerAsync();

		await RefusedAsync(server, UserCertificate() with { Principals = ["bob", "carol"] });
	}

	[Fact]
	[Trait("Case", "TC-CERT-016")]
	public async Task UnknownCriticalOption_IsRefused()
	{
		CertificateServer server = await StartServerAsync();

		await RefusedAsync(server, UserCertificate() with { CriticalOptions = [("no-such-option@example.com", [])] });
	}

	[Fact]
	[Trait("Case", "TC-CERT-017")]
	public async Task UnknownExtensionAndReservedContent_AreIgnored()
	{
		CertificateServer server = await StartServerAsync();

		await LogOnAsync(server, UserCertificate() with { Extensions = [("no-such-extension@example.com", [])], Reserved = new byte[16] });
	}

	[Theory]
	[InlineData("out of order")]
	[InlineData("repeated")]
	[InlineData("flag with a value")]
	[Trait("Case", "TC-CERT-018")]
	public async Task OptionsThatAreNotWellFormed_AreRefused(string fault)
	{
		(string, byte[])[] extensions = fault switch
		{
			"out of order" => [("permit-pty", []), ("permit-port-forwarding", [])],
			"repeated" => [("permit-pty", []), ("permit-pty", [])],
			_ => [("permit-pty", TestCertificate.Text("yes"))],
		};
		TestCertificate certificate = UserCertificate() with { Extensions = extensions };
		byte[] blob = certificate.Issue(Authority);
		CertificateServer server = await StartServerAsync();

		await RefusedAsync(server, certificate, blob);

		SshKeyException failure = Assert.Throws<SshKeyException>(() => SshCertificate.Parse(blob));
		Assert.Equal(SshKeyFailure.Malformed, failure.Failure);
	}

	[Theory]
	[InlineData(15, false)]
	[InlineData(16, true)]
	[Trait("Case", "TC-CERT-033")]
	public async Task Nonce_MustHaveSixteenBytes(int length, bool accepted)
	{
		TestCertificate certificate = UserCertificate() with { Nonce = RandomNumberGenerator.GetBytes(length) };
		CertificateServer server = await StartServerAsync();

		await AssertOutcomeAsync<SshAuthenticationException>(LogOnAsync(server, certificate), accepted);
	}

	[Theory]
	[InlineData("rsa")]
	[InlineData("ecdsa")]
	[Trait("Case", "TC-CERT-034")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The pair owns the private key it is given.")]
	public async Task PrivateKeyForm_IsReadBackAndSignsInTheAgent(string family)
	{
		SubjectKey subject = Own(family == "rsa" ? SubjectKey.Rsa() : SubjectKey.Ecdsa());
		TestCertificate certificate = UserCertificate(subject);
		byte[] blob = certificate.Issue(Authority);
		PeerDataWriter expected = new PeerDataWriter().WriteString(blob);
		subject.WritePrivateFields(expected);
		using SshCertificatePrivateKey key = new(SshCertificate.Parse(blob), subject.ToPrivateKey());

		// The library exports and reads the fields that follow the type name, for a certificate as for any key.
		byte[] fields = key.ExportAgentPrivateKey().ToArray();
		byte[] form = [.. new PeerDataWriter().WriteString(certificate.KeyType).ToArray(), .. fields];

		Assert.Equal(expected.ToArray(), fields);
		CertificateServer server = await StartServerAsync();
		Assert.True(server.Registry.KeyTypes.TryGet(certificate.KeyType, out ISshKeyType? keyType));
		using ISshPrivateKey read = keyType.ImportAgentPrivateKey(fields, out int bytesRead);
		Assert.Equal(fields.Length, bytesRead);
		Assert.Equal(blob, read.PublicKey.Blob.ToArray());
		await SignInAgentAsync(server.Registry, form, blob, family == "rsa" ? 4u : 0u);
	}

	[Fact]
	[Trait("Case", "TC-CERT-035")]
	public async Task TruncatedOrOversizedBlob_GetsAFailureAndNothingElse()
	{
		TestCertificate certificate = UserCertificate();
		byte[] blob = certificate.Issue(Authority);
		CertificateServer server = await StartServerAsync();
		await LogOnAsync(server, certificate, blob);
		List<byte[]> damaged = [.. FieldEnds(blob).SkipLast(1).Select(end => blob[..end])];
		damaged.Add([.. blob, 0]);
		byte[] oversized = [.. blob];
		oversized.AsSpan(4 + certificate.KeyType.Length, 4).Fill(0xFF);
		damaged.Add(oversized);

		foreach (byte[] candidate in damaged)
		{
			await RefusedAsync(server, certificate, candidate);
			Assert.Throws<SshKeyException>(() => SshCertificate.Parse(candidate));
		}

		await LogOnAsync(server, certificate, blob);
	}

	private static string[] SignatureAlgorithms(ISshConnection connection) =>
		Encoding.ASCII.GetString(connection.PeerExtensions["server-sig-algs"].Span).Split(',');

	// The first packet after the identification string is the clear KEXINIT.
	private static string OfferedHostKeyAlgorithms(byte[] received)
	{
		int start = received.AsSpan().IndexOf("\r\n"u8) + 2;
		PeerDataReader reader = new(received.AsMemory(start + 4 + 1));
		Assert.Equal(20, reader.ReadByte());

		for (int index = 0; index < 16; index++)
		{
			reader.ReadByte();
		}

		reader.ReadNameList();

		return string.Join(',', reader.ReadNameList());
	}

	// Where each length-prefixed or fixed field of an ECDSA certificate ends.
	private static List<int> FieldEnds(byte[] blob)
	{
		List<int> ends = [];
		int offset = 0;

		foreach (int fixedLength in new[] { 0, 0, 0, 0, 8, 4, 0, 0, 8, 8, 0, 0, 0, 0, 0 })
		{
			offset += fixedLength > 0 ? fixedLength : 4 + BinaryPrimitives.ReadInt32BigEndian(blob.AsSpan(offset));
			ends.Add(offset);
		}

		return ends;
	}

	private static int OffsetOf(byte[] blob, TestCertificate certificate, string field)
	{
		List<int> ends = FieldEnds(blob);

		return field switch
		{
			"nonce" => ends[1] - 1,
			"serial" => ends[4] - 1,
			"role" => ends[5] - 1,
			"principals" => ends[7] - 1,
			"validity" => ends[9] - 2,
			"options" => ends[11] - 5,
			"signature key" => ends[13] - 1,
			_ => throw new ArgumentOutOfRangeException(nameof(certificate), field, null),
		};
	}

	private async Task SignInAgentAsync(ISshRegistry registry, byte[] form, byte[] blob, uint flags)
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		await using SshAgent agent = new(registry);
		Task serving = agent.ServeAsync(server, Token);

		byte[] added = await ExchangeAsync(client.Stream, [17, .. form, .. new PeerDataWriter().WriteString("certificate").ToArray()]);
		byte[] signed = await ExchangeAsync(client.Stream, [13, .. new PeerDataWriter().WriteString(blob).WriteString("data"u8).WriteUInt32(flags).ToArray()]);

		Assert.Equal([6], added);
		Assert.Equal(14, signed[0]);
		await client.DisposeAsync();
		await serving.WaitAsync(Token);
		await server.DisposeAsync();
	}

	private async Task<byte[]> ExchangeAsync(Stream stream, byte[] message)
	{
		await stream.WriteAsync(new PeerDataWriter().WriteString(message).ToArray(), Token);
		byte[] length = new byte[4];
		await stream.ReadExactlyAsync(length, Token);
		byte[] reply = new byte[BinaryPrimitives.ReadInt32BigEndian(length)];
		await stream.ReadExactlyAsync(reply, Token);

		return reply;
	}
}
