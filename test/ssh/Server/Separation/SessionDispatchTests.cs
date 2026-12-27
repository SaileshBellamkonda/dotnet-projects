// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;

using GoldBull.Ssh.Protocol.Negotiation;
using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Separation.Dispatch;
using GoldBull.Ssh.Server.Separation.Protocol;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>
/// Sessions, streams and authorization in the monitor, for a network process that may say anything: the monitor issues
/// every identifier, bounds every stream and asks the policies itself.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 sections 5.1, 6.5 and 6.10.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the connections it is offered.")]
public sealed class SessionDispatchTests : IAsyncLifetime
{
	private const string SERVER = "monitor";
	private const string EXCHANGE = "plain@goldbull.test";
	private const string REGISTERED = "registered@goldbull.test";
	private const string OWN_SESSION = "own-session@goldbull.test";
	private const string LIMITED = "limited";
	private const string QUEUED = "queued@goldbull.test";
	private const string SUBSYSTEM = "subsystem@goldbull.test";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly DenyingPolicy _policy = new();
	private readonly TestCommands _commands = new();
	private readonly TestKey _key = TestKey.Ecdsa();
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The server disposes the listener it is given.")]
	private readonly QueuedForwarding _forwarding = new();
	private readonly SshEcdsaPrivateKey _hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
	private readonly ManualTimeProvider _time = new();
	private readonly AuditRecorder _audit = new();
	private ServiceProvider _provider = null!;
	private ISshRegistry _registry = null!;
	private ISshServerAuthority _authority = null!;
	private SshServerConnection _host = null!;
	private InMemoryCarrier _network = null!;
	private InMemoryCarrier _monitor = null!;
	private SshMonitorDispatcher _dispatcher = null!;
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A view of the carrier, which the test disposes.")]
	private StallingStream _toNetwork = null!;
	private Task _serving = Task.CompletedTask;
	private uint _correlation;
	private int _killed;

	private CancellationToken Token => _timeout.Token;

	public async ValueTask InitializeAsync()
	{
		_timeout.CancelAfter(TimeSpan.FromSeconds(30));
		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer(SERVER);
		builder.AddHostKey(ServerHost.OWNER, "test", _hostKey);
		builder.ConfigureGovernance(governance => governance.AddAuditSink(ServerHost.OWNER, "test", _audit));
		builder.UsePasswordVerifier(ServerHost.OWNER, new ServerHost.AnyUserPassword());
		builder.UseCommandHandler(ServerHost.OWNER, _commands);
		builder.AddAuthorizationPolicy(ServerHost.OWNER, "test", _policy);
		builder.UsePublicKeyVerifier(ServerHost.OWNER, new SshAuthorizedKeyVerifier(
			new MemoryKeyStore().With(LIMITED, _key, new SshAuthorizedKeyOption(SshRestrictionNames.NO_TERMINAL, "", false)),
			TimeProvider.System));
		builder.ConfigureChannels(channels => channels.AddChannelHandler(ServerHost.OWNER, new OwnSession()));
		builder.ConfigureTransport(transport => transport.UpdateLimits(ServerHost.OWNER, limits =>
		{
			limits.ChannelIdleTimeout = TimeSpan.FromMinutes(1);
			limits.ForwardingIdleTimeout = TimeSpan.FromSeconds(30);
			limits.ConnectionIdleTimeout = TimeSpan.FromMinutes(5);
		}));
		builder.ConfigureTransport(transport => transport.UpdateLimits(ServerHost.OWNER, limits => limits.MaximumForwardingChannels = 1));
		builder.ConfigureForwarding(forwarding =>
		{
			_ = forwarding.AddForwardingProtocol(ServerHost.OWNER, _forwarding);
			_ = forwarding.AddForwardingListenerFactory(ServerHost.OWNER, _forwarding);
			_ = forwarding.AddForwardingPolicy(ServerHost.OWNER, "test", _forwarding);
		});
		builder.ConfigureChannels(channels => channels.AddChannelRequestHandler(ServerHost.OWNER, new RegisteredRequest()));
		builder.ConfigureChannels(channels => channels.AddSubsystem(ServerHost.OWNER, new RegisteredSubsystem()));
		_provider = services.BuildServiceProvider();
		SshServerSettings settings = SshServerSettings.Resolve(_provider, SERVER);
		_registry = settings.Registry;
		_registry.KeyExchanges.Add(new DispatcherTests.PlainExchange(_registry.KeyExchanges[0].Hash));
		SshServerConnection host = _host = new(settings, remoteEndPoint: null, new SshRefusalRecords(settings.Audit, settings.TimeProvider, settings.Logger))
		{
			Detached = new SshServerDetachedSessions(static () => false),
			Retain = static () => throw new NotSupportedException(),
		};
		_authority = await new SshInProcessAuthorityFactory().CreateAsync(host, null, static () => ValueTask.CompletedTask, Token);
		(_network, _monitor) = InMemoryCarrier.CreatePair();
		_toNetwork = new StallingStream(_monitor.Stream);
		SshMonitorStateMachine states = new(TimeProvider.System);
		SshMonitorGate gate = new(states, audit: null, guard: null, remoteEndPoint: null, () => Interlocked.Increment(ref _killed));
		_dispatcher = new SshMonitorDispatcher(
			_toNetwork, states, gate, _authority, "SSH-2.0-server"u8.ToArray(), TimeSpan.FromSeconds(30), _time, host);
		_serving = ServeAsync(gate);
	}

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

	[Fact]
	[Trait("Case", "TC-SEPARATION-030")]
	public async Task Session_RunsACommandThroughTheMonitor()
	{
		await LoginAsync();
		uint session = (await AskAsync<SshMonitorOpened>(new SshMonitorOpenSession())).Id;
		await SendAsync(new SshMonitorSessionRequest
		{
			SessionId = session,
			RequestName = SshSessionRequestNames.EXEC,
			WantReply = true,
			Data = SshSessionRequests.Command("hello").Data.ToArray(),
		});
		StringBuilder output = new();
		uint? status = null;

		// The reply and the output may cross; the close of the monitor's end comes last.
		while (await ReadAsync() is var message and not SshMonitorClose { Mode: SshMonitorCloseMode.Close })
		{
			switch (message)
			{
				case SshMonitorData data:
					_ = output.Append(Encoding.UTF8.GetString(data.Data));
					break;
				case SshMonitorSessionExit exit:
					status = exit.ExitStatus;
					break;
				default:
					Assert.True(message is SshMonitorDone or SshMonitorClose);
					break;
			}
		}

		await SendAsync(new SshMonitorClose { StreamId = session, Mode = SshMonitorCloseMode.Close });
		await _commands.Started.Single().Disposed.WaitAsync(Token);

		Assert.Equal("hello", output.ToString());
		Assert.Equal(0u, status);
		Assert.Equal(0, Volatile.Read(ref _killed));
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-031")]
	public async Task Data_ForAStreamNeverIssued_EndsTheConnection()
	{
		await LoginAsync();
		await SendAsync(new SshMonitorData { StreamId = 7, Data = [1] });

		await AssertEndedAsync();
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-032")]
	public async Task Data_BeyondTheWindow_EndsTheConnection()
	{
		await LoginAsync();
		uint session = (await AskAsync<SshMonitorOpened>(new SshMonitorOpenSession())).Id;

		for (int sent = 0; sent <= SshMonitorMaximum.WINDOW; sent += SshMonitorMaximum.DATA)
		{
			await SendAsync(new SshMonitorData { StreamId = session, Data = new byte[SshMonitorMaximum.DATA] });
		}

		await AssertEndedAsync();
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-033")]
	public async Task Session_ThatAPolicyDenies_IsRefused()
	{
		await LoginAsync();
		_policy.Denied = SshAuthorizationKind.ChannelOpen;

		SshMonitorRefused refused = await AskAsync<SshMonitorRefused>(new SshMonitorOpenSession());

		Assert.Equal(SshMonitorRefusal.Denied, refused.Reason);
		Assert.Equal(0, Volatile.Read(ref _killed));
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-034")]
	public async Task Forwarding_OfAProtocolTheServerDoesNotServe_IsRefused()
	{
		await LoginAsync();
		_ = await AskAsync<SshMonitorRefused>(new SshMonitorOpenConnect { ChannelType = "direct-tcpip", Host = "127.0.0.1", Port = 22 });
		_ = await AskAsync<SshMonitorRefused>(new SshMonitorListen { ProtocolName = "tcpip", Address = "127.0.0.1" });

		Assert.Equal(0, Volatile.Read(ref _killed));
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-082")]
	public async Task Files_WithoutAnAllowedSubsystem_AreRefused()
	{
		await LoginAsync();

		SshMonitorRefused refused = await AskAsync<SshMonitorRefused>(new SshMonitorSftp());

		Assert.Equal(SshMonitorRefusal.Denied, refused.Reason);
		Assert.Equal(0, Volatile.Read(ref _killed));
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-035")]
	public async Task Authorization_IsOfRegisteredNamesAndByThePolicies()
	{
		await LoginAsync();
		uint session = (await AskAsync<SshMonitorOpened>(new SshMonitorOpenSession())).Id;
		SshMonitorAuthorize Asked(string name) => new()
		{
			Kind = SshMonitorAuthorizeKind.ChannelRequest,
			SessionId = session,
			ChannelType = SshChannelTypes.SESSION,
			RequestName = name,
		};

		_ = await AskAsync<SshMonitorDone>(Asked(REGISTERED));
		_ = await AskAsync<SshMonitorRefused>(Asked("unregistered@goldbull.test"));
		_policy.Denied = SshAuthorizationKind.ChannelRequest;
		_ = await AskAsync<SshMonitorRefused>(Asked(REGISTERED));
	}

	// A network process that opens no session would else reach a subsystem past the policy of sessions and a drain.
	[Fact]
	[Trait("Case", "TC-SEPARATION-035")]
	public async Task Subsystem_WithoutAnOpenSession_IsRefused()
	{
		await LoginAsync();

		SshMonitorRefused refused = await AskAsync<SshMonitorRefused>(Subsystem());

		Assert.Equal(SshMonitorRefusal.Denied, refused.Reason);
		Assert.Equal(0, Volatile.Read(ref _killed));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SEPARATION-035")]
	public async Task Subsystem_WhereNoSessionCanBeOpened_IsRefused(bool draining)
	{
		await LoginAsync();

		if (draining)
		{
			_host.Drain();
		}
		else
		{
			_policy.Denied = SshAuthorizationKind.ChannelOpen;
		}

		_ = await AskAsync<SshMonitorRefused>(new SshMonitorOpenSession());

		_ = await AskAsync<SshMonitorRefused>(Subsystem());
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-035")]
	public async Task Subsystem_OnAnOpenSession_IsAllowedUntilItCloses()
	{
		await LoginAsync();
		uint session = (await AskAsync<SshMonitorOpened>(new SshMonitorOpenSession())).Id;

		_ = await AskAsync<SshMonitorDone>(Subsystem());
		await SendAsync(new SshMonitorClose { StreamId = session, Mode = SshMonitorCloseMode.Close });
		await SendAsync(Subsystem());

		// The monitor's close of the session may come first.
		SshMonitorMessage? reply = await ReadAsync();

		while (reply is SshMonitorClose)
		{
			reply = await ReadAsync();
		}

		_ = Assert.IsType<SshMonitorRefused>(reply);
	}

	// The limit is of one, so the second connection is closed at once and a third is taken only when the pump of the first
	// has ended, not when the network process says that its channel is gone.
	[Fact]
	[Trait("Case", "TC-SEPARATION-037")]
	public async Task AcceptedConnections_AreBoundedUntilTheirPumpEnds()
	{
		await LoginAsync();
		await ListenAsync();
		Target first = new(ignoresCancellation: true);
		Target second = new(ignoresCancellation: false);
		Target third = new(ignoresCancellation: false);

		_forwarding.Offer(first);
		SshMonitorIncoming incoming = Assert.IsType<SshMonitorIncoming>(await ReadAsync());
		await SendAsync(new SshMonitorClose { StreamId = incoming.StreamId, Mode = SshMonitorCloseMode.Close });
		// Answered once the close was read. Until then a target that ends is one whose channel is there, which the monitor
		// then tells of the end of the data.
		_ = await AskAsync<SshMonitorRefused>(new SshMonitorSftp());
		_forwarding.Offer(second);
		await second.Disposed.WaitAsync(Token);
		first.Release();
		await first.Disposed.WaitAsync(Token);
		_forwarding.Offer(third);

		_ = Assert.IsType<SshMonitorIncoming>(await ReadAsync());
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-038")]
	public async Task Run_ReturnsOnlyOnceAcceptedConnectionsAreDone()
	{
		await LoginAsync();
		await ListenAsync();
		Target target = new(ignoresCancellation: true);
		_forwarding.Offer(target);
		_ = Assert.IsType<SshMonitorIncoming>(await ReadAsync());
		await target.Reading.WaitAsync(Token);

		await _network.DisposeAsync();
		await Task.Delay(TimeSpan.FromMilliseconds(500), Token);
		bool returned = _serving.IsCompleted;
		target.Release();
		await _serving.WaitAsync(Token);

		Assert.False(returned);
	}

	// A handler of a session of its own may host the server's session, which the monitor cannot know.
	[Fact]
	[Trait("Case", "TC-SEPARATION-039")]
	public async Task OwnSessionHandler_UnderAKeyThatLimitsSessions_IsRefused()
	{
		await LoginAsync(limited: true);

		_ = await AskAsync<SshMonitorRefused>(new SshMonitorAuthorize { ChannelType = OWN_SESSION });
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-039")]
	public async Task OwnSessionHandler_UnderAPlainLogin_IsAllowed()
	{
		await LoginAsync();

		_ = await AskAsync<SshMonitorDone>(new SshMonitorAuthorize { ChannelType = OWN_SESSION });
	}

	// The network process is not trusted to apply the idle limits, so the monitor does too. Its clock only the test moves.
	[Fact]
	[Trait("Case", "TC-SEPARATION-045")]
	public async Task IdleSession_IsEndedByTheMonitor()
	{
		await LoginAsync();
		uint session = (await AskAsync<SshMonitorOpened>(new SshMonitorOpenSession())).Id;
		_ = await AskAsync<SshMonitorDone>(new SshMonitorSessionRequest
		{
			SessionId = session,
			RequestName = SshSessionRequestNames.EXEC,
			WantReply = true,
			Data = SshSessionRequests.Command(TestCommands.WAIT).Data.ToArray(),
		});

		_time.Advance(TimeSpan.FromMinutes(1));
		SshMonitorClose close = Assert.IsType<SshMonitorClose>(await ReadAsync());

		Assert.Equal((session, SshMonitorCloseMode.Close), (close.StreamId, close.Mode));
		await _commands.Started.Single().Disposed.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-046")]
	public async Task IdleForwardedConnection_IsEndedByTheMonitor()
	{
		await LoginAsync();
		await ListenAsync();
		Target target = new(ignoresCancellation: false);
		_forwarding.Offer(target);
		SshMonitorIncoming incoming = Assert.IsType<SshMonitorIncoming>(await ReadAsync());

		_time.Advance(TimeSpan.FromSeconds(30));
		SshMonitorClose close = Assert.IsType<SshMonitorClose>(await ReadAsync());

		Assert.Equal((incoming.StreamId, SshMonitorCloseMode.Close), (close.StreamId, close.Mode));
		await target.Disposed.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-047")]
	public async Task IdleConnection_IsEndedByTheMonitor()
	{
		await LoginAsync();

		_time.Advance(TimeSpan.FromMinutes(5));
		SshMonitorDisconnect disconnect = Assert.IsType<SshMonitorDisconnect>(await ReadAsync());

		Assert.Equal((uint)SshDisconnectReason.ByApplication, disconnect.Reason);
		await _serving.WaitAsync(Token);
		Assert.Equal(SshDisconnectReason.ByApplication, _dispatcher.Reason);
	}

	// What the server records: its own reason where it has one, and else the word of the process.
	[Fact]
	[Trait("Case", "TC-SEPARATION-048")]
	public async Task Reason_AfterAViolation_IsTheMonitorsOwn()
	{
		await LoginAsync();
		await SendAsync(new SshMonitorData { StreamId = 7, Data = [1] });

		await AssertEndedAsync();

		Assert.Equal(SshDisconnectReason.ProtocolError, _dispatcher.Reason);
		Assert.Null(_dispatcher.EndedBy);
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-049")]
	public async Task Reason_ThatTheProcessClaims_IsNotTheMonitors()
	{
		await LoginAsync();
		await SendAsync(new SshMonitorDisconnect { Reason = (uint)SshDisconnectReason.HostNotAllowedToConnect });

		await _serving.WaitAsync(Token);

		Assert.Null(_dispatcher.Reason);
		Assert.Equal(SshDisconnectReason.HostNotAllowedToConnect, _dispatcher.EndedBy);
	}

	// A process that stops reading must not keep what expired with what could not be told to it.
	[Fact]
	[Trait("Case", "TC-SEPARATION-050")]
	public async Task IdleStreams_OfAProcessThatStopsReading_AreEndedWithTheConnection()
	{
		await LoginAsync();
		uint session = (await AskAsync<SshMonitorOpened>(new SshMonitorOpenSession())).Id;
		_ = await AskAsync<SshMonitorDone>(new SshMonitorSessionRequest
		{
			SessionId = session,
			RequestName = SshSessionRequestNames.EXEC,
			WantReply = true,
			Data = SshSessionRequests.Command(TestCommands.WAIT).Data.ToArray(),
		});
		await ListenAsync();
		Target target = new(ignoresCancellation: false);
		_forwarding.Offer(target);
		_ = Assert.IsType<SshMonitorIncoming>(await ReadAsync());

		_toNetwork.Stall();
		_time.Advance(TimeSpan.FromMinutes(1));

		// The wait for the send is armed beside the test, so the clock moves until the monitor has given up.
		while (!_serving.IsCompleted)
		{
			_time.Advance(TimeSpan.FromSeconds(10));
			await Task.Delay(TimeSpan.FromMilliseconds(50), Token);
		}

		await target.Disposed.WaitAsync(Token);
		await _commands.Started.Single().Disposed.WaitAsync(Token);
		Assert.Equal(SshDisconnectReason.ByApplication, _dispatcher.Reason);
	}

	// What the process says happened is kept as its word, which cannot take the place of the monitor's marks.
	[Fact]
	[Trait("Case", "TC-SEPARATION-063")]
	public async Task Report_IsRecordedAsReported()
	{
		await LoginAsync();

		await SendAsync(new SshMonitorReport
		{
			Event = SshMonitorReportType.Channel,
			Failed = true,
			Fields = [new SshMonitorField { Name = "reported", Value = "false" }],
		});
		_ = await AskAsync<SshMonitorRefused>(new SshMonitorListen { ProtocolName = "tcpip", Address = "127.0.0.1" });

		SshAuditEvent recorded = Assert.Single(
			_audit.Events,
			static entry => entry.Type == SshAuditEventTypes.CHANNEL && entry.Properties.ContainsKey("reported"));
		Assert.Equal(SshAuditOutcome.Failure, recorded.Outcome);
		Assert.Equal("true", recorded.Properties["reported"]);
		Assert.Equal("false", recorded.Properties["reported.reported"]);
	}

	private static SshMonitorAuthorize Subsystem() => new()
	{
		Kind = SshMonitorAuthorizeKind.Subsystem,
		ChannelType = SshChannelTypes.SESSION,
		RequestName = SshSessionRequestNames.SUBSYSTEM,
		Data = SshSessionRequests.Subsystem(SUBSYSTEM).Data.ToArray(),
	};

	private async Task ListenAsync() =>
		_ = await AskAsync<SshMonitorListening>(new SshMonitorListen { ProtocolName = QUEUED, Address = "127.0.0.1", Port = 8022 });

	private async Task ServeAsync(SshMonitorGate gate)
	{
		await SshServerHandshake.AcceptAsync(gate, _monitor.Stream, [], "SSH-2.0-server"u8.ToArray(), Token);
		await _dispatcher.RunAsync(Token);
	}

	private async Task LoginAsync(bool limited = false)
	{
		_ = await SshServerHandshake.OfferAsync(_network.Stream, [], Token);
		_ = await AskAsync<SshMonitorKexInitReply>(new SshMonitorKexInit());
		SshKeyExchangeInit offer = SshKeyExchangeInit.Create(_registry, new SshSystemRandom()) with { KeyExchangeAlgorithms = [EXCHANGE] };
		_ = await AskAsync<SshMonitorDone>(
			new SshMonitorKexStart { ClientIdentification = "SSH-2.0-client"u8.ToArray(), ClientInit = offer.ToPayload() });
		_ = await AskAsync<SshMonitorKexSend>(new SshMonitorKexMessage { Payload = [30] });
		byte[] session = Assert.IsType<SshMonitorKexDone>(await ReadAsync()).ExchangeHash;
		string user = limited ? LIMITED : ClientPeer.USER;
		_ = await AskAsync<SshMonitorDone>(new SshMonitorAuthBegin { UserName = user, ServiceName = Requests.SERVICE });
		SshMonitorAuthResult result = await AskAsync<SshMonitorAuthResult>(limited
			? new SshMonitorAuthPublicKey
			{
				Algorithm = _key.Algorithm,
				KeyBlob = _key.Blob,
				Signature = _key.Sign(Requests.PublicKeyData(session, user, Requests.SERVICE, _key.Algorithm, _key.Blob)),
			}
			: new SshMonitorAuthPassword { Password = Encoding.UTF8.GetBytes(ServerHost.PASSWORD) });

		Assert.Equal(SshMonitorAuthOutcome.Success, result.Outcome);
	}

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

	// The dispatcher returns by itself and the process is ended.
	private async Task AssertEndedAsync()
	{
		await _serving.WaitAsync(Token);

		Assert.Equal(1, Volatile.Read(ref _killed));
	}

	private sealed class DenyingPolicy : ISshAuthorizationPolicy
	{
		public SshAuthorizationKind? Denied { get; set; }

		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(request.Kind == Denied ? SshAuthorizationDecision.Deny : SshAuthorizationDecision.Allow);
	}

	private sealed class OwnSession : ISshServerSessionChannelHandler
	{
		public string ChannelType => OWN_SESSION;

		public ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
	}

	// A protocol, its listener and the policy that allows it, over connections a test hands in.
	private sealed class QueuedForwarding : ISshForwardingProtocol, ISshForwardingListenerFactory, ISshForwardingListener, ISshForwardingPolicy
	{
		private readonly Channel<ISshForwardedConnection> _accepted = Channel.CreateUnbounded<ISshForwardedConnection>();

		public string Name => QUEUED;

		public string ProtocolName => QUEUED;

		public string DirectChannelType => "direct-queued@goldbull.test";

		public string ForwardedChannelType => "forwarded-queued@goldbull.test";

		public string ListenRequestName => "queued-forward@goldbull.test";

		public string CancelRequestName => "cancel-queued-forward@goldbull.test";

		public SshForwardingEndpoint Binding { get; private set; }

		public void Offer(ISshForwardedConnection connection) => _accepted.Writer.TryWrite(connection);

		public ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default)
		{
			Binding = binding;

			return ValueTask.FromResult<ISshForwardingListener>(this);
		}

		public ValueTask<ISshForwardedConnection> AcceptAsync(CancellationToken cancellationToken = default) =>
			_accepted.Reader.ReadAsync(cancellationToken);

		public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshForwardingDecision.Allow);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;

		public ReadOnlyMemory<byte> EncodeChannelOpen(SshForwardingOpen open) => default;

		public SshForwardingOpen DecodeChannelOpen(ReadOnlySpan<byte> data) => default;

		public ReadOnlyMemory<byte> EncodeBinding(SshForwardingEndpoint binding) => default;

		public SshForwardingEndpoint DecodeBinding(ReadOnlySpan<byte> data) => default;

		public ReadOnlyMemory<byte> EncodeListenReply(SshForwardingEndpoint requested, SshForwardingEndpoint bound) => default;

		public SshForwardingEndpoint DecodeListenReply(SshForwardingEndpoint requested, ReadOnlySpan<byte> data) => default;
	}

	// A connection that says nothing until it is released, or cancelled where it heeds that.
	private sealed class Target(bool ignoresCancellation) : Stream, ISshForwardedConnection
	{
		private readonly TaskCompletionSource _reading = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Reading => _reading.Task;

		public Task Disposed => _disposed.Task;

		public SshForwardingEndpoint? Originator => new("127.0.0.1", 1024);

		public Stream Stream => this;

		public override bool CanRead => true;

		public override bool CanWrite => true;

		public override bool CanSeek => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public void Release() => _released.TrySetResult();

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			_ = _reading.TrySetResult();
			await _released.Task.WaitAsync(ignoresCancellation ? CancellationToken.None : cancellationToken);

			return 0;
		}

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public override ValueTask DisposeAsync()
		{
			_ = _disposed.TrySetResult();

			return base.DisposeAsync();
		}

		public override void Flush()
		{
		}

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();
	}

	// The monitor's end of the channel, whose writes can be made to wait as for a process that does not read.
	private sealed class StallingStream(Stream inner) : Stream
	{
		private volatile bool _stalled;

		public override bool CanRead => true;

		public override bool CanWrite => true;

		public override bool CanSeek => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public void Stall() => _stalled = true;

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
			inner.ReadAsync(buffer, cancellationToken);

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
		{
			if (_stalled)
			{
				await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
			}

			await inner.WriteAsync(buffer, cancellationToken);
		}

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

		public override void Flush() => inner.Flush();

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();
	}

	private sealed class RegisteredSubsystem : ISshSubsystem
	{
		public string Name => SUBSYSTEM;

		public ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
	}

	private sealed class RegisteredRequest : ISshChannelRequestHandler
	{
		public string ChannelType => SshChannelTypes.SESSION;

		public string RequestName => REGISTERED;

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(true);
	}
}
