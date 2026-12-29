// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using GoldBull.Ssh.Certificates.X509.Doubles;

using Microsoft.Extensions.DependencyInjection;

using static GoldBull.Ssh.Certificates.X509.SshX509AlgorithmNames;

namespace GoldBull.Ssh.Certificates.X509;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class X509Tests : IDisposable
{
	private const string HOST = "server.example.test";
	private const string OWNER = HostKeyCheck.OWNER;

	private static readonly string[] MODERN = [X509V3_ECDSA_SHA2_NISTP256, X509V3_ECDSA_SHA2_NISTP384, X509V3_ECDSA_SHA2_NISTP521, X509V3_RSA2048_SHA256];
	private static readonly string[] LEGACY = [X509V3_SSH_RSA, X509V3_SSH_DSS];

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly TestAuthority _root = TestAuthority.CreateRoot();

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The root disposes what it issues.")]
	private readonly TestAuthority _intermediate;

	public X509Tests()
	{
		_timeout.CancelAfter(TimeSpan.FromSeconds(20));
		_intermediate = _root.CreateIntermediate();
	}

	private CancellationToken Token => _timeout.Token;

	private static CertificateShape ForHost => new() { DnsNames = [HOST] };

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-X509-001")]
	public async Task Names_AreOfferedOnlyWithThePackage(bool added)
	{
		string[] offered = await ClientHostKeyOfferAsync(added);
		string[] signatures = await ServerSignatureAlgorithmsAsync(added);

		foreach (string[] names in (string[][])[offered, signatures])
		{
			Assert.NotEmpty(names);
			Assert.Equal(added ? MODERN.Length : 0, names.Count(name => MODERN.Contains(name)));
			Assert.DoesNotContain(names, name => LEGACY.Contains(name));
		}
	}

	[Fact]
	[Trait("Case", "TC-X509-002")]
	public async Task EcdsaCertificateHostKey_IsAccepted_WithTheChainInTheBlob()
	{
		TestIdentity server = _intermediate.Issue("server", ForHost);
		using SshEcdsaPrivateKey key = new((ECDsa)server.Key);
		SshX509Signer signer = new(X509V3_ECDSA_SHA2_NISTP256, [server.Certificate, _intermediate.Certificate], key);
		SshX509HostKeyVerifier verifier = new(HostOptions());
		Capture capture = new(verifier);

		HostKeyOutcome outcome = await HostKeyCheck.RunAsync(signer, capture, Token);

		Assert.Null(outcome.ClientFailure);
		Assert.Equal(X509V3_ECDSA_SHA2_NISTP256, outcome.Algorithm);
		PeerDataReader blob = new(capture.Key!.Blob);
		Assert.Equal(X509V3_ECDSA_SHA2_NISTP256, blob.ReadText());
		Assert.Equal(2u, blob.ReadUInt32());
		Assert.Equal(server.Certificate.RawData, blob.ReadString().ToArray());
		Assert.Equal(_intermediate.Certificate.RawData, blob.ReadString().ToArray());
		Assert.Equal(0u, blob.ReadUInt32());
		Assert.Equal(0, blob.Remaining);
	}

	[Fact]
	[Trait("Case", "TC-X509-003")]
	public async Task CertificateChain_AuthenticatesAUser()
	{
		TestIdentity alice = _intermediate.Issue("alice");
		using SshEcdsaPrivateKey key = new((ECDsa)alice.Key);
		SshX509Signer signer = new(X509V3_ECDSA_SHA2_NISTP256, [alice.Certificate, _intermediate.Certificate], key);
		await using UserKeyHost host = await UserKeyHost.StartAsync(UserOptions(), Token);

		Assert.True(await host.ConnectAsync("alice", Token, new SshPublicKeyAuthenticationMethod(signer)));
	}

	[Fact]
	[Trait("Case", "TC-X509-004")]
	public async Task RsaCertificate_SignsAsRsa2048Sha256()
	{
		TestIdentity server = _intermediate.IssueRsa("server", 3072);
		using SshRsaPrivateKey key = new((RSA)server.Key);
		SshX509Signer signer = new(X509V3_RSA2048_SHA256, [server.Certificate, _intermediate.Certificate], key);
		byte[] data = RandomNumberGenerator.GetBytes(64);

		ReadOnlyMemory<byte> signature = await signer.SignAsync(X509V3_RSA2048_SHA256, data, Token);

		PeerDataReader reader = new(signature);
		Assert.Equal("rsa2048-sha256", reader.ReadText());
		using RSA publicKey = server.Certificate.GetRSAPublicKey()!;
		Assert.True(publicKey.VerifyData(data, reader.ReadString().ToArray(), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
		ISshPublicKeyAlgorithm algorithm = Registered(X509V3_RSA2048_SHA256);
		Assert.True(algorithm.Verify(signer.PublicKey, data, signature.Span));
	}

	[Fact]
	[Trait("Case", "TC-X509-005")]
	public async Task Rsa1024Certificate_IsRefusedBothWays()
	{
		TestIdentity weak = _intermediate.IssueRsa("alice", 1024, ForHost);
		BlobSigner signer = BlobSigner.For(X509V3_RSA2048_SHA256, weak, _intermediate.Certificate);

		await AssertRefusedBothWaysAsync(signer, weak);
	}

	[Fact]
	[Trait("Case", "TC-X509-006")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public async Task Sha1Names_AreNotAccepted_UntilTheyAreAdded()
	{
		using SshEcdsaPrivateKey hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope.AddX509Algorithms(OWNER));
		await using ServiceProvider provider = services.BuildServiceProvider();
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		Task<SshTransport> accepting = SshTransport.AcceptAsync(
			server,
			new SshServerTransportOptions { Registry = provider.GetRequiredService<ISshRegistry>(), HostKeys = [hostKey] },
			Token).AsTask();
		await using ScriptedPeer peer = new(client);
		await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, Token);
		await peer.ReadLineAsync(Token);
		byte[] offered = await peer.ReadPacketAsync(Token);

		// Every list but the host key algorithms is the server's own, so nothing else can fail the negotiation.
		await peer.SendPacketAsync(KeyExchangeInit(offered, X509V3_SSH_RSA, X509V3_SSH_DSS), Token);

		Assert.Equal((uint)SshDisconnectReason.KeyExchangeFailed, await peer.ReadDisconnectAsync(Token));
		await Assert.ThrowsAsync<SshNegotiationException>(() => accepting);
	}

	[Theory]
	[InlineData(X509V3_SSH_RSA, "ssh-rsa")]
	[InlineData(X509V3_SSH_DSS, "ssh-dss")]
	[Trait("Case", "TC-X509-007")]
	public async Task Sha1Name_ConnectsOnceAdded_AndSignsInThePlainFormat(string algorithm, string signatureName)
	{
		using DSA dsa = DSA.Create(1024);
		TestIdentity server = algorithm == X509V3_SSH_RSA ? _intermediate.IssueRsa("server", 2048, ForHost) : _intermediate.IssueDsa("server", dsa);
		// SshRsaPrivateKey signs with SHA-2 only, so a double signs ssh-rsa.
		ISshSigner inner = server.Key is RSA rsa ? new RsaSha1Signer(rsa) : new DsaSigner(dsa);
		SshX509Signer signer = new(algorithm, [server.Certificate, _intermediate.Certificate], inner);
		SshX509HostKeyOptions options = HostOptions();
		options.CheckHostName = algorithm == X509V3_SSH_RSA;
		SshX509HostKeyVerifier verifier = new(options);

		HostKeyOutcome outcome = await HostKeyCheck.RunAsync(
			signer,
			verifier,
			Token,
			HOST,
			scope => scope.AddX509Algorithms(OWNER).AddX509Sha1Algorithms(OWNER));
		ReadOnlyMemory<byte> signature = await signer.SignAsync(algorithm, RandomNumberGenerator.GetBytes(32), Token);

		Assert.Null(outcome.ClientFailure);
		Assert.Equal(algorithm, outcome.Algorithm);
		Assert.Equal(signatureName, new PeerDataReader(signature).ReadText());
	}

	public void Dispose()
	{
		_root.Dispose();
		_timeout.Dispose();
	}

	/// <summary>A KEXINIT for ecdh-sha2-nistp256 that repeats the server's ciphers, MACs and compressions.</summary>
	private static byte[] KeyExchangeInit(byte[] server, params string[] hostKeyAlgorithms)
	{
		PeerDataReader reader = new(server);
		reader.ReadByte();

		for (int index = 0; index < 16; index++)
		{
			reader.ReadByte();
		}

		reader.ReadNameList();
		reader.ReadNameList();
		PeerDataWriter writer = new PeerDataWriter()
			.WriteByte(SshMessageNumbers.KEXINIT)
			.WriteRaw(RandomNumberGenerator.GetBytes(16))
			.WriteNameList("ecdh-sha2-nistp256")
			.WriteNameList(hostKeyAlgorithms);

		for (int list = 0; list < 8; list++)
		{
			writer.WriteNameList(reader.ReadNameList());
		}

		return writer.WriteBoolean(false).WriteUInt32(0).ToArray();
	}

	/// <summary>The host key algorithms a client offers, read by a server that only sends its version.</summary>
	private async Task<string[]> ClientHostKeyOfferAsync(bool added)
	{
		InMemoryCarrierConnector connector = new();
		ServiceCollection services = new();
		ISshClientBuilder builder = services.AddSshClient();
		builder.ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, connector));

		if (added)
		{
			builder.ConfigureAlgorithms(scope => scope.AddX509Algorithms(OWNER));
		}

		await using ServiceProvider provider = services.BuildServiceProvider();
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task<ISshConnection> connecting = provider.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = HOST,
				UserName = "alice",
				HostTrust = new SshHostTrust { Verifier = new Capture(null) },
				Credentials = new SshCredentialSet { Methods = [new SshPasswordAuthenticationMethod(new FixedPasswordProvider(UserKeyHost.PASSWORD))] },
			},
			stop.Token).AsTask();
		await using ScriptedPeer peer = new(await connector.AcceptAsync(Token));
		await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, Token);
		await peer.ReadLineAsync(Token);
		PeerDataReader init = new(await peer.ReadPacketAsync(Token));
		await stop.CancelAsync();
		await ((Task)connecting).ContinueWith(static _ => { }, TaskScheduler.Default);

		Assert.Equal(SshMessageNumbers.KEXINIT, init.ReadByte());

		for (int index = 0; index < 16; index++)
		{
			init.ReadByte();
		}

		init.ReadNameList();

		return init.ReadNameList();
	}

	/// <summary>The <c>server-sig-algs</c> a server tells a client.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	private async Task<string[]> ServerSignatureAlgorithmsAsync(bool added)
	{
		using SshEcdsaPrivateKey hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		ServiceCollection services = new();
		ISshBuilder builder = services.AddSsh();

		if (added)
		{
			builder.ConfigureAlgorithms(scope => scope.AddX509Algorithms(OWNER));
		}

		await using ServiceProvider provider = services.BuildServiceProvider();
		ISshRegistry registry = provider.GetRequiredService<ISshRegistry>();
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		Task<SshTransport> accepting = SshTransport.AcceptAsync(server, new SshServerTransportOptions { Registry = registry, HostKeys = [hostKey] }, Token).AsTask();
		await using SshTransport connected = await SshTransport.ConnectAsync(
			client,
			new SshClientTransportOptions { Registry = registry, HostName = HOST, HostKeyVerifier = new Capture(null) },
			Token);
		await using SshTransport accepted = await accepting;

		// The extension message follows the key exchange; the answer to a service request comes after it.
		Task serving = accepted.AcceptServiceAsync(Token).AsTask();
		await connected.RequestServiceAsync("ssh-userauth", Token);
		await serving;

		return System.Text.Encoding.ASCII.GetString(connected.PeerExtensions["server-sig-algs"].Span).Split(',');
	}

	private SshX509HostKeyOptions HostOptions()
	{
		SshX509HostKeyOptions options = new() { TimeProvider = new FixedDateClock(), RevocationChecker = Checker(new OcspResponder()) };
		options.TrustedRoots.Add(_root.Certificate);

		return options;
	}

	private SshX509UserKeyOptions UserOptions()
	{
		SshX509UserKeyOptions options = new() { TimeProvider = new FixedDateClock(), UserMapper = new CommonNameMapper(), RevocationChecker = Checker(new OcspResponder()) };
		options.TrustedRoots.Add(_root.Certificate);

		return options;
	}

	// Most test certificates name no responder, which the checker refuses unless told otherwise.
	private static SshX509OcspRevocationChecker Checker(OcspResponder responder, TimeSpan? timeout = null) =>
		new(responder, timeout, new FixedDateClock()) { AcceptsCertificatesWithoutResponder = true };

	[Theory]
	[InlineData(2030, true)]
	[InlineData(9999, false)]
	[Trait("Case", "TC-PKACCOUNTS-017")]
	public async Task CertificateWithAnEnd_MarksTheLoginAsTimeLimited(int year, bool marked)
	{
		// RFC 5280 section 4.1.2.5 gives the last second of 9999 to a certificate with no end.
		TestIdentity alice = _intermediate.Issue("alice", new CertificateShape { NotAfter = new DateTimeOffset(year, 12, 31, 23, 59, 59, TimeSpan.Zero) });
		using SshEcdsaPrivateKey key = new((ECDsa)alice.Key);
		SshX509Signer signer = new(X509V3_ECDSA_SHA2_NISTP256, [alice.Certificate, _intermediate.Certificate], key);
		SshPublicKeyAttempt attempt = new()
		{
			UserName = "alice",
			PublicKey = signer.PublicKey,
			Algorithm = X509V3_ECDSA_SHA2_NISTP256,
		};

		SshPublicKeyVerification verification = await new SshX509PublicKeyVerifier(UserOptions()).VerifyAsync(attempt, Token);

		Assert.True(verification.Accepted);
		Assert.Equal(marked, verification.Options.Any(static option => option is { Name: var name, IsCritical: true } && name == SshRestrictionNames.EXPIRES));
	}

	private static ISshPublicKeyAlgorithm Registered(string name)
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope.AddX509Algorithms(OWNER));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.True(provider.GetRequiredService<ISshRegistry>().PublicKeyAlgorithms.TryGet(name, out ISshPublicKeyAlgorithm? algorithm));

		return algorithm!;
	}

	private async Task<HostKeyOutcome> CheckHostKeyAsync(ISshSigner signer, SshX509HostKeyOptions? options = null, RecordingLogger? log = null, string hostName = HOST) =>
		await HostKeyCheck.RunAsync(
			signer,
			new SshX509HostKeyVerifier(options ?? HostOptions(), log is null ? null : new TypedLogger<SshX509HostKeyVerifier>(log)),
			Token,
			hostName);

	private async Task<bool> LogsInAsync(ISshSigner signer, SshX509UserKeyOptions? options = null, string userName = "alice")
	{
		await using UserKeyHost host = await UserKeyHost.StartAsync(options ?? UserOptions(), Token);

		return await host.ConnectAsync(userName, Token, new SshPublicKeyAuthenticationMethod(signer));
	}

	/// <summary>Keeps the offered key and asks the verifier, or trusts every key without one.</summary>
	private sealed class Capture(ISshHostKeyVerifier? verifier) : ISshHostKeyVerifier
	{
		public SshPublicKey? Key { get; private set; }

		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
		{
			Key = context.HostKey;

			return verifier is null
				? ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted })
				: verifier.VerifyAsync(context, cancellationToken);
		}
	}
}
