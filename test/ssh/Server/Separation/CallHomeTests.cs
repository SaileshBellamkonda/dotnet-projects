// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: RFC 8071 sections 1.4 and 4.1.

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

using GoldBull.Ssh.Carriers.CallHome;
using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Features;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>A separated server that opens the connection to its client.</summary>
/// <remarks>Specification: RFC 8071 sections 1.4 and 4.1.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CallHomeTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>TC-OPERATIONS-007: a client logs in over the connection a separated server opened, and it is kept.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-OPERATIONS-007")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client owns the carrier.")]
	public async Task CallHome_SeparatedServer_LogsTheClientInAndCallsAgain()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			Assert.Skip("Linux and Windows.");
			return;
		}

		// The side of the client, which listens.
		using TcpListener waiting = new(IPAddress.Loopback, 0);
		waiting.Start();
		await using ServerHost host = await ServerHost.StartAsync(Token, FrontEndHarness.Separate);
		TimeSpan keepalive = TimeSpan.FromMilliseconds(200);
		SshCallHomeCallerOptions options = new()
		{
			Host = "127.0.0.1",
			Port = ((IPEndPoint)waiting.LocalEndpoint).Port,
			KeepaliveInterval = keepalive,
			MaximumMissedKeepalives = 2,
			ReconnectDelay = TimeSpan.FromMilliseconds(100),
		};
		await using SshCallHomeCaller caller = new(options, host.CarrierServer.ServeAsync, new SshTcpSocketCarrierConnector());
		await caller.StartAsync(Token);
		await using ServiceProvider services = ClientServices();

		ISshConnection client = await LoginAsync(services, waiting);
		ISshChannel channel = await client.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Command(TestCommands.WAIT), Token));
		Assert.Single(host.Connections.List());

		// Several keepalives went by; a caller whose requests were not answered would have left by now.
		await Task.Delay(keepalive * 6, Token);
		Assert.False(client.Closed.IsCompleted);

		await client.DisposeAsync();
		await using ISshConnection again = await LoginAsync(services, waiting);
		Assert.False(again.Closed.IsCompleted);
		await caller.StopAsync(Token);
		await again.Closed.WaitAsync(Token);
	}

	private static ServiceProvider ClientServices()
	{
		ServiceCollection services = new();
		_ = services.AddSshClient();

		return services.BuildServiceProvider();
	}

	private static async Task<ISshConnection> LoginAsync(ServiceProvider services, TcpListener waiting)
	{
		Socket accepted = await waiting.AcceptSocketAsync(Token);
		SshConnectionIdentity identity = new()
		{
			HostName = "server.example",
			Port = 22,
			UserName = ClientPeer.USER,
			Credentials = new SshCredentialSet { Methods = [new SshPasswordAuthenticationMethod(new Password())] },
			HostTrust = new SshHostTrust { Verifier = new Trusting() },
			CarrierConnector = new Accepted(accepted),
		};

		return await services.GetRequiredService<ISshClient>().ConnectAsync(identity, Token);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client owns the carrier.")]
	private sealed class Accepted(Socket socket) : ISshCarrierConnector
	{
		public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshCarrier>(new SshTcpServerListener.SshTcpCarrier(socket));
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
}
