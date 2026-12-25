// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: RFC 4254 sections 4, 5.1, 5.4 and 6.5.

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>A client and a server of one name keep the handlers and subsystems registered for them apart.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HandlerRoleTests : IDisposable
{
	private const string OTHER_OWNER = "other-tests";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public HandlerRoleTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	// A jump host is a server and a client at once. What its server offers is for those who log in to it.
	[Fact]
	[Trait("Case", "TC-FEAT-046")]
	public async Task ServerTheJumpHostConnectsTo_ReachesNoHandlerOfItsServer()
	{
		CapturingCommands commands = new();
		await using ServerHost remote = await ServerHost.StartAsync(Token, builder => builder.UseCommandHandler(ServerHost.OWNER, commands));
		Probe local = new("local");
		ServiceCollection services = new();
		services.AddSshServer().ConfigureChannels(channels => Add(channels, ServerHost.OWNER, local));
		services.AddSshClient();
		await using ServiceProvider provider = services.BuildServiceProvider();
		await using ISshConnection connection = await provider.GetRequiredService<ISshClient>().ConnectAsync(To(remote), Token);
		await using ISshChannel session = await connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);
		Assert.True(await session.SendRequestAsync(SshSessionRequests.Command("watch"), Token));
		ISshChannel peer = await commands.Channel.WaitAsync(Token);

		Assert.False((await peer.Connection.SendGlobalRequestAsync(Ask(local.GlobalName), Token)).Succeeded);
		Assert.False(await peer.SendRequestAsync(Ask(local.RequestName), Token));
		await Assert.ThrowsAsync<SshChannelOpenException>(() => peer.Connection.OpenChannelAsync(local.TypeName, cancellationToken: Token).AsTask());
		Assert.Equal(0, local.Calls);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-046")]
	public async Task Server_TakesItsOwnHandlersAndTheSharedOnes_AndNoneOfAClient()
	{
		Probe own = new("own");
		Probe shared = new("shared");
		Probe client = new("client");
		await using ServerHost host = await ServerHost.StartAsync(Token, builder =>
		{
			builder.ConfigureChannels(channels => Add(channels, ServerHost.OWNER, own));
			builder.Services.AddSsh().ConfigureChannels(channels => Add(channels, ServerHost.OWNER, shared));
			builder.Services.AddSshClient().ConfigureChannels(channels => Add(channels, ServerHost.OWNER, client));
		});
		await using ClientPeer peer = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);

		await AssertServedAsync(peer, own, served: true);
		await AssertServedAsync(peer, shared, served: true);
		await AssertServedAsync(peer, client, served: false);
	}

	// Before, the second registration of a name was a fault, or was left out without a word.
	[Theory]
	[InlineData(ServerHost.OWNER)]
	[InlineData(OTHER_OWNER)]
	[Trait("Case", "TC-FEAT-046")]
	public async Task OneNameOnBothSides_IsNoFault_AndTheServerTakesItsOwn(string clientOwner)
	{
		Probe served = new("twice");
		Probe other = new("twice");
		await using ServerHost host = await ServerHost.StartAsync(Token, builder =>
		{
			builder.Services.AddSshClient().ConfigureChannels(channels => Add(channels, clientOwner, other));
			builder.ConfigureChannels(channels => Add(channels, ServerHost.OWNER, served));
		});
		await using ClientPeer peer = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);

		await AssertServedAsync(peer, served, served: true);

		Assert.Equal(0, other.Calls);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("edge")]
	[Trait("Case", "TC-FEAT-046")]
	public async Task RemovedFromOneSide_StaysOnTheOther_AndRemovedFromBothSidesIsGone(string? name)
	{
		Probe probe = new("removed");
		ServiceCollection services = new();
		ISshClientBuilder client = services.AddSshClient(name);
		ISshServerBuilder server = services.AddSshServer(name);
		client.ConfigureChannels(channels => Add(channels, ServerHost.OWNER, probe));
		server.ConfigureChannels(channels => Add(channels, ServerHost.OWNER, probe));

		client.ConfigureChannels(channels => channels.RemoveChannelHandler(ServerHost.OWNER, probe.TypeName));
		services.AddSsh(name).ConfigureChannels(channels => channels.RemoveGlobalRequestHandler(ServerHost.OWNER, probe.GlobalName));
		await using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Empty(provider.GetSshHandlers<ISshChannelHandler>(name, SshBuilderRole.Client));
		Assert.Same(probe, Assert.Single(provider.GetSshHandlers<ISshChannelHandler>(name, SshBuilderRole.Server)));
		Assert.Empty(provider.GetSshHandlers<ISshGlobalRequestHandler>(name, SshBuilderRole.Client));
		Assert.Empty(provider.GetSshHandlers<ISshGlobalRequestHandler>(name, SshBuilderRole.Server));
		Assert.Empty(provider.GetSshHandlers<ISshChannelHandler>(name, SshBuilderRole.Shared));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-046")]
	public async Task HandlerOfAFactory_IsOfTheSideThatAddedIt()
	{
		Probe probe = new("made");
		ServiceCollection services = new();
		services.AddSshClient().ConfigureChannels(channels => channels.AddGlobalRequestHandler(ServerHost.OWNER, probe.GlobalName, _ => probe));
		await using ServiceProvider provider = services.BuildServiceProvider();

		provider.GetRequiredService<IStartupValidator>().Validate();

		Assert.Same(probe, Assert.Single(provider.GetSshHandlers<ISshGlobalRequestHandler>(null, SshBuilderRole.Client)));
		Assert.Empty(provider.GetSshHandlers<ISshGlobalRequestHandler>(null, SshBuilderRole.Server));
	}

	// Left out without a word, the server would be without a handler its set-up asked for.
	[Fact]
	[Trait("Case", "TC-FEAT-046")]
	public async Task AddedForBothSidesAfterOneSideHadIt_StopsTheHost()
	{
		Probe probe = new("late");
		ServiceCollection services = new();
		services.AddSshClient().ConfigureChannels(channels => Add(channels, ServerHost.OWNER, probe));
		services.AddSsh().ConfigureChannels(channels => Add(channels, ServerHost.OWNER, probe));
		await using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
	}

	[Fact]
	[Trait("Case", "TC-FEAT-046")]
	public async Task HandlerThatOneSideRequires_IsNotMetByTheOther()
	{
		Probe probe = new("needed");
		ServiceCollection services = new();
		services.AddSshClient().RequireFeature(SshFeatureSeams.GLOBAL_REQUEST_HANDLER, probe.GlobalName);
		services.AddSshServer().ConfigureChannels(channels => Add(channels, ServerHost.OWNER, probe));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// The server has other faults, no host key among them, so more than one error can come.
		Exception failure = Assert.ThrowsAny<Exception>(() => provider.GetRequiredService<IStartupValidator>().Validate());

		Assert.Contains($"(key '{probe.GlobalName}'): The item is required", failure.ToString(), StringComparison.Ordinal);
	}

	public void Dispose() => _timeout.Dispose();

	private static void Add(ISshChannelsBuilder channels, string owner, Probe probe) => channels
		.AddChannelHandler(owner, probe)
		.AddGlobalRequestHandler(owner, probe)
		.AddChannelRequestHandler(owner, probe)
		.AddSubsystem(owner, probe);

	private static SshRequest Ask(string name) => new(name, ReadOnlyMemory<byte>.Empty, WantReply: true);

	private static SshConnectionIdentity To(ServerHost host) => new()
	{
		HostName = "server.example",
		Port = 22,
		UserName = ClientPeer.USER,
		Credentials = new SshCredentialSet { Methods = [new SshPasswordAuthenticationMethod(new Password())] },
		HostTrust = new SshHostTrust { Verifier = new Trusting() },
		CarrierConnector = new Connector(host.Listener),
	};

	private async Task AssertServedAsync(ClientPeer peer, Probe probe, bool served)
	{
		Assert.Equal(served, (await peer.Connection.SendGlobalRequestAsync(Ask(probe.GlobalName), Token)).Succeeded);

		await using ISshChannel session = await peer.Connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);
		Assert.Equal(served, await session.SendRequestAsync(Ask(probe.RequestName), Token));
		Assert.Equal(served, await session.SendRequestAsync(SshSessionRequests.Subsystem(probe.SubsystemName), Token));

		if (served)
		{
			await using ISshChannel opened = await peer.Connection.OpenChannelAsync(probe.TypeName, cancellationToken: Token);
		}
		else
		{
			await Assert.ThrowsAsync<SshChannelOpenException>(() => peer.Connection.OpenChannelAsync(probe.TypeName, cancellationToken: Token).AsTask());
		}
	}

	private sealed class Probe(string tag) : ISshChannelHandler, ISshGlobalRequestHandler, ISshChannelRequestHandler, ISshSubsystem
	{
		private int _calls;

		public int Calls => Volatile.Read(ref _calls);

		public string TypeName => $"channel-{tag}@contoso.example";

		public string GlobalName => $"global-{tag}@contoso.example";

		public string RequestName => $"request-{tag}@contoso.example";

		public string SubsystemName => $"subsystem-{tag}@contoso.example";

		string ISshChannelHandler.ChannelType => TypeName;

		string ISshChannelRequestHandler.ChannelType => SshChannelTypes.SESSION;

		string ISshGlobalRequestHandler.RequestName => GlobalName;

		string ISshSubsystem.Name => SubsystemName;

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref _calls);
			ISshChannel channel = await request.AcceptAsync(options: null, cancellationToken);
			await channel.Closed.WaitAsync(cancellationToken);
		}

		public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref _calls);

			return ValueTask.FromResult(new SshRequestReply(Succeeded: true, ReadOnlyMemory<byte>.Empty));
		}

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref _calls);

			return ValueTask.FromResult(true);
		}

		public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref _calls);
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken);
		}
	}

	// Keeps the channel of the command, through which the remote server reaches back into the client.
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
