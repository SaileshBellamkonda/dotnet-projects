// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Authentication;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuthenticationTests : IDisposable
{
	private const string USER = AuthServer.USER;
	private const string PASSWORD = "correct-horse";
	private const string MADE_UP = "made-up@example.com";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly TestKey _key = TestKey.Ecdsa();
	private readonly PasswordStore _passwords = new PasswordStore().With(USER, PASSWORD);
	private readonly MemoryKeyStore _keys = new();

	public AuthenticationTests()
	{
		_timeout.CancelAfter(TimeSpan.FromSeconds(20));
		_keys.With(USER, _key);
	}

	private CancellationToken Token => _timeout.Token;

	public void Dispose()
	{
		_key.Dispose();
		_timeout.Dispose();
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-AUTHPK-022")]
	public async Task OfferedMethods_InEitherOrder_Work(bool passwordFirst)
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);
		Replies.Failure(await peer.AuthenticateAsync(USER, "hostbased", [], Token));

		SshMessage answer = passwordFirst ? await peer.PasswordAsync(USER, PASSWORD, Token) : await peer.PublicKeyAsync(USER, _key, Token);

		Replies.Success(answer);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-023")]
	public async Task NoneRequest_ListsTheMethodsWithoutNone()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		SshAuthenticationFailure failure = Replies.Failure(await peer.AuthenticateAsync(USER, "none", [], Token));

		Assert.Equal(["password", "publickey"], failure.Methods.Order(StringComparer.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-024")]
	public async Task NoneRequest_IsAcceptedOnlyWhereThePolicySaysSo()
	{
		Requirements policy = new(static user => user == "guest"
			? new SshAuthenticationRequirement { AllowsNone = true }
			: new SshAuthenticationRequirement { Sequences = [["publickey"], ["password"]] });
		await using ServerHost host = await StartAsync(builder => builder.Requiring(policy));
		await using ClientPeer guest = await ConnectAsync(host);
		await using ClientPeer alice = await ConnectAsync(host);

		Replies.Success(await guest.AuthenticateAsync("guest", "none", [], Token));
		Replies.Failure(await alice.AuthenticateAsync(USER, "none", [], Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-025")]
	public async Task UnrecognisedMethod_FailsAndCounts()
	{
		await using ServerHost host = await StartAsync(builder => builder.WithLimits(static limits => limits.MaximumAuthenticationAttempts = 2));
		await using ClientPeer kept = await ConnectAsync(host);
		await using ClientPeer counted = await ConnectAsync(host);

		SshAuthenticationFailure failure = Replies.Failure(await kept.AuthenticateAsync(USER, MADE_UP, [], Token));
		Assert.Contains("password", failure.Methods);
		Replies.Success(await kept.PasswordAsync(USER, PASSWORD, Token));

		int answered = await Replies.UntilDisconnectedAsync(3, _ => counted.AuthenticateAsync(USER, MADE_UP, [], Token), SshMessageNumbers.USERAUTH_FAILURE);
		Assert.InRange(answered, 1, 2);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-034")]
	public async Task PipelinedRequests_AreAnsweredInOrder()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		foreach (string password in new[] { "wrong", "wrong-again", PASSWORD })
		{
			await peer.SendRequestAsync(USER, "password", Requests.Password(password), Token);
		}

		Replies.Failure(await peer.ReceiveAsync(Token));
		Replies.Failure(await peer.ReceiveAsync(Token));
		Replies.Success(await peer.ReceiveAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-036")]
	public async Task RequestsAfterSuccess_AreIgnored()
	{
		_passwords.With("bob", PASSWORD);
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);
		Replies.Success(await peer.PasswordAsync(USER, PASSWORD, Token));

		await peer.SendRequestAsync("bob", "password", Requests.Password(PASSWORD), Token);
		await peer.SendRequestAsync(USER, MADE_UP, [], Token);

		await Replies.NothingPendingAsync(peer, Token);
		Assert.Equal(USER, Assert.Single(host.Connections.List()).User?.UserName);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-037")]
	public async Task ChannelOpen_SentWithTheLastRequest_IsServedAfterSuccess()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);

		await peer.SendRequestAsync(USER, "password", Requests.Password(PASSWORD), Token);
		await peer.Transport.SendAsync(SessionOpen(), Token);

		Replies.Success(await peer.ReceiveAsync(Token));
		Assert.Equal(SshMessageNumbers.CHANNEL_OPEN_CONFIRMATION, (await peer.ReceiveAsync(Token)).Number);
	}

	[Theory]
	[InlineData(SshMessageNumbers.CHANNEL_OPEN)]
	[InlineData(SshMessageNumbers.GLOBAL_REQUEST)]
	[Trait("Case", "TC-AUTHPK-038")]
	public async Task ConnectionMessage_BeforeSuccess_Disconnects(byte number)
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer peer = await ConnectAsync(host);
		SshMessage message = number == SshMessageNumbers.CHANNEL_OPEN
			? SessionOpen()
			: new SshMessage(number, new PeerDataWriter().WriteString("tcpip-forward").WriteBoolean(true).WriteString("localhost").WriteUInt32(0).ToArray());

		await peer.Transport.SendAsync(message, Token);

		await Replies.DisconnectedAsync(peer, Token);
		Assert.Empty(host.Commands.Started);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-039")]
	public async Task GoodCredential_RefusedByThePolicy_DoesNotAuthenticate()
	{
		IPEndPoint refused = new(IPAddress.Parse("192.0.2.66"), 50000);
		await using ServerHost host = await AuthServer.StartAsync(
			Token,
			builder => builder.WithKeys(_keys).AddAuthorizationPolicy(ServerHost.OWNER, "refuse", new RefuseLoginFrom(refused)),
			allowAll: true);
		await using ClientPeer peer = await ClientPeer.HandshakeAsync(host.Listener.Connect(refused), Token);

		try
		{
			SshMessage answer = await peer.PublicKeyAsync(USER, _key, Token);
			Assert.NotEqual(SshMessageNumbers.USERAUTH_SUCCESS, answer.Number);
		}
		catch (SshDisconnectedException)
		{
			// Ending the connection refuses the login as well.
		}

		Assert.DoesNotContain(host.Connections.List(), static entry => entry.User is not null);
	}

	[Fact]
	[Trait("Case", "TC-AUTHPK-040")]
	public async Task PasswordRequest_OnATransportWithoutEncryption_IsNotAccepted()
	{
		await using ServerHost host = await StartAsync(builder => builder.ConfigureAlgorithms(UnprotectedCipher.WithoutConfidentiality));
		await using ClientPeer peer = await ClientPeer.HandshakeAsync(
			host.Listener.Connect(),
			Token,
			configure: ssh => ssh.ConfigureAlgorithms(UnprotectedCipher.WithoutConfidentiality));
		Assert.Equal(UnprotectedCipher.NONE, peer.Transport.Algorithms?.CipherClientToServer);

		Replies.Failure(await peer.PasswordAsync(USER, PASSWORD, Token));

		Assert.Empty(_passwords.Attempts);
	}

	// A login over a transport that does not detect a change hands whoever is on the way the session.
	[Theory]
	[InlineData("publickey")]
	[InlineData("hostbased")]
	[Trait("Case", "TC-AUTHPK-040")]
	public async Task SignatureRequest_OnATransportWithoutIntegrity_IsNotAccepted(string method)
	{
		using TestKey key = TestKey.Ecdsa();
		await using ServerHost host = await StartAsync(builder => builder
			.WithKeys(new MemoryKeyStore().With(USER, key))
			.ConfigureAlgorithms(UnprotectedCipher.WithoutIntegrity)
			.UseHostBasedVerifier(ServerHost.OWNER, new HostRules(static _ => true)));
		await using ClientPeer peer = await ClientPeer.HandshakeAsync(
			host.Listener.Connect(),
			Token,
			configure: ssh => ssh.ConfigureAlgorithms(UnprotectedCipher.WithoutIntegrity));

		SshAuthenticationFailure failure = Replies.Failure(method == "publickey"
			? await peer.PublicKeyAsync(USER, key, Token)
			: await peer.AuthenticateAsync(USER, method, Requests.HostBased(peer.SessionId, USER, key, "client.example", USER), Token));

		Assert.DoesNotContain("publickey", failure.Methods);
		Assert.DoesNotContain("hostbased", failure.Methods);
	}

	[Theory]
	[InlineData("none")]
	[InlineData("password")]
	[InlineData("publickey")]
	[Trait("Case", "TC-SRVAUTH-001")]
	public async Task NoVerifier_AdmitsNobody(string method)
	{
		await using ServerHost host = await AuthServer.StartAsync(Token, static _ => { });
		await using ClientPeer peer = await ConnectAsync(host);
		byte[] fields = method switch
		{
			"password" => Requests.Password(PASSWORD),
			"publickey" => Requests.PublicKey(peer.SessionId, USER, _key),
			_ => [],
		};

		Replies.Failure(await peer.AuthenticateAsync(USER, method, fields, Token));
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-002")]
	public async Task VerifierThatRefuses_FailsAndTheAttemptCounts()
	{
		await using ServerHost host = await AuthServer.StartAsync(Token, static builder => builder
			.WithPasswords(new PasswordStore())
			.WithLimits(static limits => limits.MaximumAuthenticationAttempts = 2));
		await using ClientPeer peer = await ConnectAsync(host);

		int answered = await Replies.UntilDisconnectedAsync(3, _ => peer.PasswordAsync(USER, PASSWORD, Token), SshMessageNumbers.USERAUTH_FAILURE);

		Assert.InRange(answered, 1, 2);
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-003")]
	public async Task VerifierThatThrows_FailsWithoutTellingWhy()
	{
		VerifierDouble throwing = new(static _ => throw new InvalidOperationException("secret-detail-marker"));
		await using ServerHost host = await AuthServer.StartAsync(Token, builder => builder.WithPasswords(throwing));
		await using ClientPeer peer = await ConnectAsync(host);

		SshMessage answer = await peer.PasswordAsync(USER, PASSWORD, Token);

		Replies.Failure(answer);
		Assert.DoesNotContain("secret-detail-marker", System.Text.Encoding.UTF8.GetString(answer.Body.Span), StringComparison.Ordinal);
		Replies.Failure(await peer.AuthenticateAsync(USER, "none", [], Token));
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-004")]
	public async Task VerifierThatNeverReturns_IsCancelledAtTheAuthenticationTimeout()
	{
		ManualTimeProvider time = new();
		VerifierDouble hanging = VerifierDouble.Hanging(out Task started, out Task cancelled);
		await using ServerHost host = await AuthServer.StartAsync(Token, builder => builder.WithPasswords(hanging), time);
		await using ClientPeer peer = await ConnectAsync(host);
		await peer.SendRequestAsync(USER, "password", Requests.Password(PASSWORD), Token);
		await started.WaitAsync(Token);

		Task<SshDisconnectedException> ended = Replies.DisconnectedAsync(peer, Token);
		await Waiting.AdvanceUntilAsync(time, ended, TimeSpan.FromMinutes(1), Token);

		await cancelled.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-005")]
	public async Task ClientThatLeaves_CancelsTheVerifierAndLeavesNothing()
	{
		VerifierDouble hanging = VerifierDouble.Hanging(out Task started, out Task cancelled);
		await using ServerHost host = await AuthServer.StartAsync(Token, builder => builder.WithPasswords(hanging));
		await using ClientPeer peer = await ConnectAsync(host);
		await peer.SendRequestAsync(USER, "password", Requests.Password(PASSWORD), Token);
		await started.WaitAsync(Token);

		await peer.Transport.DisconnectAsync(cancellationToken: Token);

		await cancelled.WaitAsync(Token);
		await Waiting.UntilAsync(() => host.Connections.List().Count == 0, Token);
	}

	[Fact]
	[Trait("Case", "TC-STORES-001")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The signer owns the key it is given.")]
	public async Task PublicKeyLogin_UsesTheStoresOfTheConsumerAlone()
	{
		using SshEcdsaPrivateKey userKey = new(System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256));
		MemoryKeyStore authorized = new MemoryKeyStore().With(USER, userKey.PublicKey);
		await using ServerHost host = await AuthServer.StartAsync(Token, builder => builder.WithKeys(authorized));
		MemoryKnownHosts known = new(new SshKnownHost { HostName = "server.example", Port = 22, Kind = SshKnownHostKind.Trusted, Key = host.HostKey });
		SshCredentialSet credentials = new() { Methods = [new SshPublicKeyAuthenticationMethod(userKey)] };

		await using StoreClient client = new(host.Listener, known);
		await using ISshConnection connection = await client.ConnectAsync(USER, credentials, Token);

		Assert.Contains(USER, authorized.Lookups);
		Assert.Contains("server.example", known.Lookups);
		await using StoreClient stranger = new(host.Listener, new MemoryKnownHosts());
		await Assert.ThrowsAnyAsync<SshException>(async () => await stranger.ConnectAsync(USER, credentials, Token));
	}

	private static SshMessage SessionOpen() =>
		new(SshMessageNumbers.CHANNEL_OPEN, new PeerDataWriter().WriteString("session").WriteUInt32(0).WriteUInt32(65536).WriteUInt32(32768).ToArray());

	private Task<ServerHost> StartAsync(Action<ISshServerBuilder>? configure = null) => AuthServer.StartAsync(Token, builder =>
	{
		builder.WithKeys(_keys).WithPasswords(_passwords);
		configure?.Invoke(builder);
	});

	private Task<ClientPeer> ConnectAsync(ServerHost host) => ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);

	private sealed class RefuseLoginFrom(IPEndPoint source) : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(request.Kind == SshAuthorizationKind.Login && source.Equals(request.User.RemoteEndPoint)
				? SshAuthorizationDecision.Deny
				: SshAuthorizationDecision.Abstain);
	}

	private sealed class VerifierDouble(Func<CancellationToken, ValueTask<SshPasswordVerification>> verify) : ISshPasswordVerifier
	{
		/// <summary>A verifier that does not answer until it is cancelled.</summary>
		public static VerifierDouble Hanging(out Task started, out Task cancelled)
		{
			TaskCompletionSource begun = new(TaskCreationOptions.RunContinuationsAsynchronously);
			TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
			started = begun.Task;
			cancelled = ended.Task;

			return new VerifierDouble(async cancellationToken =>
			{
				// Never disposed: the delay is cancelled first and, resuming here, would take this callback away before it ran.
				cancellationToken.Register(ended.SetResult);
				begun.SetResult();
				await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);

				return new SshPasswordVerification();
			});
		}

		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			verify(cancellationToken);

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			verify(cancellationToken);
	}
}
