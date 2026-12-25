// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Algorithms.Experimental.Doubles;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Peers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Algorithms.Experimental;

/// <summary>The CNSA 2.0 profile (draft-becker-cnsa2-ssh-profile-08).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class Cnsa2Tests : IDisposable
{
	private const string NO_PLATFORM = "The platform has no ML-DSA or ML-KEM.";
	private const string AEAD = "AEAD_AES_256_GCM";
	private const string PRIVATE_GCM = "aes256-gcm@openssh.com";
	private const string KEX = "mlkem1024-sha384";
	private const string HOST_KEY = "ssh-mldsa-87";

	private readonly CancellationTokenSource _cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public Cnsa2Tests()
	{
		Assert.SkipUnless(MLDsa.IsSupported && MLKem.IsSupported, NO_PLATFORM);
		_cts.CancelAfter(TimeSpan.FromSeconds(30));
	}

	private CancellationToken Token => _cts.Token;

	public void Dispose() => _cts.Dispose();

	[Fact]
	[Trait("Case", "TC-EXT-020")]
	public void WithoutTheVerb_NothingIsRestricted()
	{
		using ServiceProvider provider = Ends.Provider();
		ISshRegistry registry = Ends.Registry(provider);

		Assert.Contains("ecdh-sha2-nistp256", registry.KeyExchanges.Names);
		Assert.DoesNotContain(KEX, registry.KeyExchanges.Names);
		Assert.Contains("aes128-ctr", registry.Ciphers.Names);
	}

	[Fact]
	[Trait("Case", "TC-EXT-020")]
	public void PlatformWithoutSupport_StopsTheStartAndNamesWhatIsMissing()
	{
		using ServiceProvider provider = Ends.Provider(
			builder => builder.UseCnsa2Profile(Ends.OWNER),
			services => services.AddSingleton<ISshPostQuantumPlatform>(new NoPostQuantum()));

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IStartupValidator>().Validate());

		Assert.Contains("ML-DSA", failure.Message, StringComparison.Ordinal);
		Assert.Contains("ML-KEM", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-EXT-020")]
	public void PlatformRegisteredAfterTheVerb_IsAskedAtStart()
	{
		using ServiceProvider provider = Ends.Provider(builder =>
		{
			builder.UseCnsa2Profile(Ends.OWNER);
			builder.Services.AddSingleton<ISshPostQuantumPlatform>(new NoPostQuantum());
		});

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IStartupValidator>().Validate());

		Assert.Contains("ML-DSA", failure.Message, StringComparison.Ordinal);
		Assert.Contains("ML-KEM", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-EXT-021")]
	public async Task ProfileOnBothSides_NegotiatesTheSet()
	{
		using ServiceProvider provider = Profile(AeadFirst);
		using SshMlDsaPrivateKey hostKey = new(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87));
		ISshRegistry registry = Ends.Registry(provider);

		(SshTransport client, SshTransport server) = await Ends.ConnectAsync(registry, registry, hostKey, Token);
		await using SshTransport first = client;
		await using SshTransport second = server;

		SshNegotiatedAlgorithms chosen = Assert.IsType<SshNegotiatedAlgorithms>(client.Algorithms);
		Assert.Equal((KEX, HOST_KEY, AEAD, AEAD), (chosen.KeyExchange, chosen.HostKey, chosen.CipherClientToServer, chosen.CipherServerToClient));
		Assert.Equal((AEAD, AEAD), (chosen.MacClientToServer, chosen.MacServerToClient));
		Assert.Equal(KEX, registry.KeyExchanges.Names[0]);
		Assert.Equal(HOST_KEY, registry.PublicKeyAlgorithms.Names[0]);
		Assert.Equal(AEAD, registry.Ciphers.Names[0]);
		Assert.True(registry.Ciphers.TryGet(AEAD, out ISshCipherAlgorithm? cipher));
		Assert.Equal(16, cipher.TagLength);
		Task requesting = client.RequestServiceAsync("ssh-userauth", Token).AsTask();
		await server.AcceptServiceAsync(Token);
		await requesting;
	}

	[Fact]
	[Trait("Case", "TC-EXT-022")]
	public async Task OtherSet_IsRefused()
	{
		using ServiceProvider provider = Profile();
		using SshMlDsaPrivateKey hostKey = new(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87));
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		SshServerTransportOptions options = new() { Registry = Ends.Registry(provider), HostKeys = [hostKey] };
		Task<SshTransport> server = SshTransport.AcceptAsync(far, options, Token).AsTask();
		await using ScriptedPeer peer = new(near);
		await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, Token);
		await peer.ReadLineAsync(Token);
		await peer.ReadPacketAsync(Token);

		await peer.SendPacketAsync(KexPeer.KexInit(["mlkem1024nistp384-sha384"], cipher: "aes256-ctr"), Token);

		Assert.Equal((uint)SshDisconnectReason.KeyExchangeFailed, await peer.ReadDisconnectAsync(Token));
		SshDisconnectedException ended = await Assert.ThrowsAnyAsync<SshDisconnectedException>(() => server);
		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, ended.Disconnect?.Reason);
	}

	[Theory]
	[InlineData(AEAD, PRIVATE_GCM)]
	[InlineData(PRIVATE_GCM, AEAD)]
	[Trait("Case", "TC-EXT-023")]
	public async Task EitherOrderOfTheCiphers_Starts(string first, string second)
	{
		using ServiceProvider provider = Profile(algorithms => algorithms.UpdateAlgorithmOrder(
			Ends.OWNER,
			SshAlgorithmCategory.Cipher,
			_ => [first, second]));
		provider.GetRequiredService<IStartupValidator>().Validate();
		using SshMlDsaPrivateKey hostKey = new(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87));
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		SshServerTransportOptions options = new() { Registry = Ends.Registry(provider), HostKeys = [hostKey] };
		Task<SshTransport> server = SshTransport.AcceptAsync(far, options, Token).AsTask();
		await using ScriptedPeer peer = new(near);
		await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, Token);
		await peer.ReadLineAsync(Token);

		SshKeyExchangeInit offer = SshKeyExchangeInit.Parse(await peer.ReadPacketAsync(Token));

		Assert.Equal([first, second], offer.EncryptionServerToClient);
		Assert.Equal(["none"], offer.CompressionClientToServer);
		Assert.Equal(["none"], offer.CompressionServerToClient);
		await peer.DisposeAsync();
		await IgnoreFailureAsync(server);
	}

	[Fact]
	[Trait("Case", "TC-EXT-024")]
	public async Task TwoExchanges_ShareNoKeyValue()
	{
		using ServiceProvider provider = Profile();
		using SshMlDsaPrivateKey hostKey = new(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87));
		ISshRegistry registry = Ends.Registry(provider);
		List<byte[]> values = [];

		for (int i = 0; i < 2; i++)
		{
			TappedCarrier? clientSide = null;
			TappedCarrier? serverSide = null;
			(SshTransport client, SshTransport server) = await Ends.ConnectAsync(
				registry,
				registry,
				hostKey,
				Token,
				near => clientSide = new TappedCarrier(near),
				far => serverSide = new TappedCarrier(far));
			await using SshTransport first = client;
			await using SshTransport second = server;
			values.Add(FieldOf(serverSide!.CopySeen(), KexPeer.INIT, skip: 0));
			values.Add(FieldOf(clientSide!.CopySeen(), KexPeer.REPLY, skip: 1));
		}

		Assert.Equal((1568, 1568), (values[0].Length, values[1].Length));
		Assert.NotEqual(values[0], values[2]);
		Assert.NotEqual(values[1], values[3]);
	}

	[Fact]
	[Trait("Case", "TC-EXT-024")]
	public async Task UnknownHost_IsRefusedWhateverThePolicySays()
	{
		using SshMlDsaPrivateKey hostKey = new(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87));
		InMemoryCarrierConnector connector = new();
		await using LibraryServer server = await LibraryServer.StartAsync(
			connector,
			hostKey,
			builder =>
			{
				builder.UseCnsa2Profile(Ends.OWNER);
				builder.UsePasswordVerifier(Ends.OWNER, new OnePassword());
			},
			Token);
		await using LibraryClient client = new(connector, builder =>
		{
			builder.UseCnsa2Profile(Ends.OWNER);
			builder.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(Ends.OWNER, new FixedHosts(hostKey.PublicKey)));
			builder.UseUnknownHostKeyPolicy(Ends.OWNER, new AcceptingUnknownKeys());
		});

		await using ISshConnection known = await client.ConnectByConfigurationAsync(Wire.HOST, [Password()], Token);

		await Assert.ThrowsAsync<SshHostKeyException>(() => client.ConnectByConfigurationAsync("other.example", [Password()], Token));
	}

	[Fact]
	[Trait("Case", "TC-EXT-025")]
	public async Task Client_SendsOnlyMlDsaAndPassword()
	{
		using SshMlDsaPrivateKey mlDsa = new(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87));
		using SshEcdsaPrivateKey ecdsa = TestKeys.Ecdsa384();
		using ServiceProvider provider = Profile();
		InMemoryCarrierConnector connector = new();
		await using LibraryClient client = new(connector, builder => builder.UseCnsa2Profile(Ends.OWNER));
		ConcurrentQueue<string> sent = new();
		Task<ISshConnection> connecting = client.ConnectAsync(
			[
				new SshHostBasedAuthenticationMethod(ecdsa, "client.example", Ends.USER),
				new SshKeyboardInteractiveAuthenticationMethod(new SilentPrompts()),
				new SshPublicKeyAuthenticationMethod(ecdsa, mlDsa),
				Password(),
			],
			Token);
		InMemoryCarrier carrier = await connector.AcceptAsync(Token);
		SshServerTransportOptions options = new() { Registry = Ends.Registry(provider), HostKeys = [mlDsa] };
		await using SshTransport server = await SshTransport.AcceptAsync(carrier, options, Token);
		await server.AcceptServiceAsync(Token);
		Task refusing = RefuseEverythingAsync(server, sent);

		await Assert.ThrowsAsync<SshAuthenticationException>(() => connecting);
		await IgnoreFailureAsync(refusing);

		Assert.Equal([$"publickey {HOST_KEY}", "password"], sent.Distinct());
	}

	[Fact]
	[Trait("Case", "TC-EXT-026")]
	public async Task SignatureList_NamesMlDsa_AndARekeyKeepsTheCiphers()
	{
		using ServiceProvider client = Profile(AeadFirst);
		using ServiceProvider server = Profile(algorithms => algorithms.UpdateAlgorithmOrder(
			Ends.OWNER,
			SshAlgorithmCategory.Cipher,
			_ => [PRIVATE_GCM, AEAD]));
		using SshMlDsaPrivateKey hostKey = new(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87));
		(SshTransport near, SshTransport far) = await Ends.ConnectAsync(Ends.Registry(client), Ends.Registry(server), hostKey, Token);
		Task requesting = near.RequestServiceAsync("ssh-userauth", Token).AsTask();
		await far.AcceptServiceAsync(Token);
		await requesting;
		await using SshConnection asking = SshConnection.Start(near, new SshConnectionOptions { UserName = Ends.USER });
		await using SshConnection answering = SshConnection.Start(far, new SshConnectionOptions { UserName = Ends.USER });
		string listed = System.Text.Encoding.ASCII.GetString(near.PeerExtensions["server-sig-algs"].Span);
		SshNegotiatedAlgorithms before = asking.Algorithms;

		await answering.RequestKeyExchangeAsync(Token);
		await asking.SendGlobalRequestAsync(new SshRequest("ping@example.com", default, WantReply: true), Token);

		Assert.Contains(HOST_KEY, listed.Split(','));
		Assert.Equal((AEAD, AEAD), (asking.Algorithms.CipherClientToServer, asking.Algorithms.CipherServerToClient));
		Assert.Equal(before.CipherClientToServer, answering.Algorithms.CipherClientToServer);
	}

	private static void AeadFirst(ISshAlgorithmsBuilder algorithms) => algorithms.UpdateAlgorithmOrder(
		Ends.OWNER,
		SshAlgorithmCategory.Cipher,
		_ => [AEAD, PRIVATE_GCM]);

	private static ServiceProvider Profile(Action<ISshAlgorithmsBuilder>? algorithms = null) => Ends.Provider(builder =>
	{
		builder.UseCnsa2Profile(Ends.OWNER);

		if (algorithms is not null)
		{
			builder.ConfigureAlgorithms(algorithms);
		}
	});

	private static SshPasswordAuthenticationMethod Password() => new(new FixedPassword());

	/// <summary>Reads the string field of the first packet with the number in cleartext packets after the identification.</summary>
	private static byte[] FieldOf(byte[] seen, byte number, int skip)
	{
		int offset = Array.IndexOf(seen, (byte)'\n') + 1;

		while (true)
		{
			int length = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(seen.AsSpan(offset));
			byte[] payload = seen[(offset + 5)..(offset + 4 + length - seen[offset + 4])];
			offset += 4 + length;

			if (payload[0] == number)
			{
				PeerDataReader reader = new(payload.AsMemory(1));

				for (int i = 0; i < skip; i++)
				{
					reader.ReadString();
				}

				return reader.ReadString().ToArray();
			}
		}
	}

	private async Task RefuseEverythingAsync(SshTransport server, ConcurrentQueue<string> sent)
	{
		while (true)
		{
			SshAuthenticationRequest request = SshAuthenticationMessages.ParseRequest(await server.ReceiveAsync(Token).ConfigureAwait(false));
			string method = request.MethodName;

			if (method == "publickey")
			{
				PeerDataReader fields = new(request.MethodFields);
				fields.ReadBoolean();
				method = $"publickey {fields.ReadText()}";
			}

			sent.Enqueue(method);
			await server.SendAsync(
				SshAuthenticationMessages.Failure(["hostbased", "keyboard-interactive", "publickey", "password"], partialSuccess: false),
				Token).ConfigureAwait(false);
		}
	}

	private sealed class FixedPassword : ISshPasswordProvider
	{
		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>("correct-horse".ToCharArray());

		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(null);
	}

	private sealed class OnePassword : ISshPasswordVerifier
	{
		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Accepted });

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
	}

	private sealed class SilentPrompts : ISshPromptHandler
	{
		public ValueTask<IReadOnlyList<char[]>?> AnswerAsync(SshPromptRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<IReadOnlyList<char[]>?>([]);
	}

	private static async Task IgnoreFailureAsync(Task task) => await task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
}
