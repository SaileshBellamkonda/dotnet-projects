// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>What a consumer registers: several servers, what is removed again, and what stops the start or the stop.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HostRegistrationTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public HostRegistrationTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-SERVER-025")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the listeners it was given.")]
	public async Task TwoNamedServers_EachHasItsOwnListenerFeaturesAndConnections()
	{
		using SshEcdsaPrivateKey hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		QueueListener first = new();
		QueueListener second = new();
		HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());

		foreach ((string name, QueueListener listener) in (IEnumerable<(string, QueueListener)>)[("first", first), ("second", second)])
		{
			ISshServerBuilder server = builder.Services.AddSshServer(name);
			server.AddHostKey(ServerHost.OWNER, "test", hostKey);
			server.UseListener(ServerHost.OWNER, listener);
			server.AddAuthorizationPolicy(ServerHost.OWNER, "test", new ServerHost.AllowEverything());

			if (name == "first")
			{
				server.UsePasswordVerifier(ServerHost.OWNER, new ServerHost.AnyUserPassword());
			}
		}

		using IHost host = builder.Build();
		await host.StartAsync(Token);
		await using ClientPeer served = await ClientPeer.LoginAsync(first.Connect(), Token);
		await using ClientPeer refused = await ClientPeer.HandshakeAsync(second.Connect(), Token);

		Assert.False(await refused.TryPasswordAsync(ClientPeer.USER, ServerHost.PASSWORD, Token));

		Assert.NotNull(Assert.Single(host.Services.GetRequiredKeyedService<ISshServerConnections>("first").List()).User);
		Assert.Null(Assert.Single(host.Services.GetRequiredKeyedService<ISshServerConnections>("second").List()).User);
		await host.StopAsync(new CancellationToken(canceled: true));
	}

	[Fact]
	[Trait("Case", "TC-SERVER-025")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the listeners it was given.")]
	public async Task PathPolicies_ReachTheSubsystemsOfTheServerTheyWereAddedTo()
	{
		using SshEcdsaPrivateKey hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		QueueListener first = new();
		QueueListener second = new();
		PolicySubsystem onFirst = new();
		PolicySubsystem onSecond = new();
		AllowPaths given = new();
		AllowPaths later = new();
		AllowPaths made = new();
		HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
		ISshServerBuilder one = Server("first", first, onFirst);
		one.AddPathPolicy(ServerHost.OWNER, "given", given);
		one.AddPathPolicy(ServerHost.OWNER, "removed", new AllowPaths());
		one.RemovePathPolicy(ServerHost.OWNER, "removed");
		one.AddPathPolicy(ServerHost.OWNER, "later", later);
		Server("second", second, onSecond).AddPathPolicy(ServerHost.OWNER, "made", _ => made);

		using IHost host = builder.Build();
		await host.StartAsync(Token);

		Assert.Equal([given, later], await GivenAsync(first, onFirst));
		Assert.Equal([made], await GivenAsync(second, onSecond));
		await host.StopAsync(new CancellationToken(canceled: true));

		ISshServerBuilder Server(string name, QueueListener listener, PolicySubsystem subsystem)
		{
			ISshServerBuilder server = builder.Services.AddSshServer(name);
			server.AddHostKey(ServerHost.OWNER, "test", hostKey);
			server.UseListener(ServerHost.OWNER, listener);
			server.AddAuthorizationPolicy(ServerHost.OWNER, "test", new ServerHost.AllowEverything());
			server.UsePasswordVerifier(ServerHost.OWNER, new ServerHost.AnyUserPassword());
			server.ConfigureChannels(channels => channels.AddSubsystem(ServerHost.OWNER, subsystem));

			return server;
		}

		async Task<IReadOnlyList<ISshPathPolicy>> GivenAsync(QueueListener listener, PolicySubsystem subsystem)
		{
			await using ClientPeer client = await ClientPeer.LoginAsync(listener.Connect(), Token);
			await using ISshChannel channel = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
			Assert.True(await channel.SendRequestAsync(SshSessionRequests.Subsystem(PolicySubsystem.NAME), Token));

			return await subsystem.Given.Task.WaitAsync(Token);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SERVER-025")]
	public async Task SessionEnvironment_ThatWasRemoved_GivesNothing(bool removed)
	{
		SessionHandlers handlers = new();
		await using ServerHost host = await HandlerHost.StartAsync(Token, handlers, configure: builder =>
		{
			builder.AddSessionEnvironment(ServerHost.OWNER, "test", new Variables());

			if (removed)
			{
				builder.RemoveSessionEnvironment(ServerHost.OWNER, "test");
			}
		});
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		await using ISshChannel channel = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);

		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));

		Assert.Equal(!removed, Assert.Single(handlers.Started).Session.Environment.ContainsKey("GIVEN"));
	}

	[Theory]
	[InlineData(SshFeatureSeams.CHANNEL_HANDLER)]
	[InlineData(SshFeatureSeams.CHANNEL_REQUEST_HANDLER)]
	[InlineData(SshFeatureSeams.GLOBAL_REQUEST_HANDLER)]
	[InlineData(SshFeatureSeams.SUBSYSTEM)]
	[Trait("Case", "TC-SERVER-025")]
	public async Task Start_WithTwoHandlersOfOneName_Fails(string seam)
	{
		await using ServerHost host = new(builder =>
		{
			// Registered past the verbs, which would keep the second one out.
			for (int i = 0; i < 2; i++)
			{
				_ = seam switch
				{
					SshFeatureSeams.CHANNEL_HANDLER => builder.Services.AddSingleton<ISshChannelHandler>(new Named()),
					SshFeatureSeams.CHANNEL_REQUEST_HANDLER => builder.Services.AddSingleton<ISshChannelRequestHandler>(new Named()),
					SshFeatureSeams.GLOBAL_REQUEST_HANDLER => builder.Services.AddSingleton<ISshGlobalRequestHandler>(new Named()),
					_ => builder.Services.AddSingleton<ISshSubsystem>(new Named()),
				};
			}
		});

		OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartServicesAsync(Token));

		Assert.Contains(error.Failures, text => text.Contains($"'{seam}'", StringComparison.Ordinal));
	}

	// A server applies no carrier layer yet, so one that is registered would be left out without a word: a PROXY layer
	// would leave the lists and the lockout looking at the relay, a TLS layer the traffic as it arrives.
	[Theory]
	[InlineData("instance")]
	[InlineData("factory")]
	[InlineData("shared")]
	[InlineData("container")]
	[Trait("Case", "TC-SERVER-025")]
	public async Task Start_WithACarrierLayerForTheServer_Fails(string registered)
	{
		await using ServerHost host = new(builder => _ = registered switch
		{
			"instance" => builder.ConfigureTransport(static transport => transport.AddCarrierLayer(ServerHost.OWNER, "layer", new Layer())).Services,
			"factory" => builder.ConfigureTransport(static transport => transport.AddCarrierLayer(ServerHost.OWNER, "layer", static _ => new Layer())).Services,
			// The unnamed server and the unnamed SSH builder share what is registered.
			"shared" => builder.Services.AddSsh().ConfigureTransport(static transport => transport.AddCarrierLayer(ServerHost.OWNER, "layer", new Layer())).Services,
			_ => builder.Services.AddSingleton<ISshCarrierLayer>(new Layer()),
		});

		OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartServicesAsync(Token));

		Assert.Contains(error.Failures, static text => text.Contains($"'{SshFeatureSeams.CARRIER_LAYER}'", StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-SERVER-025")]
	public async Task Start_WithACarrierLayerThatIsRemovedOrAnothers_Serves()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token, configure: static builder =>
		{
			builder.ConfigureTransport(static transport =>
			{
				transport.AddCarrierLayer(ServerHost.OWNER, "layer", new Layer());
				transport.RemoveCarrierLayer(ServerHost.OWNER, "layer");
			});
			builder.Services.AddSsh("other").ConfigureTransport(static transport => transport.AddCarrierLayer(ServerHost.OWNER, "layer", new Layer()));
		});

		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SERVER-004")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server owns the end it is handed and the handshake the other.")]
	public async Task Stop_WithAListenerThatDoesNotEnd_ReturnsOnceTheStopTokenIsCancelled(bool closeHangs)
	{
		DeafListener listener = new(closeHangs);
		await using ServerHost host = new(builder => builder.UseListener(ServerHost.OWNER, listener));
		await host.StartServicesAsync(Token);
		await listener.Accepting.WaitAsync(Token);
		using CancellationTokenSource drain = new();

		Task stop = host.StopServicesAsync(drain.Token);
		// Longer than the moment a stop gives past the drain: until then it waits for the listener.
		await Task.Delay(1500, Token);
		Assert.False(stop.IsCompleted);
		await drain.CancelAsync();

		await stop.WaitAsync(Token);

		// What the listener still hands out is closed unserved.
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		listener.HandOut(server);
		await Assert.ThrowsAnyAsync<SshException>(() => ClientPeer.HandshakeAsync(client, Token));
		Assert.Empty(host.Connections.List());
	}

	private sealed class Variables : ISshSessionEnvironmentSource
	{
		public ValueTask<IReadOnlyDictionary<string, string>> GetVariablesAsync(ISshServerSession session, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>(StringComparer.Ordinal) { ["GIVEN"] = "value" });
	}

	private sealed class AllowPaths : ISshPathPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);
	}

	/// <summary>Keeps the path policies its request names.</summary>
	private sealed class PolicySubsystem : ISshSubsystem
	{
		public const string NAME = "policies@tests.invalid";

		public TaskCompletionSource<IReadOnlyList<ISshPathPolicy>> Given { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public string Name => NAME;

		public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			Given.TrySetResult(((ISshServerSubsystemRequest)request).PathPolicies);
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private sealed class Layer : ISshCarrierLayer
	{
		public ValueTask<ISshCarrier> AcceptAsync(ISshCarrier inner, CancellationToken cancellationToken = default) => ValueTask.FromResult(inner);
	}

	// One name for every kind of handler.
	private sealed class Named : ISshChannelHandler, ISshChannelRequestHandler, ISshGlobalRequestHandler, ISshSubsystem
	{
		private const string NAME = "twice@tests.invalid";

		public string ChannelType => NAME;

		public string RequestName => NAME;

		public string Name => NAME;

		public ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshRequestReply(Succeeded: false, Data: default));

		public ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
	}

	// Watches no token, and may hang where it is closed too.
	private sealed class DeafListener(bool closeHangs) : ISshServerListenerFactory, ISshServerListener
	{
		private readonly TaskCompletionSource _accepting = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource<ISshCarrier> _next = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public System.Net.EndPoint? LocalEndPoint => null;

		public Task Accepting => _accepting.Task;

		public void HandOut(ISshCarrier carrier) => _next.TrySetResult(carrier);

		public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult<ISshServerListener>(this);

		public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
		{
			_accepting.TrySetResult();

			return await _next.Task.ConfigureAwait(false);
		}

		public ValueTask DisposeAsync() => closeHangs ? new ValueTask(new TaskCompletionSource().Task) : ValueTask.CompletedTask;
	}
}
