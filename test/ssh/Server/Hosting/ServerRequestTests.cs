// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: RFC 4254 section 4.

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>What the server's own code asks of a client with a global request, in one process and in two.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServerRequestTests : IAsyncLifetime
{
	private const string NAME = "asked@contoso.example";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly Echo _echo = new();
	private readonly CapturingCommands _commands = new();
	private ServerHost? _host;
	private ServiceProvider? _client;
	private ISshConnection? _connection;
	private ISshChannel? _session;
	private ISshConnection? _server;

	private CancellationToken Token => _timeout.Token;

	private ISshConnection Server => _server!;

	public async ValueTask InitializeAsync()
	{
		_timeout.CancelAfter(TimeSpan.FromSeconds(30));
		_host = await ServerHost.StartAsync(Token, builder => builder.UseCommandHandler(ServerHost.OWNER, _commands));
		ServiceCollection services = new();
		// A client takes 64 requests of its peer at once unless it is told otherwise.
		services.Configure<SshLimits>(static limits => limits.MaximumPendingGlobalRequests = 200);
		services.AddSshClient().ConfigureChannels(channels => channels.AddGlobalRequestHandler(ServerHost.OWNER, _echo));
		_client = services.BuildServiceProvider();
		SshConnectionIdentity identity = new()
		{
			HostName = "server.example",
			Port = 22,
			UserName = ClientPeer.USER,
			Credentials = new SshCredentialSet { Methods = [new SshPasswordAuthenticationMethod(new Password())] },
			HostTrust = new SshHostTrust { Verifier = new Trusting() },
			CarrierConnector = new Connector(_host.Listener),
		};
		_connection = await _client.GetRequiredService<ISshClient>().ConnectAsync(identity, Token);
		_session = await _connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);
		Assert.True(await _session.SendRequestAsync(SshSessionRequests.Command("watch"), Token));
		_server = (await _commands.Channel.WaitAsync(Token)).Connection;
	}

	public async ValueTask DisposeAsync()
	{
		if (_session is not null)
		{
			await _session.DisposeAsync();
		}

		if (_connection is not null)
		{
			await _connection.DisposeAsync();
		}

		if (_client is not null)
		{
			await _client.DisposeAsync();
		}

		if (_host is not null)
		{
			await _host.DisposeAsync();
		}

		_timeout.Dispose();
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-101")]
	public async Task Request_OfTheServer_ReachesTheClientAndBringsItsAnswer()
	{
		SshRequestReply reply = await Server.SendGlobalRequestAsync(new SshRequest(NAME, new byte[] { 1, 2, 3 }, WantReply: true), Token);

		Assert.True(reply.Succeeded);
		Assert.Equal<byte>([3, 2, 1], reply.Data.ToArray());
		Assert.Equal<byte>([1, 2, 3], Assert.Single(_echo.Received));
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-102")]
	public async Task Request_TheClientDoesNotKnow_IsRefused()
	{
		SshRequestReply reply = await Server.SendGlobalRequestAsync(new SshRequest("unknown@contoso.example", default, WantReply: true), Token);

		Assert.False(reply.Succeeded);
		Assert.True(reply.Data.IsEmpty);
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-103")]
	public async Task Request_WithoutAReply_OwesNoneToTheNext()
	{
		Assert.True((await Server.SendGlobalRequestAsync(new SshRequest(NAME, new byte[] { 1 }, WantReply: false), Token)).Succeeded);
		SshRequestReply reply = await Server.SendGlobalRequestAsync(new SshRequest(NAME, new byte[] { 2, 0 }, WantReply: true), Token);

		Assert.Equal<byte>([0, 2], reply.Data.ToArray());

		// A client runs its handlers side by side: the first may still be at work, or have run after the second.
		while (_echo.Received.Count < 2)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(20), Token);
		}

		Assert.Equal([1, 2], _echo.Received.Select(static data => (int)data[0]).Order());
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-104")]
	public async Task Request_ThatNoPacketCarries_IsRefusedAndTheConnectionStays()
	{
		SshRequest large = new(NAME, new byte[300 * 1024], WantReply: true);

		await Assert.ThrowsAsync<ArgumentException>(() => Server.SendGlobalRequestAsync(large, Token).AsTask());
		Assert.True((await Server.SendGlobalRequestAsync(new SshRequest(NAME, new byte[] { 1 }, WantReply: true), Token)).Succeeded);
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-105")]
	public async Task ManyRequestsAtOnce_AreEachAnsweredWithTheirOwn()
	{
		Task<SshRequestReply>[] asked =
		[
			.. Enumerable.Range(0, 100).Select(number => Server.SendGlobalRequestAsync(new SshRequest(NAME, new byte[] { (byte)number, 0 }, WantReply: true), Token).AsTask()),
		];

		SshRequestReply[] replies = await Task.WhenAll(asked);

		Assert.Equal(Enumerable.Range(0, 100), replies.Select(static reply => (int)reply.Data.Span[1]));
	}

	// More than any bucket of the monitor's rate limits holds, and faster than one would refill.
	[Fact]
	[Trait("Case", "TC-SEPARATION-114")]
	public async Task ManyRequestsOneAfterAnother_KeepTheConnection()
	{
		for (int number = 0; number < 3000; number++)
		{
			Assert.True((await Server.SendGlobalRequestAsync(new SshRequest(NAME, new byte[] { 1 }, WantReply: true), Token)).Succeeded);
		}
	}

	[Fact]
	[Trait("Case", "TC-SEPARATION-106")]
	public async Task Request_AfterTheClientLeft_Fails()
	{
		await _connection!.DisconnectAsync(cancellationToken: Token);
		await Server.Closed.WaitAsync(Token);

		await Assert.ThrowsAsync<SshDisconnectedException>(
			() => Server.SendGlobalRequestAsync(new SshRequest(NAME, default, WantReply: true), Token).AsTask());
	}

	// Answers with the data turned round, and keeps what it was given.
	private sealed class Echo : ISshGlobalRequestHandler
	{
		public ConcurrentQueue<byte[]> Received { get; } = new();

		public string RequestName => NAME;

		public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default)
		{
			byte[] data = request.Data.ToArray();
			Received.Enqueue(data);

			return ValueTask.FromResult(new SshRequestReply(Succeeded: true, data.AsEnumerable().Reverse().ToArray()));
		}
	}

	private sealed class CapturingCommands : ISshCommandHandler
	{
		private readonly TaskCompletionSource<ISshChannel> _channel = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task<ISshChannel> Channel => _channel.Task;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
		public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default)
		{
			_channel.TrySetResult(session.Channel);

			return ValueTask.FromResult<ISshSessionProgram>(new Running());
		}

		private sealed class Running : ISshSessionProgram
		{
			private readonly TaskCompletionSource<SshSessionExit> _end = new(TaskCreationOptions.RunContinuationsAsynchronously);

			public Task<SshSessionExit> Completion => _end.Task;

			public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

			public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

			public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

			public ValueTask DisposeAsync()
			{
				_end.TrySetResult(new SshSessionExit { ExitStatus = 0 });

				return ValueTask.CompletedTask;
			}
		}
	}

	private sealed class Password : ISshPasswordProvider
	{
		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(ServerHost.PASSWORD.ToCharArray());

		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(null);
	}

	private sealed class Trusting : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}

	private sealed class Connector(QueueListener listener) : ISshCarrierConnector
	{
		public ValueTask<ISshCarrier> ConnectAsync(System.Net.EndPoint endPoint, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshCarrier>(listener.Connect());
	}
}
