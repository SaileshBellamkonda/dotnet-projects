// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Resume.Server;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation.Dispatch;
using GoldBull.Ssh.Server.Separation.Protocol;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>
/// The monitor of one server with session resume, and as many network processes as a test connects to it, each a test
/// that speaks the messages itself.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class ResumeMonitor : IAsyncDisposable
{
	private const string SERVER = "monitor";
	private const string EXCHANGE = "plain@goldbull.test";

	private readonly TestKey _key = TestKey.Ecdsa();
	private readonly SshEcdsaPrivateKey _hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
	private readonly List<Link> _links = [];
	private readonly CancellationToken _token;
	private readonly ServiceProvider _provider;
	private readonly SshServerSettings _settings;

	public ResumeMonitor(CancellationToken token)
	{
		_token = token;
		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer(SERVER);
		builder.AddHostKey(ServerHost.OWNER, "test", _hostKey);
		builder.UsePasswordVerifier(ServerHost.OWNER, new ServerHost.AnyUserPassword());
		builder.UsePublicKeyVerifier(ServerHost.OWNER, new SshAuthorizedKeyVerifier(
			new MemoryKeyStore().With(ClientPeer.USER, _key), TimeProvider.System));
		builder.UseCommandHandler(ServerHost.OWNER, Commands);
		builder.AddAuthorizationPolicy(ServerHost.OWNER, "test", new AllowAll());
		builder.AddSessionResumeServer(ServerHost.OWNER);
		_provider = services.BuildServiceProvider();
		_settings = SshServerSettings.Resolve(_provider, SERVER);
		_settings.Registry.KeyExchanges.Add(new DispatcherTests.PlainExchange(_settings.Registry.KeyExchanges[0].Hash));
	}

	public TestCommands Commands { get; } = new();

	public SshServerDetachedSessions Detached { get; } = new(static () => true);

	/// <summary>Connects a network process and logs a user in over it, with the password or with a key.</summary>
	public async Task<Link> LoginAsync(string user = ClientPeer.USER, bool withKey = false)
	{
		SshServerConnection host = new(_settings, remoteEndPoint: null, new SshRefusalRecords(_settings.Audit, _settings.TimeProvider, _settings.Logger))
		{
			Detached = Detached,
			Retain = static () => new Kept(),
		};
		ISshServerAuthority authority = await new SshInProcessAuthorityFactory().CreateAsync(host, null, static () => ValueTask.CompletedTask, _token);
		Link link = new(host, authority, _settings, _token);
		_links.Add(link);
		await link.LoginAsync(_key, user, withKey);

		return link;
	}

	/// <summary>Waits until as many sessions are held as said.</summary>
	public async Task UntilHeldAsync(int count)
	{
		while (Detached.Held().Count != count)
		{
			await Task.Delay(10, _token);
		}
	}

	public async ValueTask DisposeAsync()
	{
		foreach (Link link in _links)
		{
			await link.DisposeAsync();
		}

		await Detached.EndAsync(connectionId: null);
		await _provider.DisposeAsync();
		_hostKey.Dispose();
		_key.Dispose();
	}

	private sealed class AllowAll : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);
	}

	private sealed class Kept : IAsyncDisposable
	{
		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	/// <summary>One network process of the monitor.</summary>
	internal sealed class Link : IAsyncDisposable
	{
		private readonly InMemoryCarrier _network;
		private readonly InMemoryCarrier _monitor;
		private readonly SshMonitorDispatcher _dispatcher;
		private readonly ISshServerAuthority _authority;
		private readonly ISshRegistry _registry;
		private readonly CancellationToken _token;
		private uint _correlation;
		private int _killed;
		private bool _gone;

		public Link(SshServerConnection host, ISshServerAuthority authority, SshServerSettings settings, CancellationToken token)
		{
			_token = token;
			_authority = authority;
			_registry = settings.Registry;
			(_network, _monitor) = InMemoryCarrier.CreatePair();
			SshMonitorStateMachine states = new(TimeProvider.System);
			SshMonitorGate gate = new(states, audit: null, guard: null, remoteEndPoint: null, () => Interlocked.Increment(ref _killed));
			_dispatcher = new SshMonitorDispatcher(
				_monitor.Stream, states, gate, authority, "SSH-2.0-server"u8.ToArray(), TimeSpan.FromSeconds(30), TimeProvider.System, host)
			{
				Kill = () => Interlocked.Increment(ref _killed),
			};
			Serving = ServeAsync(gate);
		}

		/// <summary>Gets a task that completes once the monitor serves the process no longer.</summary>
		public Task Serving { get; }

		/// <summary>Gets how often the monitor ended the process.</summary>
		public int Killed => Volatile.Read(ref _killed);

		public async Task LoginAsync(TestKey key, string user, bool withKey)
		{
			_ = await SshServerHandshake.OfferAsync(_network.Stream, [], _token);
			_ = await AskAsync<SshMonitorKexInitReply>(new SshMonitorKexInit());
			SshKeyExchangeInit offer = SshKeyExchangeInit.Create(_registry, new SshSystemRandom()) with { KeyExchangeAlgorithms = [EXCHANGE] };
			_ = await AskAsync<SshMonitorDone>(
				new SshMonitorKexStart { ClientIdentification = "SSH-2.0-client"u8.ToArray(), ClientInit = offer.ToPayload() });
			_ = await AskAsync<SshMonitorKexSend>(new SshMonitorKexMessage { Payload = [30] });
			byte[] session = Assert.IsType<SshMonitorKexDone>(await ReadAsync()).ExchangeHash;
			_ = await AskAsync<SshMonitorDone>(new SshMonitorAuthBegin { UserName = user, ServiceName = Requests.SERVICE });
			SshMonitorAuthResult result = await AskAsync<SshMonitorAuthResult>(withKey
				? new SshMonitorAuthPublicKey
				{
					Algorithm = key.Algorithm,
					KeyBlob = key.Blob,
					Signature = key.Sign(Requests.PublicKeyData(session, user, Requests.SERVICE, key.Algorithm, key.Blob)),
				}
				: new SshMonitorAuthPassword { Password = Encoding.UTF8.GetBytes(ServerHost.PASSWORD) });

			Assert.Equal(SshMonitorAuthOutcome.Success, result.Outcome);
		}

		/// <summary>Opens a resumable session with a program that waits, and gives its identifier and secret.</summary>
		public async Task<(uint Id, byte[] Secret)> StartAsync()
		{
			await SendAsync(new SshMonitorResumableOpen { ReplaySize = 64 * 1024 });
			SshMonitorResumable started = Assert.IsType<SshMonitorResumable>(await ReadAsync());
			byte[] secret = [.. started.Secret];
			await SendAsync(new SshMonitorSessionRequest
			{
				SessionId = started.SessionId,
				RequestName = SshSessionRequestNames.EXEC,
				WantReply = true,
				Data = SshSessionRequests.Command(TestCommands.WAIT).Data.ToArray(),
			});
			_ = Assert.IsType<SshMonitorDone>(await ReadAsync());

			return (started.SessionId, secret);
		}

		/// <summary>Asks for an attach and gives the answer.</summary>
		public async Task<SshMonitorMessage> AttachAsync(byte[] secret, byte[]? next = null)
		{
			await SendAsync(new SshMonitorAttach { Secrets = [[.. secret]], NextSecret = next is null ? RandomNumberGenerator.GetBytes(32) : [.. next] });

			return Assert.IsType<SshMonitorMessage>(await ReadAsync(), exactMatch: false);
		}

		public async Task SendAsync(SshMonitorMessage request)
		{
			request.Correlation = ++_correlation;
			ArrayBufferWriter<byte> frame = new();
			SshMonitorCodec.Write(request, frame);
			await _network.Stream.WriteAsync(frame.WrittenMemory, _token);
		}

		public ValueTask<SshMonitorMessage?> ReadAsync() => SshMonitorCodec.ReadAsync(_network.Stream, SshMonitorSender.Monitor, _token);

		/// <summary>Stops the network process without a word, as a crash does.</summary>
		public async Task StopAsync()
		{
			if (!_gone)
			{
				_gone = true;
				await _network.DisposeAsync();
			}

			await Serving.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}

		public async ValueTask DisposeAsync()
		{
			await StopAsync();
			await _monitor.DisposeAsync();
			_dispatcher.Dispose();
			_authority.Dispose();
		}

		private async Task<T> AskAsync<T>(SshMonitorMessage request)
			where T : SshMonitorMessage
		{
			await SendAsync(request);

			return Assert.IsType<T>(await ReadAsync());
		}

		private async Task ServeAsync(SshMonitorGate gate)
		{
			await SshServerHandshake.AcceptAsync(gate, _monitor.Stream, [], "SSH-2.0-server"u8.ToArray(), _token);
			await _dispatcher.RunAsync(_token);
		}
	}
}
