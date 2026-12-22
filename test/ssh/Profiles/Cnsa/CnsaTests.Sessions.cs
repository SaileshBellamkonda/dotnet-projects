// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Profiles.Cnsa.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Profiles.Cnsa;

public sealed partial class CnsaTests
{
	private const byte USERAUTH_PK_OK = 60;

	[Theory]
	[InlineData("ecdsa-sha2-nistp256", 256, false)]
	[InlineData("ecdsa-sha2-nistp384", 384, true)]
	[InlineData("ecdsa-sha2-nistp521", 521, false)]
	[InlineData("rsa-sha2-512", 2048, false)]
	[InlineData("rsa-sha2-512", 3072, true)]
	[InlineData("rsa-sha2-256", 3072, false)]
	[Trait("Case", "TC-CNSA-002")]
	[Trait("Category", "Pending")]
	public async Task Server_TakesUserKeysOfTheProfileOnly(string algorithm, int bits, bool accepted)
	{
		ArgumentNullException.ThrowIfNull(algorithm);
		byte[] blob = PublicKeyBlob(algorithm, bits);
		await using CnsaServer server = await CnsaServer.StartAsync(Token);
		byte[] query = new PeerDataWriter().WriteBoolean(false).WriteString(algorithm).WriteString(blob).ToArray();

		SshMessage answer = await server.RequestAsync("publickey", query, Token);

		Assert.Equal(accepted ? USERAUTH_PK_OK : SshMessageNumbers.USERAUTH_FAILURE, answer.Number);
	}

	// The same accepting policy is used with and without the profile. With the profile it must not even be asked, and
	// the row with a known key shows that the refusal is about first use and not about anything else in the exchange.
	[Theory]
	[InlineData(false, SshHostKeyDecision.Unknown, true, 1)]
	[InlineData(true, SshHostKeyDecision.Unknown, false, 0)]
	[InlineData(true, SshHostKeyDecision.Trusted, true, 0)]
	[Trait("Case", "TC-CNSA-002")]
	[Trait("Category", "Pending")]
	public async Task HostKey_IsNotTrustedOnFirstUse(bool profile, SshHostKeyDecision known, bool connects, int asked)
	{
		using ServiceProvider serverSide = CnsaHost.Create(profile: false);
		await using PasswordServer server = new();
		InMemoryCarrierConnector connector = new();
		await using ServiceProvider clients = Client(connector, profile);
		AcceptingPolicy policy = new();
		SshHostTrust trust = new() { Verifier = new AnsweringVerifier(known), UnknownKeys = policy };
		Task<ISshConnection> connecting = clients.GetRequiredService<ISshClient>()
			.ConnectAsync(Identity(trust, new SshPasswordAuthenticationMethod(new Credentials())), Token)
			.AsTask();
		Task serving = server.ServeAsync(await connector.AcceptAsync(Token), CnsaHost.Registry(serverSide), Token);

		if (connects)
		{
			await using ISshConnection connection = await connecting;
			await serving;
		}
		else
		{
			await Assert.ThrowsAsync<SshHostKeyException>(() => connecting);
			Assert.Empty(server.Methods);
		}

		Assert.Equal(asked, policy.Asked);
	}

	[Theory]
	[InlineData("aes256-ctr")]
	[InlineData(CnsaHost.PRIVATE_GCM)]
	[Trait("Case", "TC-CNSA-004")]
	public async Task Rekey_ToAnotherCipher_FailsTheNegotiation(string other)
	{
		using ServiceProvider server = CnsaHost.Create(optIn: true);
		using ServiceProvider client = CnsaHost.Create(optIn: true, profile: false);
		using SshEcdsaPrivateKey hostKey = CnsaHost.HostKey();
		(SshTransport near, SshTransport far) = await CnsaHost.ConnectAsync(CnsaHost.Registry(client), CnsaHost.Registry(server), hostKey, Token);

		await using (near)
		await using (far)
		{
			Assert.Equal(CnsaHost.AEAD, far.Algorithms!.CipherClientToServer);

			// The peer's next KEXINIT offers the other cipher only.
			KeepOnly(CnsaHost.Registry(client).Ciphers, other);
			Task<SshMessage> serverReads = far.ReceiveAsync(Token).AsTask();
			Task<SshMessage> clientReads = near.ReceiveAsync(Token).AsTask();
			Task rekey = near.RequestKeyExchangeAsync(Token).AsTask();

			// A connection that ends while it runs gives its reader the cause one step down.
			SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(() => serverReads);

			Assert.Equal(SshAlgorithmCategory.Cipher, Assert.IsType<SshNegotiationException>(ended.InnerException).Category);
			Assert.Equal(SshDisconnectReason.KeyExchangeFailed, ended.Disconnect?.Reason);
			Assert.Equal(CnsaHost.AEAD, far.Algorithms.CipherClientToServer);
			await Task.WhenAll(rekey, clientReads).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
		}
	}

	[Fact]
	[Trait("Case", "TC-CNSA-004")]
	public async Task EphemeralKey_IsNewForEveryExchange()
	{
		// That the key is disposed cannot be seen from outside.
		using ServiceProvider provider = CnsaHost.Create();

		byte[] first = await ServerEphemeralAsync(CnsaHost.Registry(provider));
		byte[] second = await ServerEphemeralAsync(CnsaHost.Registry(provider));

		Assert.Equal(97, first.Length);
		Assert.NotEqual(first, second);
	}

	[Fact]
	[Trait("Case", "TC-CNSA-005")]
	[Trait("Category", "Pending")]
	public async Task Client_UsesPublicKeyAndPasswordOnly()
	{
		using ServiceProvider serverSide = CnsaHost.Create(profile: false);
		await using PasswordServer server = new();
		InMemoryCarrierConnector connector = new();
		await using ServiceProvider clients = Client(connector, profile: true);
		using SshEcdsaPrivateKey hostBased = CnsaHost.HostKey();
		using SshEcdsaPrivateKey user = CnsaHost.HostKey();
		Credentials credentials = new();
		SshConnectionIdentity identity = Identity(
			new SshHostTrust { Verifier = new CnsaHost.TrustingVerifier() },
			new SshKeyboardInteractiveAuthenticationMethod(credentials),
			new SshHostBasedAuthenticationMethod(hostBased, "client.example.test", "alice"),
			new SshPublicKeyAuthenticationMethod(user),
			new SshPasswordAuthenticationMethod(credentials));
		Task<ISshConnection> connecting = clients.GetRequiredService<ISshClient>().ConnectAsync(identity, Token).AsTask();
		Task serving = server.ServeAsync(await connector.AcceptAsync(Token), CnsaHost.Registry(serverSide), Token);

		await using ISshConnection connection = await connecting;
		await serving;

		Assert.Equal(["password", "publickey"], server.Methods.Distinct().Order(StringComparer.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-CNSA-005")]
	[Trait("Category", "Pending")]
	public async Task Server_OffersPublicKeyAndPasswordOnly()
	{
		await using CnsaServer server = await CnsaServer.StartAsync(Token);
		byte[] interactive = new PeerDataWriter().WriteString(string.Empty).WriteString(string.Empty).ToArray();

		SshMessage listed = await server.RequestAsync("none", ReadOnlyMemory<byte>.Empty, Token);
		SshMessage refused = await server.RequestAsync("keyboard-interactive", interactive, Token);

		Assert.Equal(["password", "publickey"], SshAuthenticationMessages.ParseFailure(listed).Methods.Order(StringComparer.Ordinal));
		Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, refused.Number);
	}

	private static ServiceProvider Client(InMemoryCarrierConnector connector, bool profile)
	{
		ServiceCollection services = new();
		ISshClientBuilder builder = services.AddSshClient();

		if (profile)
		{
			builder.UseCnsaProfile(CnsaHost.OWNER);
		}

		builder.ConfigureTransport(transport => transport.UseCarrierConnector(CnsaHost.OWNER, connector));

		return services.BuildServiceProvider();
	}

	private static SshConnectionIdentity Identity(SshHostTrust trust, params IReadOnlyList<ISshClientAuthenticationMethod> methods) => new()
	{
		HostName = "server.example.test",
		UserName = "alice",
		HostTrust = trust,
		Credentials = new SshCredentialSet { Methods = methods },
	};

	private static byte[] PublicKeyBlob(string algorithm, int bits)
	{
		if (algorithm.StartsWith("rsa-", StringComparison.Ordinal))
		{
			using RSA rsa = RSA.Create(bits);
			RSAParameters values = rsa.ExportParameters(includePrivateParameters: false);

			return new PeerDataWriter()
				.WriteString("ssh-rsa")
				.WriteMpint(new BigInteger(values.Exponent!, isUnsigned: true, isBigEndian: true))
				.WriteMpint(new BigInteger(values.Modulus!, isUnsigned: true, isBigEndian: true))
				.ToArray();
		}

		using ECDsa ecdsa = ECDsa.Create(bits switch { 256 => ECCurve.NamedCurves.nistP256, 384 => ECCurve.NamedCurves.nistP384, _ => ECCurve.NamedCurves.nistP521 });
		ECPoint point = ecdsa.ExportParameters(includePrivateParameters: false).Q;

		return new PeerDataWriter()
			.WriteString(algorithm)
			.WriteString($"nistp{bits}")
			.WriteString([4, .. point.X!, .. point.Y!])
			.ToArray();
	}

	/// <summary>Runs the first exchange by hand and returns the server's ephemeral public value.</summary>
	private async Task<byte[]> ServerEphemeralAsync(ISshRegistry registry)
	{
		const byte KEX_ECDH_INIT = 30;
		const byte KEX_ECDH_REPLY = 31;
		using ECDiffieHellman ours = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP384);
		ECPoint point = ours.ExportParameters(includePrivateParameters: false).Q;
		await using OfferPeer server = await OfferPeer.StartAsync(registry, Token);
		await server.Peer.SendPacketAsync(CnsaHost.KexInit(["ecdh-sha2-nistp384"], [CnsaHost.AEAD], [CnsaHost.AEAD]), Token);

		await server.Peer.SendPacketAsync(new PeerDataWriter().WriteByte(KEX_ECDH_INIT).WriteString([4, .. point.X!, .. point.Y!]).ToArray(), Token);
		PeerDataReader reply = new(await server.Peer.ReadPacketAsync(Token));

		Assert.Equal(KEX_ECDH_REPLY, reply.ReadByte());
		reply.ReadString();

		return reply.ReadString().ToArray();
	}

	private sealed class AnsweringVerifier(SshHostKeyDecision decision) : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = decision });
	}

	private sealed class AcceptingPolicy : ISshUnknownHostKeyPolicy
	{
		public int Asked { get; private set; }

		public ValueTask<bool> AcceptAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
		{
			Asked++;

			return ValueTask.FromResult(true);
		}
	}
}
