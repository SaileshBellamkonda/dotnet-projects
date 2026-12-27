// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>A client logs in to a separated server and runs a command through a network process.</summary>
/// <remarks>
/// <para>The network processes are the separation test host.</para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServeTests
{
	private const string HOST = "GoldBull.Ssh.SeparationHost";
	private const string USER = "alice";
	private const string COMMAND = "carried there and back";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>TC-SEPARATION-040: a carrier that is no socket is relayed to the network process.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-SEPARATION-040")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The signer owns the key it is given.")]
	public async Task Connection_OverACarrier_RunsACommand()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			Assert.Skip("Linux and Windows.");
			return;
		}

		using SshEcdsaPrivateKey userKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		MemoryKeyStore authorized = new MemoryKeyStore().With(USER, userKey.PublicKey);
		await using ServerHost host = new(builder =>
		{
			Separate(builder.WithKeys(authorized));
			builder.Services.Configure<SshServerOptions>(static options => options.PumpInProcessCarriers = true);
		});
		await host.StartServicesAsync(Token);
		MemoryKnownHosts known = new(new SshKnownHost { HostName = "server.example", Port = 22, Kind = SshKnownHostKind.Trusted, Key = host.HostKey });
		await using StoreClient client = new(host.Listener, known);
		await using ISshConnection connection = await client.ConnectAsync(
			USER,
			new SshCredentialSet { Methods = [new SshPublicKeyAuthenticationMethod(userKey)] },
			Token);

		Assert.Equal(COMMAND, await RunAsync(connection));
	}

	/// <summary>TC-SEPARATION-041: an accepted socket is handed to the network process.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-SEPARATION-041")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The signer owns the key it is given.")]
	public async Task Connection_OverAnAcceptedSocket_RunsACommand()
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			Assert.Skip("Linux and Windows.");
			return;
		}

		using SshEcdsaPrivateKey userKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		MemoryKeyStore authorized = new MemoryKeyStore().With(USER, userKey.PublicKey);
		SshServerListenOptions listen = new() { Port = 0 };
		listen.Addresses.Add(IPAddress.Loopback.ToString());
		Kept listener = new(new SshTcpServerListenerFactory(listen));
		await using ServerHost host = new(builder =>
		{
			Separate(builder.WithKeys(authorized));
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
				UserName = USER,
				Credentials = new SshCredentialSet { Methods = [new SshPublicKeyAuthenticationMethod(userKey)] },
			},
			Token);

		Assert.Equal(COMMAND, await RunAsync(connection));
	}

	private static void Separate(ISshServerBuilder builder) => builder.Services.Configure<SshServerSeparationOptions>(options =>
	{
		options.Enabled = true;
		options.KeepsIdentity = true;
		options.Command = new SshNetworkCommand(Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? HOST + ".exe" : HOST), []);
	});

	// The test command writes its command line back and ends.
	private static async Task<string> RunAsync(ISshConnection connection)
	{
		await using ISshChannel session = await connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);
		Assert.True(await session.SendRequestAsync(SshSessionRequests.Command(COMMAND), Token));
		using MemoryStream output = new();
		await session.Stream.CopyToAsync(output, Token);

		return Encoding.UTF8.GetString(output.ToArray());
	}

	private sealed class Kept(ISshServerListenerFactory inner) : ISshServerListenerFactory
	{
		public EndPoint? LocalEndPoint { get; private set; }

		public async ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default)
		{
			ISshServerListener listening = await inner.ListenAsync(cancellationToken);
			LocalEndPoint = listening.LocalEndPoint;

			return listening;
		}
	}
}
