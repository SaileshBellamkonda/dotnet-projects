// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: RFC 4254 sections 4, 5.1, 5.4 and 6.10.

using System.Collections.Concurrent;

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Doubles;
using GoldBull.Ssh.Client.Sessions;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Client.Pooling;

// What an application registers for the connections of its client.
public sealed partial class RegistrationTests
{
	private const string CHANNEL_TYPE = "probe@contoso.example";
	private const string REQUEST_NAME = "ask@contoso.example";
	private const string GLOBAL_NAME = "ping@contoso.example";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	[Trait("Case", "TC-FEAT-046")]
	public async Task RegisteredHandlers_ServeTheConnectionsOfTheirClientOnly()
	{
		ProgramDouble program = new();
		await using TestServer server = new() { ConfigureConnection = program.Configure };
		ServiceCollection services = new();
		Probe probe = new();

		services.AddSshClient("first").ConfigureChannels(channels => channels
			.AddChannelHandler(OWNER, probe)
			.AddGlobalRequestHandler(OWNER, probe)
			.AddChannelRequestHandler(OWNER, probe));
		services.AddSshClient("second");
		await using ServiceProvider provider = services.BuildServiceProvider();

		foreach ((string name, bool registered) in new[] { ("first", true), ("second", false) })
		{
			Task<Protocol.Connection.SshConnection> serving = server.AcceptAsync(Token);
			SshConnectionIdentity identity = TestClient.Identity(server, new PasswordMethod(TestServer.PASSWORD));
			identity = identity with { CarrierConnector = server.Connector };
			await using ISshConnection connection = await provider.GetRequiredKeyedService<ISshClient>(name).ConnectAsync(identity, Token);
			Protocol.Connection.SshConnection peer = await serving;

			SshRequestReply reply = await peer.SendGlobalRequestAsync(new SshRequest(GLOBAL_NAME, ReadOnlyMemory<byte>.Empty, WantReply: true), Token);
			Assert.Equal(registered, reply.Succeeded);

			await using ISshChannel session = await connection.OpenChannelAsync(SshChannelTypes.SESSION, options: null, Token);
			await using ISshChannel peerSession = await program.NextChannelAsync(Token);
			Assert.Equal(registered, await peerSession.SendRequestAsync(new SshRequest(REQUEST_NAME, ReadOnlyMemory<byte>.Empty, WantReply: true), Token));

			if (registered)
			{
				await using ISshChannel opened = await peer.OpenChannelAsync(CHANNEL_TYPE, options: null, Token);
			}
			else
			{
				await Assert.ThrowsAsync<SshChannelOpenException>(() => peer.OpenChannelAsync(CHANNEL_TYPE, options: null, Token).AsTask());
			}
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SESSCLIENT-009")]
	[Trait("Case", "TC-SESSCLIENT-010")]
	public async Task ExitHandlersOfTheApplication_ReceiveTheReport_AndTheProgramKeepsIt(bool bySignal)
	{
		ProgramDouble program = new();
		await using TestServer server = new() { ConfigureConnection = program.Configure };
		ExitWatcher status = new(SshSessionRequestNames.EXIT_STATUS);
		ExitWatcher signal = new(SshSessionRequestNames.EXIT_SIGNAL);

		await using TestClient client = new(
			server.Connector,
			builder => builder.ConfigureChannels(channels => channels
				.AddChannelRequestHandler(OWNER, status)
				.AddChannelRequestHandler(OWNER, signal)));
		Task<Protocol.Connection.SshConnection> serving = server.AcceptAsync(Token);
		await using ISshConnection connection = await client.ConnectAsync(TestClient.Identity(server, new PasswordMethod(TestServer.PASSWORD)), Token);
		await serving;

		ISshChannel session = await connection.OpenChannelAsync(SshChannelTypes.SESSION, options: null, Token);
		ISshChannel peerSession = await program.NextChannelAsync(Token);
		await using ISshRemoteProgram running = await new SshSessionClient().StartCommandAsync(session, "whoami", cancellationToken: Token);

		if (bySignal)
		{
			await SessionFixture.ExitWithSignalAsync(peerSession, SshSignalNames.TERMINATE, coreDumped: false, "stopped", Token);
		}
		else
		{
			await SessionFixture.ExitWithStatusAsync(peerSession, 3, Token);
		}

		await peerSession.CompleteWritesAsync(Token);
		await peerSession.DisposeAsync();
		SshSessionExit exit = await running.Completion.WaitAsync(Token);

		Assert.Equal(bySignal ? null : 3U, exit.ExitStatus);
		Assert.Equal(bySignal ? SshSignalNames.TERMINATE : null, exit.SignalName);
		ExitWatcher told = bySignal ? signal : status;
		Assert.Equal(told.RequestName, Assert.Single(told.Seen));
		Assert.Equal(told.RequestName, await told.Replies.Task.WaitAsync(Token));
		Assert.Empty((bySignal ? status : signal).Seen);
	}

	private sealed class Probe : ISshChannelHandler, ISshGlobalRequestHandler, ISshChannelRequestHandler
	{
		string ISshChannelHandler.ChannelType => CHANNEL_TYPE;

		string ISshChannelRequestHandler.ChannelType => SshChannelTypes.SESSION;

		string ISshGlobalRequestHandler.RequestName => GLOBAL_NAME;

		string ISshChannelRequestHandler.RequestName => REQUEST_NAME;

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			ISshChannel channel = await request.AcceptAsync(options: null, cancellationToken);
			await channel.Closed.WaitAsync(cancellationToken);
		}

		public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshRequestReply(Succeeded: true, ReadOnlyMemory<byte>.Empty));

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(true);
	}

	private sealed class ExitWatcher(string requestName) : ISshChannelRequestReplyHandler
	{
		public ConcurrentQueue<string> Seen { get; } = new();

		public TaskCompletionSource<string> Replies { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public string ChannelType => SshChannelTypes.SESSION;

		public string RequestName => requestName;

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
		{
			Seen.Enqueue(request.Name);

			return ValueTask.FromResult(true);
		}

		public void Replied(ISshChannel channel, SshRequest request, bool succeeded) => Replies.TrySetResult(request.Name);
	}
}
