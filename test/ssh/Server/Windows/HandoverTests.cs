// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Runtime.Versioning;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Windows;

/// <summary>A client is handed to the network process, which carries a whole session.</summary>
/// <remarks>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("windows")]
public sealed class HandoverTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>TC-WINDOWS-007: an accepted socket is handed to the restricted process.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-WINDOWS-007")]
	public async Task Handover_AcceptedSocket_RunsACommand()
	{
		WindowsSupport.SkipUnlessSystem();

		using SshEcdsaPrivateKey userKey = FrontEndHarness.UserKey();
		MemoryKeyStore authorized = new MemoryKeyStore().With(FrontEndHarness.USER, userKey.PublicKey);
		SshServerListenOptions listen = new() { Port = 0 };
		listen.Addresses.Add(IPAddress.Loopback.ToString());
		KeptListener listener = new(new SshTcpServerListenerFactory(listen));
		await using ServerHost host = new(builder =>
		{
			Restrict(builder.WithKeys(authorized));
			builder.UseListener(ServerHost.OWNER, listener);
		});
		await host.StartServicesAsync(Token);
		int port = Assert.IsType<IPEndPoint>(listener.LocalEndPoint).Port;
		MemoryKnownHosts known = new(new SshKnownHost { HostName = "127.0.0.1", Port = port, Kind = SshKnownHostKind.Trusted, Key = host.HostKey });
		ServiceCollection services = new();
		services.AddSshClient().ConfigureAuthentication(authentication => authentication.UseKnownHostStore(ServerHost.OWNER, known));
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

		Assert.Equal(FrontEndHarness.COMMAND, await FrontEndHarness.RunAsync(connection, Token));
	}

	/// <summary>TC-WINDOWS-008: a carrier that is no socket is relayed to the restricted process over a pipe.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "WindowsSystem")]
	[Trait("Case", "TC-WINDOWS-008")]
	public async Task Handover_RelayedCarrier_RunsACommand()
	{
		WindowsSupport.SkipUnlessSystem();

		using SshEcdsaPrivateKey userKey = FrontEndHarness.UserKey();
		MemoryKeyStore authorized = new MemoryKeyStore().With(FrontEndHarness.USER, userKey.PublicKey);
		await using ServerHost host = new(builder =>
		{
			Restrict(builder.WithKeys(authorized));
			builder.Services.Configure<SshServerOptions>(static options => options.PumpInProcessCarriers = true);
		});
		await host.StartServicesAsync(Token);
		await using StoreClient client = FrontEndHarness.Client(host.Listener, host.HostKey);
		await using ISshConnection connection = await client.ConnectAsync(FrontEndHarness.USER, FrontEndHarness.Credentials(userKey), Token);

		Assert.Equal(FrontEndHarness.COMMAND, await FrontEndHarness.RunAsync(connection, Token));
	}

	// The real identity: SYSTEM, the restricted token and the start checks.
	private static void Restrict(ISshServerBuilder builder) => builder.Services.Configure<SshServerSeparationOptions>(static options =>
	{
		options.Enabled = true;
		options.Command = new SshNetworkCommand(WindowsSupport.Host, []);
	});
}

/// <summary>Keeps the address its listener got.</summary>
/// <remarks>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal sealed class KeptListener(ISshServerListenerFactory inner) : ISshServerListenerFactory
{
	public EndPoint? LocalEndPoint { get; private set; }

	public async ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default)
	{
		ISshServerListener listening = await inner.ListenAsync(cancellationToken);
		LocalEndPoint = listening.LocalEndPoint;

		return listening;
	}
}
