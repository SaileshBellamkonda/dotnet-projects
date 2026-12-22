// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.Doubles;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>What becomes of one connection: its place among the unauthenticated, its programs and its end.</summary>
/// <remarks>Specification: RFC 4251 section 9.3.5; RFC 4254 sections 5.3, 5.4 and 6.10.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectionTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ConnectionTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	// An IPv6 host has a whole network of addresses, and an IPv4 peer of a dual-mode socket has two forms of one.
	[Theory]
	[InlineData("2001:db8:0:1::1", "2001:db8:0:1:ffff::2", "2001:db8:0:2::1")]
	[InlineData("192.0.2.1", "::ffff:192.0.2.1", "192.0.2.2")]
	[Trait("Case", "TC-SERVER-005")]
	public async Task Accept_AnotherAddressOfTheSameSource_CountsAsThatSource(string held, string same, string other)
	{
		await using ServerHost host = await ServerHost.StartAsync(Token, configure: static builder =>
			builder.UpdateDefenceOptions(ServerHost.OWNER, static defence => defence.MaximumUnauthenticatedPerSource = 1));
		await using InMemoryCarrier first = host.Listener.Connect(From(held));

		await using InMemoryCarrier second = host.Listener.Connect(From(same));
		Refusal.AssertRefused(await Waiting.UntilDroppedAsync(second, Token), SshDisconnectReason.TooManyConnections);

		await using ClientPeer admitted = await ClientPeer.LoginAsync(host.Listener.Connect(From(other)), Token);
		Assert.Equal("ok", await admitted.RunAsync("ok", Token));
	}

	[Fact]
	[Trait("Case", "TC-SERVER-005")]
	public async Task Accept_AfterAPeerThatLeft_ItsPlaceIsFree()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token, configure: static builder =>
			builder.UpdateDefenceOptions(ServerHost.OWNER, static defence => defence.MaximumUnauthenticatedConnections = 1));
		await using InMemoryCarrier gone = host.Listener.Connect();
		await Waiting.UntilAsync(() => host.Connections.List().Count == 1, Token);

		gone.Abort();
		await Waiting.UntilAsync(() => host.Connections.List().Count == 0, Token);

		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		Assert.Equal("ok", await client.RunAsync("ok", Token));
	}

	[Fact]
	[Trait("Case", "TC-SERVER-004")]
	public async Task Stop_PeersThatHaveNotAuthenticated_AreDroppedWhenTheDrainEnds()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token);
		await using InMemoryCarrier silent = host.Listener.Connect();
		await using ClientPeer idle = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);

		await host.StopServicesAsync(new CancellationToken(canceled: true)).WaitAsync(Token);

		_ = await Waiting.UntilDroppedAsync(silent, Token);
		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(async () => await idle.ReceiveAsync(Token));
		Assert.Equal(SshDisconnectReason.ByApplication, ended.Disconnect?.Reason);
		Assert.Empty(host.Connections.List());
	}

	[Fact]
	[Trait("Case", "TC-SERVER-029")]
	public async Task Connection_LostAbruptly_EndsItsProgramAndLeavesTheList()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token);
		InMemoryCarrier carrier = host.Listener.Connect();
		await using ClientPeer client = await ClientPeer.LoginAsync(carrier, Token);
		await using ISshChannel channel = await client.StartCommandAsync(TestCommands.WAIT, Token);
		TestCommands.Program program = Assert.Single(host.Commands.Started);

		carrier.Abort();

		await program.Disposed.WaitAsync(Token);
		await Waiting.UntilAsync(() => host.Connections.List().Count == 0, Token);
	}

	[Fact]
	[Trait("Case", "TC-SERVER-029")]
	public async Task Channel_ClosedByTheClient_EndsItsProgramAndLeavesTheList()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token);
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		ISshChannel channel = await client.StartCommandAsync(TestCommands.WAIT, Token);
		TestCommands.Program program = Assert.Single(host.Commands.Started);

		await channel.DisposeAsync();

		await program.Disposed.WaitAsync(Token);
		await Waiting.UntilAsync(() => Assert.Single(host.Connections.List()).Channels.Count == 0, Token);
		Assert.Equal("ok", await client.RunAsync("ok", Token));
	}

	// Before the identification of the client there is no packet to say a reason in: the carrier is only closed.
	[Fact]
	[Trait("Case", "TC-SERVER-029")]
	public async Task Disconnect_DuringTheKeyExchange_DropsThePeer()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token);
		await using InMemoryCarrier silent = host.Listener.Connect();
		await Waiting.UntilAsync(() => host.Connections.List().Count == 1, Token);

		Assert.True(await host.Connections.DisconnectAsync(host.Connections.List()[0].ConnectionId, cancellationToken: Token));

		_ = await Waiting.UntilDroppedAsync(silent, Token);
		Assert.Empty(host.Connections.List());
	}

	[Fact]
	[Trait("Case", "TC-SERVER-029")]
	public async Task Disconnect_DuringAuthentication_TellsTheClientTheReason()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token);
		await using ClientPeer client = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);
		SshServerConnectionInfo listed = Assert.Single(host.Connections.List());
		Assert.Null(listed.User);

		await Assert.ThrowsAnyAsync<ArgumentException>(
			async () => await host.Connections.DisconnectAsync(listed.ConnectionId, (SshDisconnectReason)4, cancellationToken: Token));
		Assert.True(await host.Connections.DisconnectAsync(listed.ConnectionId, SshDisconnectReason.HostNotAllowedToConnect, cancellationToken: Token));

		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(async () => await client.ReceiveAsync(Token));
		Assert.Equal(SshDisconnectReason.HostNotAllowedToConnect, ended.Disconnect?.Reason);
		Assert.Empty(host.Connections.List());
	}

	// A program can be over before the request that started it has its answer; the answer still comes first.
	[Fact]
	[Trait("Case", "TC-SERVER-001")]
	public async Task Command_ThatHasEndedWhenItStarts_IsAnsweredAndReportsItsExit()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token, configure: static builder =>
			builder.UseCommandHandler(ServerHost.OWNER, new EndedAtOnce()));
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);

		for (int i = 0; i < 200; i++)
		{
			ExitReports exit = new();
			await using ISshChannel channel = await client.Connection.OpenChannelAsync(
				"session",
				new SshChannelOptions { RequestHandlers = [exit] },
				Token);

			Assert.True(await channel.SendRequestAsync(SshSessionRequests.Command("done"), Token));

			await channel.Closed.WaitAsync(Token);
			Assert.Equal(7u, exit.Status);
		}
	}

	[Fact]
	[Trait("Case", "TC-SRVHANDLER-002")]
	public async Task Command_WhoseStartThrows_FailsThatRequestOnly()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token, configure: static builder =>
			builder.UseCommandHandler(ServerHost.OWNER, new EndedAtOnce()));
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		await using ISshChannel channel = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);

		Assert.False(await channel.SendRequestAsync(SshSessionRequests.Command("fault"), Token));
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Command("done"), Token));
	}

	// A consumer's handler that wants to be told of its reply still is, behind authorization.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-SRVAUTH-007")]
	public async Task RequestHandlerOfAConsumer_IsToldOfTheRequestsItWasGivenOnly(bool allowed)
	{
		ToldHandler handler = new();
		await using ServerHost host = await AuthServer.StartAsync(
			Token,
			builder => builder
				.WithPasswords(new ServerHost.AnyUserPassword())
				.AddAuthorizationPolicy(ServerHost.OWNER, "one", new AllowingRequests(allowed))
				.ConfigureChannels(channels => channels.AddChannelRequestHandler(ServerHost.OWNER, handler)),
			allowAll: false);
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		await using ISshChannel channel = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		SshRequest request = new(handler.RequestName, default, WantReply: true);

		Assert.Equal(allowed, await channel.SendRequestAsync(request, Token));
		Assert.Equal(allowed, await channel.SendRequestAsync(request, Token));

		if (allowed)
		{
			await Waiting.UntilAsync(() => handler.Told == 2, Token);
		}

		Assert.Equal(allowed ? 2 : 0, await Waiting.UntilQuietAsync(() => handler.Told, Token));
	}

	// A policy that names commands has to see the command of a handler that is not the built-in one too.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-009")]
	public async Task Policy_ForARequestHandlerOfAConsumer_SeesTheCommand()
	{
		ConcurrentQueue<string?> seen = new();
		await using ServerHost host = new(
			builder => builder
				.AddAuthorizationPolicy(ServerHost.OWNER, "refusing", new Refusing(seen))
				.ConfigureChannels(channels => channels.AddChannelRequestHandler(ServerHost.OWNER, new ExitReports("exec"))),
			withCommands: false);
		await host.StartServicesAsync(Token);
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		await using ISshChannel channel = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);

		Assert.False(await channel.SendRequestAsync(SshSessionRequests.Command("forbidden"), Token));

		Assert.Equal(["forbidden"], seen);
	}

	[Fact]
	[Trait("Case", "TC-SERVER-022")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public async Task Handshake_HostKeysOfAProvider_AreAskedForEachConnection()
	{
		using SshEcdsaPrivateKey key = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		KeyProvider keys = new(key);
		await using ServerHost host = new(builder => builder.AddHostKeyProvider(ServerHost.OWNER, "provided", keys), withHostKey: false);
		await host.StartServicesAsync(Token);
		int atStart = keys.Asked;

		await using ClientPeer first = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		await using ClientPeer second = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);

		Assert.Equal(atStart + 2, keys.Asked);
		Assert.Equal("ok", await second.RunAsync("ok", Token));
	}

	[Theory]
	[InlineData(nameof(SshLimits.MaximumPendingChannelRequests), 0)]
	[InlineData(nameof(SshLimits.MaximumPendingRequestBytes), -1)]
	[InlineData(nameof(SshLimits.MaximumQueuedReplies), 0)]
	[InlineData(nameof(SshLimits.MaximumChannelEnvironmentVariables), -1)]
	[InlineData(nameof(SshLimits.MaximumChannels), 0)]
	[InlineData(nameof(SshLimits.MaximumHandshakeMemory), -1)]
	[InlineData(nameof(SshLimits.MaximumAuthenticationAttempts), 0)]
	[InlineData(nameof(SshLimits.HandshakeTimeout), 0)]
	[InlineData(nameof(SshServerDefenceOptions.MaximumUnauthenticatedConnections), 0)]
	[InlineData(nameof(SshServerDefenceOptions.MaximumUnauthenticatedPerSource), -1)]
	[InlineData(nameof(SshServerDefenceOptions.IPv6SourcePrefixLength), 129)]
	[Trait("Case", "TC-LIMITS-019")]
	public async Task Start_WithALimitThatServesNothing_Fails(string setting, int value)
	{
		await using ServerHost host = new(builder => Set(builder, setting, value));

		OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartServicesAsync(Token));

		Assert.Contains(error.Failures, text => text.Contains(setting, StringComparison.Ordinal));
	}

	private static void Set(ISshServerBuilder builder, string setting, int value)
	{
		void Limit(Action<SshLimits> update) => builder.WithLimits(update);
		void Defence(Action<SshServerDefenceOptions> update) => builder.UpdateDefenceOptions(ServerHost.OWNER, update);

		switch (setting)
		{
			case nameof(SshLimits.MaximumPendingChannelRequests):
				Limit(limits => limits.MaximumPendingChannelRequests = value);
				break;
			case nameof(SshLimits.MaximumPendingRequestBytes):
				Limit(limits => limits.MaximumPendingRequestBytes = value);
				break;
			case nameof(SshLimits.MaximumQueuedReplies):
				Limit(limits => limits.MaximumQueuedReplies = value);
				break;
			case nameof(SshLimits.MaximumChannelEnvironmentVariables):
				Limit(limits => limits.MaximumChannelEnvironmentVariables = value);
				break;
			case nameof(SshLimits.MaximumChannels):
				Limit(limits => limits.MaximumChannels = value);
				break;
			case nameof(SshLimits.MaximumHandshakeMemory):
				Limit(limits => limits.MaximumHandshakeMemory = value);
				break;
			case nameof(SshLimits.MaximumAuthenticationAttempts):
				Limit(limits => limits.MaximumAuthenticationAttempts = value);
				break;
			case nameof(SshLimits.HandshakeTimeout):
				Limit(limits => limits.HandshakeTimeout = TimeSpan.FromSeconds(value));
				break;
			case nameof(SshServerDefenceOptions.MaximumUnauthenticatedConnections):
				Defence(defence => defence.MaximumUnauthenticatedConnections = value);
				break;
			case nameof(SshServerDefenceOptions.MaximumUnauthenticatedPerSource):
				Defence(defence => defence.MaximumUnauthenticatedPerSource = value);
				break;
			case nameof(SshServerDefenceOptions.IPv6SourcePrefixLength):
				Defence(defence => defence.IPv6SourcePrefixLength = value);
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(setting), setting, "No such setting.");
		}
	}

	private static IPEndPoint From(string address) => new(IPAddress.Parse(address), 50000);

	private sealed class EndedAtOnce : ISshCommandHandler
	{
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
		public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default) =>
			command == "fault"
				? throw new InvalidOperationException("start-fault")
				: ValueTask.FromResult<ISshSessionProgram>(new Program());

		private sealed class Program : ISshSessionProgram
		{
			public Task<SshSessionExit> Completion => Task.FromResult(new SshSessionExit { ExitStatus = 7 });

			public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

			public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

			public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

			public ValueTask DisposeAsync() => ValueTask.CompletedTask;
		}
	}

	private sealed class AllowingRequests(bool requests) : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(request.Kind != SshAuthorizationKind.ChannelRequest || requests
				? SshAuthorizationDecision.Allow
				: SshAuthorizationDecision.Abstain);
	}

	private sealed class ToldHandler : ISshChannelRequestReplyHandler
	{
		private int _told;

		public int Told => Volatile.Read(ref _told);

		public string ChannelType => "session";

		public string RequestName => "told@tests.invalid";

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default) => new(true);

		public void Replied(ISshChannel channel, SshRequest request, bool succeeded) => _ = Interlocked.Increment(ref _told);
	}

	private sealed class Refusing(ConcurrentQueue<string?> targets) : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default)
		{
			if (request.Kind == SshAuthorizationKind.ChannelRequest)
			{
				targets.Enqueue(request.Target);

				return ValueTask.FromResult(SshAuthorizationDecision.Deny);
			}

			return ValueTask.FromResult(SshAuthorizationDecision.Abstain);
		}
	}

	private sealed class ExitReports(string requestName = "exit-status") : ISshChannelRequestHandler
	{
		public uint? Status { get; private set; }

		public string ChannelType => "session";

		public string RequestName => requestName;

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
		{
			Status = SshSessionRequests.ParseExit(request).ExitStatus;

			return ValueTask.FromResult(true);
		}
	}

	private sealed class KeyProvider(ISshSigner key) : ISshHostKeyProvider
	{
		private int _asked;

		public int Asked => Volatile.Read(ref _asked);

		public ValueTask<IReadOnlyList<ISshSigner>> GetHostKeysAsync(CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _asked);

			return ValueTask.FromResult<IReadOnlyList<ISshSigner>>([key]);
		}
	}
}
