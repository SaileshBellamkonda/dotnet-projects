// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Capabilities;
using GoldBull.NetTiller.Core.Endpoints;
using GoldBull.NetTiller.Testing.Contracts;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; the SSH package implements it.

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The evidence that the neutral channel contract reaches an SSH connection without the consumer referencing the SSH package: a connection without a shell, as a file channel opens it, carries
/// commands through <see cref="IDeviceChannelProvider"/>.
/// </summary>
/// <remarks>
/// <para>
/// The arrangement selects SSH and pins the key of the server, which only a host does. <c>ConsumeAsync</c>, which plays a sibling protocol package, uses types of Core only: the lookup of the
/// capability provider, the context of the lease and the channel.
/// </para>
/// </remarks>
[Collection(SshExclusiveCollection.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceChannelProofTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Verifies that a command runs over a connection without a shell and reports its output and exit status.</summary>
	[Fact]
	public async Task ShelllessConnection_RunsACommand_ThroughCoreTypesOnly()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using ServiceProvider services = Host(server, maxChannels: 2);
		await using IDeviceTransport transport = await ConnectWithoutShellAsync(services, server);

		(string output, DeviceChannelExit exit) = await ConsumeAsync(services, new ContractCapabilityContext(transport), "echo ok");

		Assert.Equal("ok\n", output);
		Assert.Equal(0, exit.Status);
		Assert.Equal(0, server.ShellsOpened);
		Assert.Equal(["echo ok"], server.ExecRequests);
	}

	/// <summary>Verifies that two channels take the whole budget of the one connection, so a third is refused before anything is sent, and that no second connection is opened.</summary>
	[Fact]
	public async Task Channels_ShareTheBudgetOfTheOneConnection()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using ServiceProvider services = Host(server, maxChannels: 2);
		await using IDeviceTransport transport = await ConnectWithoutShellAsync(services, server);
		IDeviceChannelProvider channels = await ProviderOfAsync(services, new ContractCapabilityContext(transport));
		await using IDeviceChannel first = await channels.OpenAsync(DeviceChannelRequest.ForCommand("cat"), Ct);
		await using IDeviceChannel second = await channels.OpenAsync(DeviceChannelRequest.ForCommand("cat"), Ct);
		int requests = server.ChannelRequests;

		_ = await Assert.ThrowsAsync<DeviceBusyException>(async () => await channels.OpenAsync(DeviceChannelRequest.ForCommand("echo third"), Ct));

		Assert.Equal(requests, server.ChannelRequests);
		Assert.Equal(1, server.AcceptedConnections);
	}

	private static ServiceProvider Host(CarrierServer server, int maxChannels)
	{
		ServiceCollection collection = new();
		_ = collection.AddNetTillerWithDefaultDrivers().UseSshProtocol(options =>
		{
			options.HostKeyFingerprints[CarrierServer.HOST] = server.FingerprintSha256;
			options.MaxConcurrentChannels = maxChannels;
		});
		return collection.BuildServiceProvider();
	}

	// What the file channel of Core does: the transport factory of the protocol, asked for a connection without a shell.
	private static ValueTask<IDeviceTransport> ConnectWithoutShellAsync(IServiceProvider services, CarrierServer server) =>
		services.GetRequiredService<IDeviceTransportFactory>().CreateAsync(
			new DeviceTransportRequest
			{
				Host = CarrierServer.HOST,
				Port = server.Port,
				DeviceType = "linux",
				Username = CarrierServerOptions.DEFAULT_USER,
				Password = CarrierServerOptions.DEFAULT_PASSWORD,
				ConnectionTimeout = TimeSpan.FromSeconds(20),
				SessionCloseTimeout = TimeSpan.FromSeconds(10),
				OpenShell = false,
			},
			Ct);

	private static async Task<IDeviceChannelProvider> ProviderOfAsync(IServiceProvider services, DeviceCapabilityContext lease)
	{
		foreach (IDeviceCapabilityProvider<IDeviceChannelProvider> candidate in services.GetServices<IDeviceCapabilityProvider<IDeviceChannelProvider>>())
		{
			if (await candidate.TryProvideAsync(lease, Ct) is { } provider)
			{
				return provider;
			}
		}

		throw new InvalidOperationException("No package offers a channel provider for this connection.");
	}

	private static async Task<(string Output, DeviceChannelExit Exit)> ConsumeAsync(IServiceProvider services, DeviceCapabilityContext lease, string command)
	{
		IDeviceChannelProvider channels = await ProviderOfAsync(services, lease);
		await using IDeviceChannel channel = await channels.OpenAsync(DeviceChannelRequest.ForCommand(command), Ct);
		using StreamReader reader = new(channel.Stream);
		string output = await reader.ReadToEndAsync(Ct);
		return (output, await channel.WaitForExitAsync(Ct));
	}
}
