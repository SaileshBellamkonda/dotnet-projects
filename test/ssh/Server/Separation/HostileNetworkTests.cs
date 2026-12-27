// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Protocol.Negotiation;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Separation.Dispatch;
using GoldBull.Ssh.Server.Separation.Protocol;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>
/// The test plays a network process that was taken over. Each case ends with the connection closed by the monitor, the
/// process ended, an audit record of why, and nothing gained.
/// </summary>
/// <remarks>
/// <para>Every user has to pass a public key and then a password.</para>
/// <para>Specification: RFC 4252 sections 5 and 7.</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class HostileNetworkTests : IAsyncDisposable
{
	private const string USER = ClientPeer.USER;
	private const string PASSWORD = "correct horse";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly ConcurrentQueue<SshAuditEvent> _events = new();
	private readonly ServiceProvider _provider;
	private readonly ISshRegistry _registry;
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly TestKey _key = TestKey.Ecdsa();
	private readonly SshInProcessAuthority _authority;
	private readonly InMemoryCarrier _network;
	private readonly InMemoryCarrier _monitor;
	private readonly SshMonitorDispatcher _dispatcher;
	private readonly Task _serving;
	private uint _correlation;
	private int _killed;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public HostileNetworkTests()
	{
		_timeout.CancelAfter(TimeSpan.FromSeconds(30));
		ServiceCollection services = new();
		services.AddSsh();
		_provider = services.BuildServiceProvider();
		_registry = _provider.GetRequiredService<ISshRegistry>();
		_registry.KeyExchanges.Add(new DispatcherTests.PlainExchange(_registry.KeyExchanges[0].Hash));
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		Recorder recorder = new(_events);
		_authority = new SshInProcessAuthority(
			new SshServerAuthentication(new SshServerAuthenticationSettings
			{
				Methods =
				[
					new SshServerPublicKeyMethod(_registry, new SshAuthorizedKeyVerifier(new MemoryKeyStore().With(USER, _key), TimeProvider.System)),
					new SshServerPasswordMethod(new PasswordStore().With(USER, PASSWORD), policy: null),
				],
				Policy = Requirements.Sequence("publickey", "password"),
			}),
			new SshServerTransportOptions { Registry = _registry, HostKeys = [_hostKey] },
			reportedRemoteEndPoint: null,
			recorder);
		(_network, _monitor) = InMemoryCarrier.CreatePair();
		SshMonitorStateMachine states = new(TimeProvider.System);
		SshMonitorGate gate = new(states, recorder, guard: null, remoteEndPoint: null, () => Interlocked.Increment(ref _killed));
		_dispatcher = new SshMonitorDispatcher(
			_monitor.Stream, states, gate, _authority, "SSH-2.0-server"u8.ToArray(), TimeSpan.FromSeconds(30), TimeProvider.System);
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

	// A signature made for another connection is a failed attempt like any other, and no step towards a login.
	[Fact]
	[Trait("Case", "TC-SEPARATION-056")]
	public async Task SignatureOfAnotherSession_GivesNothing()
	{
		_ = await ExchangeKeysAsync();
		await BeginAsync();

		SshMonitorAuthResult result = await AskAsync<SshMonitorAuthResult>(Signed(RandomNumberGenerator.GetBytes(32)));
		await SendAsync(new SshMonitorOpenSession());

		Assert.Equal(SshMonitorAuthOutcome.Failure, result.Outcome);
		await AssertViolationAsync(SshMonitorViolation.OutOfState, SshMonitorMessageType.OpenSession);
		Assert.Contains(_events, static entry => entry.Type == SshAuditEventTypes.AUTHENTICATION && entry.Outcome == SshAuditOutcome.Failure);
		Assert.Null(_authority.User);
	}

	// The process says it has logged the user in by going on as if it had.
	[Fact]
	[Trait("Case", "TC-SEPARATION-057")]
	public async Task LoginWithoutProof_GivesNothing()
	{
		_ = await ExchangeKeysAsync();
		await BeginAsync();
		_ = await AskAsync<SshMonitorAuthResult>(new SshMonitorAuthKeyQuery { Algorithm = _key.Algorithm, KeyBlob = _key.Blob });

		await SendAsync(new SshMonitorOpenSession());

		await AssertViolationAsync(SshMonitorViolation.OutOfState, SshMonitorMessageType.OpenSession);
		Assert.Null(_authority.User);
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-058")]
	public async Task SkippedMethod_GivesNothing()
	{
		byte[] session = await ExchangeKeysAsync();
		await BeginAsync();

		SshMonitorAuthResult password = await AskAsync<SshMonitorAuthResult>(Password());
		SshMonitorAuthResult key = await AskAsync<SshMonitorAuthResult>(Signed(session));
		await SendAsync(new SshMonitorOpenSession());

		Assert.Equal(SshMonitorAuthOutcome.Failure, password.Outcome);
		Assert.NotEqual(SshMonitorAuthOutcome.Success, key.Outcome);
		await AssertViolationAsync(SshMonitorViolation.OutOfState, SshMonitorMessageType.OpenSession);
		Assert.Null(_authority.User);
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-059")]
	public async Task RequestOutOfState_IsAViolation()
	{
		_ = await SshServerHandshake.OfferAsync(_network.Stream, [], Token);

		await SendAsync(new SshMonitorAuthBegin { UserName = USER, ServiceName = Requests.SERVICE });

		await AssertViolationAsync(SshMonitorViolation.OutOfState, SshMonitorMessageType.AuthBegin);
		Assert.Null(_authority.User);
	}

	// The header of a frame says more than a message of its type may hold.
	[Fact]
	[Trait("Case", "TC-SEPARATION-060")]
	public async Task OversizedRequest_IsAViolation()
	{
		_ = await ExchangeKeysAsync();
		ArrayBufferWriter<byte> frame = new();
		SshMonitorCodec.Write(new SshMonitorAuthBegin { UserName = USER, ServiceName = Requests.SERVICE }, frame);
		byte[] header = frame.WrittenSpan[..SshMonitorCodec.HEADER_LENGTH].ToArray();
		BinaryPrimitives.WriteUInt32BigEndian(header, uint.MaxValue);

		await _network.Stream.WriteAsync(header, Token);

		await AssertViolationAsync(SshMonitorViolation.Malformed, type: null);
		Assert.Null(_authority.User);
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-061")]
	public async Task StreamThatWasNeverIssued_IsAViolation()
	{
		await LoginAsync();

		await SendAsync(new SshMonitorData { StreamId = 4242, Data = [1] });

		await AssertViolationAsync(SshMonitorViolation.OutOfState, SshMonitorMessageType.Data);
	}

	// The user of a connection is the one who proved who they are; the process cannot name another afterwards.
	[Fact]
	[Trait("Case", "TC-SEPARATION-062")]
	public async Task AnotherUserAfterLogin_IsAViolation()
	{
		await LoginAsync();

		await SendAsync(new SshMonitorAuthBegin { UserName = "root", ServiceName = Requests.SERVICE });

		await AssertViolationAsync(SshMonitorViolation.OutOfState, SshMonitorMessageType.AuthBegin);
		Assert.DoesNotContain(_events, static entry => entry.UserName == "root");
	}

	// The monitor closes without an answer, has ended the process and has recorded which request it was.
	private async Task AssertViolationAsync(SshMonitorViolation violation, SshMonitorMessageType? type)
	{
		await _serving.WaitAsync(Token);
		await _monitor.DisposeAsync();

		Assert.Null(await ReadAsync());
		Assert.Equal(1, Volatile.Read(ref _killed));
		SshAuditEvent record = Assert.Single(_events, static entry => entry.Action == "monitor-violation");
		Assert.Equal(SshAuditEventTypes.CONNECTION, record.Type);
		Assert.Equal(SshAuditOutcome.Denied, record.Outcome);
		Assert.Equal(violation.ToString(), record.Properties["violation"]);

		if (type is { } request)
		{
			Assert.Equal(request.ToString(), record.Properties["request"]);
		}

		Assert.Equal(SshAuthorityState.Closing, _authority.State);
	}

	private async Task ServeAsync(SshMonitorGate gate)
	{
		await SshServerHandshake.AcceptAsync(gate, _monitor.Stream, [], "SSH-2.0-server"u8.ToArray(), Token);
		await _dispatcher.RunAsync(Token);
	}

	/// <summary>Runs the key exchange as the network process does and returns the session identifier.</summary>
	private async Task<byte[]> ExchangeKeysAsync()
	{
		_ = await SshServerHandshake.OfferAsync(_network.Stream, [], Token);
		_ = await AskAsync<SshMonitorKexInitReply>(new SshMonitorKexInit());
		SshKeyExchangeInit offer = SshKeyExchangeInit.Create(_registry, new SshSystemRandom()) with
		{
			KeyExchangeAlgorithms = ["plain@goldbull.test"],
		};
		_ = await AskAsync<SshMonitorDone>(
			new SshMonitorKexStart { ClientIdentification = "SSH-2.0-client"u8.ToArray(), ClientInit = offer.ToPayload() });
		_ = await AskAsync<SshMonitorKexSend>(new SshMonitorKexMessage { Payload = [30] });
		SshMonitorKexDone done = Assert.IsType<SshMonitorKexDone>(await ReadAsync());

		return done.ExchangeHash;
	}

	private async Task LoginAsync()
	{
		byte[] session = await ExchangeKeysAsync();
		await BeginAsync();
		_ = await AskAsync<SshMonitorAuthResult>(Signed(session));
		SshMonitorAuthResult result = await AskAsync<SshMonitorAuthResult>(Password());

		Assert.Equal(SshMonitorAuthOutcome.Success, result.Outcome);
	}

	private async Task BeginAsync() =>
		_ = await AskAsync<SshMonitorDone>(new SshMonitorAuthBegin { UserName = USER, ServiceName = Requests.SERVICE });

	private static SshMonitorAuthPassword Password() => new() { Password = Encoding.UTF8.GetBytes(PASSWORD) };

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

	private sealed class Recorder(ConcurrentQueue<SshAuditEvent> events) : ISshAuditRecorder
	{
		public ValueTask<bool> RecordAsync(SshAuditEvent auditEvent, CancellationToken cancellationToken = default)
		{
			events.Enqueue(auditEvent);

			return ValueTask.FromResult(true);
		}
	}
}
