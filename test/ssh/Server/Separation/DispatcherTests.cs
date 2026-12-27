// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Negotiation;
using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Separation.Dispatch;
using GoldBull.Ssh.Server.Separation.Protocol;
using GoldBull.Ssh.TestKit.Time;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>
/// The monitor runs the key exchange and the authentication for a network process that may say anything: every proof is
/// checked against the exchange the monitor ran, and what is out of order ends the connection.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 sections 5, 7 and 8; RFC 4256 section 3.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DispatcherTests : IAsyncDisposable
{
	private const string USER = ClientPeer.USER;
	private const string PASSWORD = "correct horse";
	private const string EXCHANGE = "plain@goldbull.test";
	private const string WAITING = "wait@goldbull.test";
	private const string MANY = "many";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly ServiceProvider _provider;
	private readonly ISshRegistry _registry;
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly TestKey _key = TestKey.Ecdsa();
	private readonly SshInProcessAuthority _authority;
	private readonly ManualTimeProvider _time = new();
	private readonly InMemoryCarrier _network;
	private readonly InMemoryCarrier _monitor;
	private readonly SshMonitorDispatcher _dispatcher;
	private readonly Task _serving;
	private uint _correlation;
	private int _killed;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public DispatcherTests()
	{
		_timeout.CancelAfter(TimeSpan.FromSeconds(30));
		ServiceCollection services = new();
		services.AddSsh();
		_provider = services.BuildServiceProvider();
		_registry = _provider.GetRequiredService<ISshRegistry>();
		_registry.KeyExchanges.Add(new PlainExchange(_registry.KeyExchanges[0].Hash));
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		PasswordStore passwords = new PasswordStore().With(USER, PASSWORD);
		MemoryKeyStore keys = new MemoryKeyStore().With(USER, _key);
		_authority = new SshInProcessAuthority(
			new SshServerAuthentication(new SshServerAuthenticationSettings
			{
				Methods =
				[
					new SshServerPublicKeyMethod(_registry, new SshAuthorizedKeyVerifier(keys, TimeProvider.System)),
					new SshServerPasswordMethod(passwords, policy: null),
					new SshServerInteractiveMethod(new Prompter(AskAsync), TimeSpan.Zero, TimeProvider.System),
					new SshServerHostBasedMethod(_registry, new HostRules(static _ => true)),
					new WaitingMethod(),
				],
			}),
			new SshServerTransportOptions { Registry = _registry, HostKeys = [_hostKey] },
			reportedRemoteEndPoint: null,
			audit: null);
		(_network, _monitor) = InMemoryCarrier.CreatePair();
		SshMonitorStateMachine states = new(TimeProvider.System);
		SshMonitorGate gate = new(states, audit: null, guard: null, remoteEndPoint: null, () => Interlocked.Increment(ref _killed));
		_dispatcher = new SshMonitorDispatcher(_monitor.Stream, states, gate, _authority, "SSH-2.0-server"u8.ToArray(), TimeSpan.FromSeconds(30), _time);
		_serving = ServeAsync(gate);
	}

	private CancellationToken Token => _timeout.Token;

	public async ValueTask DisposeAsync()
	{
		await _network.DisposeAsync();
		await _serving.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		await _monitor.DisposeAsync();
		_dispatcher.Dispose();
		_authority.Dispose();
		await _provider.DisposeAsync();
		_hostKey.Dispose();
		_key.Dispose();
		_timeout.Dispose();
	}

	[Theory]
	[Trait("Case", "TC-SEPARATION-018")]
	[InlineData(SshMonitorMessageType.KexSend, false)]
	[InlineData(SshMonitorMessageType.AuthContinue, false)]
	[InlineData(SshMonitorMessageType.Done, true)]
	[InlineData(SshMonitorMessageType.KexDone, true)]
	[InlineData(SshMonitorMessageType.AuthResult, true)]
	[InlineData(SshMonitorMessageType.Refused, true)]
	public void Reply_SaysWhetherItIsTheLast(object reply, bool last) =>
		Assert.Equal(last, SshMonitorReplies.IsLast((SshMonitorMessageType)reply));

	// The control of the cases below: a proof for the exchange of this monitor logs in, and only then is a host key proven.
	[Fact]
	[Trait("Case", "TC-SEPARATION-019")]
	public async Task PublicKey_ForThisExchange_LogsIn()
	{
		byte[] session = await ExchangeKeysAsync();
		await BeginAsync();

		SshMonitorAuthResult result = await AskAsync<SshMonitorAuthResult>(Signed(session));
		SshMonitorHostKeyProofReply proof = await AskAsync<SshMonitorHostKeyProofReply>(
			new SshMonitorHostKeyProof { Keys = [_hostKey.PublicKey.Blob.ToArray()] });

		Assert.Equal(SshMonitorAuthOutcome.Success, result.Outcome);
		Assert.Equal(USER, result.UserName);
		Assert.Equal(SshAuthorityState.LoggedIn, _authority.State);
		Assert.Single(proof.Proofs);
		Assert.Equal(0, Volatile.Read(ref _killed));
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-020")]
	public async Task PublicKey_SignedForAnotherSession_IsRefused()
	{
		_ = await ExchangeKeysAsync();
		await BeginAsync();

		SshMonitorAuthResult result = await AskAsync<SshMonitorAuthResult>(Signed(RandomNumberGenerator.GetBytes(32)));

		Assert.Equal(SshMonitorAuthOutcome.Failure, result.Outcome);
		Assert.Equal(SshAuthorityState.BeforeLogin, _authority.State);
	}

	// A query proves nothing, so what only a logged in process may ask ends the connection.
	[Fact]
	[Trait("Case", "TC-SEPARATION-021")]
	public async Task RequestAfterLogin_WithoutProof_EndsTheConnection()
	{
		_ = await ExchangeKeysAsync();
		await BeginAsync();

		SshMonitorAuthResult result = await AskAsync<SshMonitorAuthResult>(
			new SshMonitorAuthKeyQuery { Algorithm = _key.Algorithm, KeyBlob = _key.Blob });
		await SendAsync(new SshMonitorOpenSession());

		Assert.Equal(SshMonitorAuthOutcome.KeyAccepted, result.Outcome);
		await AssertEndedAsync();
		Assert.Equal(1, Volatile.Read(ref _killed));
	}

	[Theory]
	[Trait("Case", "TC-SEPARATION-022")]
	[InlineData(SshMonitorMessageType.AuthBegin)]
	[InlineData(SshMonitorMessageType.OpenSession)]
	[InlineData(SshMonitorMessageType.KexMessage)]
	[InlineData(SshMonitorMessageType.KexStart)]
	public async Task RequestBeforeTheExchange_EndsTheConnection(object type)
	{
		_ = await SshServerHandshake.OfferAsync(_network.Stream, [], Token);
		await SendAsync((SshMonitorMessageType)type switch
		{
			SshMonitorMessageType.AuthBegin => new SshMonitorAuthBegin { UserName = USER, ServiceName = Requests.SERVICE },
			SshMonitorMessageType.OpenSession => new SshMonitorOpenSession(),
			SshMonitorMessageType.KexMessage => new SshMonitorKexMessage { Payload = [30] },
			_ => new SshMonitorKexStart { ClientIdentification = [1], ClientInit = [20] },
		});

		await AssertEndedAsync();
		Assert.Equal(1, Volatile.Read(ref _killed));
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-023")]
	public async Task PasswordAndPrompts_AreAnsweredInTurn()
	{
		_ = await ExchangeKeysAsync();
		await BeginAsync();

		SshMonitorAuthResult wrong = await AskAsync<SshMonitorAuthResult>(new SshMonitorAuthPassword { Password = "wrong"u8.ToArray() });
		SshMonitorAuthPrompt prompt = await AskAsync<SshMonitorAuthPrompt>(new SshMonitorAuthInteractive());
		SshMonitorAuthResult answered = await AskAsync<SshMonitorAuthResult>(
			new SshMonitorAuthInteractiveAnswer { Answers = ["123456"u8.ToArray()] });

		Assert.Equal(SshMonitorAuthOutcome.Failure, wrong.Outcome);
		Assert.Single(prompt.Prompts);
		Assert.Equal(SshMonitorAuthOutcome.Success, answered.Outcome);
	}

	// A network process that asks for a subsystem the monitor never allowed gets nothing.
	[Fact]
	[Trait("Case", "TC-PKACCOUNTS-012")]
	public async Task SubsystemRequest_WithoutAnAllowedSubsystem_IsRefused()
	{
		_ = await ExchangeKeysAsync();
		await BeginAsync();
		_ = await AskAsync<SshMonitorAuthResult>(
			new SshMonitorAuthPassword { Password = System.Text.Encoding.UTF8.GetBytes(PASSWORD) });

		SshMonitorRefused refused = await AskAsync<SshMonitorRefused>(new SshMonitorService { Subsystem = "publickey", Operation = [1] });

		Assert.Equal(SshMonitorRefusal.Denied, refused.Reason);
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-023")]
	public async Task Password_Right_LogsIn()
	{
		_ = await ExchangeKeysAsync();
		await BeginAsync();

		SshMonitorAuthResult result = await AskAsync<SshMonitorAuthResult>(
			new SshMonitorAuthPassword { Password = System.Text.Encoding.UTF8.GetBytes(PASSWORD) });

		Assert.Equal(SshMonitorAuthOutcome.Success, result.Outcome);
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-023")]
	public async Task HostBased_SignedForAnotherSession_IsRefused()
	{
		_ = await ExchangeKeysAsync();
		await BeginAsync();
		byte[] data = Requests.HostBasedData(RandomNumberGenerator.GetBytes(32), USER, Requests.SERVICE, _key, "client.example", USER);

		SshMonitorAuthResult result = await AskAsync<SshMonitorAuthResult>(new SshMonitorAuthHostBased
		{
			Algorithm = _key.Algorithm,
			KeyBlob = _key.Blob,
			ClientHost = "client.example",
			ClientUser = USER,
			Signature = _key.Sign(data),
		});

		Assert.Equal(SshMonitorAuthOutcome.Failure, result.Outcome);
		Assert.Equal(SshAuthorityState.BeforeLogin, _authority.State);
	}

	// The control of the next case: a method that waits is answered with Done, and its next message logs in.
	[Fact]
	[Trait("Case", "TC-SEPARATION-024")]
	public async Task ContinuationOfAMethod_ReachesIt()
	{
		_ = await ExchangeKeysAsync();
		await BeginAsync();

		_ = await AskAsync<SshMonitorDone>(new SshMonitorAuthCustom { Method = WAITING });
		SshMonitorAuthResult result = await AskAsync<SshMonitorAuthResult>(new SshMonitorAuthCustom { Method = WAITING, Number = 61 });

		Assert.Equal(SshMonitorAuthOutcome.Success, result.Outcome);
	}

	// A message with the number of a request would name another user than the one the monitor keeps.
	[Fact]
	[Trait("Case", "TC-SEPARATION-024")]
	public async Task ContinuationThatIsARequest_EndsTheConnection()
	{
		_ = await ExchangeKeysAsync();
		await BeginAsync();
		_ = await AskAsync<SshMonitorDone>(new SshMonitorAuthCustom { Method = WAITING });

		await SendAsync(new SshMonitorAuthCustom { Method = WAITING, Number = SshMessageNumbers.USERAUTH_REQUEST });

		await AssertEndedAsync();
		Assert.Equal(1, Volatile.Read(ref _killed));
		Assert.Equal(SshAuthorityState.Closing, _authority.State);
		Assert.Null(_authority.User);
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-025")]
	public async Task ExchangeMessage_SentTwice_EndsTheConnection()
	{
		await StartExchangeAsync();

		await SendAsync(new SshMonitorKexMessage { Payload = [30] });
		await SendAsync(new SshMonitorKexMessage { Payload = [30] });

		await _serving.WaitAsync(Token);
		await _monitor.DisposeAsync();

		// What the exchange may have answered to the first of the two.
		while (await ReadAsync() is not null)
		{
		}

		Assert.Equal(1, Volatile.Read(ref _killed));
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-026")]
	public async Task FirstExchange_ThatTakesTooLong_Disconnects()
	{
		_ = await SshServerHandshake.OfferAsync(_network.Stream, [], Token);
		_ = await AskAsync<SshMonitorKexInitReply>(new SshMonitorKexInit());

		_time.Advance(TimeSpan.FromSeconds(31));

		_ = Assert.IsType<SshMonitorDisconnect>(await ReadAsync());
		await _serving.WaitAsync(Token);
		Assert.Equal(0, Volatile.Read(ref _killed));
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-026")]
	public async Task HandshakeLimit_EndsWithTheFirstExchange()
	{
		_ = await ExchangeKeysAsync();

		_time.Advance(TimeSpan.FromSeconds(31));

		await BeginAsync();
	}

	// A request that was on its way when the monitor gave the connection up is no violation of the client.
	[Fact]
	[Trait("Case", "TC-SEPARATION-027")]
	public async Task RequestAfterTheMonitorClosed_IsDropped()
	{
		SshMonitorStateMachine states = new(TimeProvider.System);
		int killed = 0;
		SshMonitorGate gate = new(states, audit: null, guard: null, remoteEndPoint: null, () => killed++);
		ArrayBufferWriter<byte> frame = new();
		SshMonitorCodec.Write(new SshMonitorKexInit(), frame);
		using MemoryStream channel = new(frame.WrittenSpan.ToArray());

		states.Abandon();

		Assert.Null(await gate.ReceiveAsync(channel, Token));
		Assert.Equal(channel.Length, channel.Position);
		Assert.Equal(0, killed);
	}

	// An empty new password is still a change, which is refused, and no plain login with the old one.
	[Fact]
	[Trait("Case", "TC-SEPARATION-028")]
	public async Task PasswordChange_ToAnEmptyPassword_LogsNobodyIn()
	{
		_ = await ExchangeKeysAsync();
		await BeginAsync();

		SshMonitorAuthResult result = await AskAsync<SshMonitorAuthResult>(
			new SshMonitorAuthPassword { Password = System.Text.Encoding.UTF8.GetBytes(PASSWORD), Change = true });

		Assert.Equal(SshMonitorAuthOutcome.PasswordChangeRequired, result.Outcome);
		Assert.Equal(SshAuthorityState.BeforeLogin, _authority.State);
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-029")]
	public async Task LargeRoundOfPrompts_PassesAsInOneProcess()
	{
		_ = await ExchangeKeysAsync();
		await BeginAsync();

		SshMonitorAuthPrompt prompt = await AskAsync<SshMonitorAuthPrompt>(new SshMonitorAuthInteractive { Submethods = MANY });
		SshMonitorAuthResult result = await AskAsync<SshMonitorAuthResult>(
			new SshMonitorAuthInteractiveAnswer { Answers = [.. Enumerable.Repeat("a"u8.ToArray(), prompt.Prompts.Length)] });

		Assert.Equal(20, prompt.Prompts.Length);
		Assert.Equal(2000, prompt.Prompts[0].Text.Length);
		Assert.Equal(SshMonitorAuthOutcome.Success, result.Outcome);
	}

	// One question for a code, or many long ones when the client names them.
	private static async ValueTask<bool> AskAsync(ISshInteractiveConversation conversation, CancellationToken cancellationToken)
	{
		bool many = conversation.Submethods == MANY;
		string[] prompts = many ? [.. Enumerable.Repeat(new string('p', 2000), 20)] : ["Code: "];
		IReadOnlyList<char[]> answers = await Prompter.AskAsync(conversation, cancellationToken, prompts);

		return many || new string(answers[0]) == "123456";
	}

	private async Task ServeAsync(SshMonitorGate gate)
	{
		await SshServerHandshake.AcceptAsync(gate, _monitor.Stream, [], "SSH-2.0-server"u8.ToArray(), Token);
		await _dispatcher.RunAsync(Token);
	}

	private async Task StartExchangeAsync()
	{
		_ = await SshServerHandshake.OfferAsync(_network.Stream, [], Token);
		_ = await AskAsync<SshMonitorKexInitReply>(new SshMonitorKexInit());
		SshKeyExchangeInit offer = SshKeyExchangeInit.Create(_registry, new SshSystemRandom()) with { KeyExchangeAlgorithms = [EXCHANGE] };
		_ = await AskAsync<SshMonitorDone>(
			new SshMonitorKexStart { ClientIdentification = "SSH-2.0-client"u8.ToArray(), ClientInit = offer.ToPayload() });
	}

	/// <summary>Runs the key exchange as the network process does and returns the session identifier.</summary>
	private async Task<byte[]> ExchangeKeysAsync()
	{
		await StartExchangeAsync();
		SshMonitorKexSend sent = await AskAsync<SshMonitorKexSend>(new SshMonitorKexMessage { Payload = [30] });
		SshMonitorKexDone done = Assert.IsType<SshMonitorKexDone>(await ReadAsync());

		Assert.Equal(31, sent.Payload[0]);

		return done.ExchangeHash;
	}

	private async Task BeginAsync() =>
		_ = await AskAsync<SshMonitorDone>(new SshMonitorAuthBegin { UserName = USER, ServiceName = Requests.SERVICE });

	private SshMonitorAuthPublicKey Signed(byte[] session) => new()
	{
		Algorithm = _key.Algorithm,
		KeyBlob = _key.Blob,
		Signature = _key.Sign(Requests.PublicKeyData(session, USER, Requests.SERVICE, _key.Algorithm, _key.Blob)),
	};

	private async Task SendAsync(SshMonitorMessage request)
	{
		request.Correlation = ++_correlation;
		ArrayBufferWriter<byte> frame = new();
		SshMonitorCodec.Write(request, frame);
		await _network.Stream.WriteAsync(frame.WrittenMemory, Token);
	}

	private ValueTask<SshMonitorMessage?> ReadAsync() => SshMonitorCodec.ReadAsync(_network.Stream, SshMonitorSender.Monitor, Token);

	private async Task<T> AskAsync<T>(SshMonitorMessage request)
		where T : SshMonitorMessage
	{
		await SendAsync(request);
		T reply = Assert.IsType<T>(await ReadAsync());

		Assert.Equal(request.Correlation, reply.Correlation);

		return reply;
	}

	// The dispatcher returns and has sent nothing for what ended it.
	private async Task AssertEndedAsync()
	{
		await _serving.WaitAsync(Token);
		await _monitor.DisposeAsync();

		Assert.Null(await ReadAsync());
	}

	// One message each way and no cryptography but the signature of the host key.
	internal sealed class PlainExchange(ISshHash hash) : ISshKeyExchangeAlgorithm
	{
		public string Name => EXCHANGE;

		public ISshHash Hash => hash;

		public SshSharedSecretEncoding SharedSecretEncoding => SshSharedSecretEncoding.Mpint;

		public SshServerProof ServerProof => SshServerProof.HostSignature;

		public SshHostKeyCapabilities RequiredHostKeyCapabilities => SshHostKeyCapabilities.Signature;

		public int SecurityStrength => 128;

		public IReadOnlyList<SshMessageDeclaration> Messages =>
			[new SshMessageDeclaration(30, SentByServer: false, MaximumCount: 1), new SshMessageDeclaration(31, SentByServer: true, MaximumCount: 1)];

		public ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();

		public async ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default)
		{
			_ = await context.ReceiveAsync(cancellationToken);
			await context.SendAsync(new SshMessage(31, ReadOnlyMemory<byte>.Empty), cancellationToken);
			byte[] exchangeHash = RandomNumberGenerator.GetBytes(32);

			return new SshKeyExchangeResult
			{
				SharedSecret = new byte[32],
				ExchangeHash = exchangeHash,
				HostKeyBlob = context.HostKeyBlob,
				HostKeySignature = await context.SignExchangeHashAsync(exchangeHash, cancellationToken),
			};
		}
	}

	// Waits for one message of the client and accepts.
	private sealed class WaitingMethod : ISshServerAuthenticationMethod
	{
		public string Name => WAITING;

		public SshTransportProtections RequiredProtection => SshTransportProtections.None;

		public IReadOnlyList<SshMessageDeclaration> Messages { get; } = [new SshMessageDeclaration(61, SentByServer: false, MaximumCount: 1)];

		public async ValueTask<SshServerAuthenticationResult> AuthenticateAsync(
			ISshServerAuthenticationContext context,
			CancellationToken cancellationToken = default)
		{
			_ = await context.ReceiveAsync(cancellationToken);

			return new SshServerAuthenticationResult { Decision = SshServerAuthenticationDecision.Accepted };
		}
	}
}
