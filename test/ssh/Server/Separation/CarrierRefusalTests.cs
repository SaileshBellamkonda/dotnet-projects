// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>A separated server serves sockets and feed streams, and another carrier only where the application says so.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CarrierRefusalTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>TC-FRONTEND-001: a carrier a caller hands in is refused with the reason.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-FRONTEND-001")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The relay and the server dispose what they are given.")]
	public async Task HandedCarrier_WithoutTheSwitch_IsRefused()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			Assert.Skip("Linux and Windows.");
			return;
		}

		await using ServerHost host = new(FrontEndHarness.Separate);
		await host.StartServicesAsync(Token);
		await using QueueListener caller = new();
		await using InMemoryCarrier first = caller.Connect();
		await using InMemoryCarrier second = caller.Connect();

		InvalidOperationException relayed = await Assert.ThrowsAsync<InvalidOperationException>(
			async () => await host.CarrierRelay.RelayAsync(await caller.AcceptAsync(Token), Token));
		NotSupportedException served = await Assert.ThrowsAsync<NotSupportedException>(
			async () => await host.CarrierServer.ServeAsync(await caller.AcceptAsync(Token), Token));

		Assert.Contains(nameof(SshServerOptions.PumpInProcessCarriers), relayed.Message, StringComparison.Ordinal);
		Assert.Contains(nameof(ISshCarrierRelay), served.Message, StringComparison.Ordinal);
	}

	/// <summary>TC-FRONTEND-002: a listener's carrier that is no socket is closed.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-FRONTEND-002")]
	public async Task ListenedCarrier_ThatIsNoSocket_IsClosed()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			Assert.Skip("Linux and Windows.");
			return;
		}

		using SshEcdsaPrivateKey userKey = FrontEndHarness.UserKey();
		await using ServerHost host = new(builder => FrontEndHarness.Separate(builder.WithKeys(new MemoryKeyStore().With(FrontEndHarness.USER, userKey.PublicKey))));
		await host.StartServicesAsync(Token);
		await using StoreClient client = FrontEndHarness.Client(host.Listener, host.HostKey);

		_ = await Assert.ThrowsAnyAsync<SshException>(
			async () => await client.ConnectAsync(FrontEndHarness.USER, FrontEndHarness.Credentials(userKey), Token));
		Assert.Empty(host.Connections.List());
	}

	/// <summary>TC-FRONTEND-003: with the switch, a handed carrier is pumped into a network process until it is over.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-FRONTEND-003")]
	public async Task HandedCarrier_WithTheSwitch_IsServed()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			Assert.Skip("Linux and Windows.");
			return;
		}

		using SshEcdsaPrivateKey userKey = FrontEndHarness.UserKey();
		await using ServerHost host = new(builder =>
		{
			FrontEndHarness.Separate(builder.WithKeys(new MemoryKeyStore().With(FrontEndHarness.USER, userKey.PublicKey)));
			builder.Services.Configure<SshServerOptions>(static options => options.PumpInProcessCarriers = true);
		});
		await host.StartServicesAsync(Token);
		await using QueueListener caller = new();
		Task relaying = Task.Run(async () => await host.CarrierRelay.RelayAsync(await caller.AcceptAsync(Token), Token), Token);
		await using (StoreClient client = FrontEndHarness.Client(caller, host.HostKey))
		{
			await using ISshConnection connection = await client.ConnectAsync(FrontEndHarness.USER, FrontEndHarness.Credentials(userKey), Token);
			Assert.Equal(FrontEndHarness.COMMAND, await FrontEndHarness.RunAsync(connection, Token));
			Assert.False(relaying.IsCompleted);
		}

		await relaying.WaitAsync(TimeSpan.FromSeconds(30), Token);
	}

	/// <summary>TC-FRONTEND-004: a carrier layer would run in the server's process, so the server does not start.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-FRONTEND-004")]
	public async Task CarrierLayer_OfASeparatedServer_StopsTheStart()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			Assert.Skip("Linux and Windows.");
			return;
		}

		await using ServerHost host = new(builder =>
		{
			FrontEndHarness.Separate(builder);
			builder.Services.AddSingleton<ISshCarrierLayer>(new PassingLayer());
		});

		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(() => host.StartServicesAsync(Token));

		Assert.Contains("carrier layer", refused.Message, StringComparison.Ordinal);
	}

	/// <summary>TC-FRONTEND-005: a custom listener's carrier that is a socket is handed to the network process.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-FRONTEND-005")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes what it accepts.")]
	public async Task ListenedCarrier_ThatIsASocket_IsHandedOver()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			Assert.Skip("Linux and Windows.");
			return;
		}

		using SshEcdsaPrivateKey userKey = FrontEndHarness.UserKey();
		await using ServerHost host = new(builder => FrontEndHarness.Separate(builder.WithKeys(new MemoryKeyStore().With(FrontEndHarness.USER, userKey.PublicKey))));
		await host.StartServicesAsync(Token);
		using Socket listening = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		listening.Bind(new IPEndPoint(IPAddress.Loopback, 0));
		listening.Listen();
		Task handing = Task.Run(async () => host.Listener.Hand(new SocketedCarrier(await listening.AcceptAsync(Token))), Token);
		int port = ((IPEndPoint)listening.LocalEndPoint!).Port;
		ServiceCollection services = new();
		ISshClientBuilder builder = services.AddSshClient();
		builder.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(ServerHost.OWNER, new MemoryKnownHosts(
			new SshKnownHost { HostName = "127.0.0.1", Port = port, Kind = SshKnownHostKind.Trusted, Key = host.HostKey })));
		await using ServiceProvider provider = services.BuildServiceProvider();

		await using ISshConnection connection = await provider.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = "127.0.0.1",
				Port = port,
				UserName = FrontEndHarness.USER,
				Credentials = FrontEndHarness.Credentials(userKey),
			},
			Token);

		await handing;
		Assert.Equal(FrontEndHarness.COMMAND, await FrontEndHarness.RunAsync(connection, Token));
	}

	/// <summary>TC-FRONTEND-006: the feed is for a separated server only.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-FRONTEND-006")]
	public async Task Feed_OfAServerThatIsNotSeparated_StopsTheStart()
	{
		if ((!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows()) || ServerAuthorities.UnderTest != ServerAuthorityKind.InProcess)
		{
			Assert.Skip("Linux and Windows, and a server in one process.");
			return;
		}

		await using ServerHost host = new(builder => builder.UseListener(
			ServerHost.OWNER,
			new SshFrontEndFeedListenerFactory(new SshFrontEndFeedOptions
			{
				SocketPath = OperatingSystem.IsWindows() ? @"\\.\pipe\nowhere" : "/nowhere/feed",
				FrontEndAccount = "nobody",
			})));

		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(() => host.StartServicesAsync(Token));

		Assert.Contains("separated", refused.Message, StringComparison.Ordinal);
	}

	private sealed class PassingLayer : ISshCarrierLayer
	{
		public ValueTask<ISshCarrier> AcceptAsync(ISshCarrier inner, CancellationToken cancellationToken = default) => ValueTask.FromResult(inner);
	}

	private sealed class SocketedCarrier(Socket socket) : ISshSocketCarrier
	{
		private readonly NetworkStream _stream = new(socket, ownsSocket: true);

		public Socket Socket => socket;

		public Stream Stream => _stream;

		public EndPoint? RemoteEndPoint => socket.RemoteEndPoint;

		public EndPoint? LocalEndPoint => socket.LocalEndPoint;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
		{
			socket.Shutdown(SocketShutdown.Send);

			return ValueTask.CompletedTask;
		}

		public ValueTask DisposeAsync() => _stream.DisposeAsync();
	}
}
