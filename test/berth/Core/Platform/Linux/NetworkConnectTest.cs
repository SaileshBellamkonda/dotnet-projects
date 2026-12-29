// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Platform.Linux;

public sealed class NetworkConnectTest
{
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ConnectsRunningContainerToExistingNetworks()
	{
		RuntimeSkips.IfNoNetworkConnect();

		// Given
		await using INetwork networkByName = new NetworkBuilder()
			.Build();

		await using INetwork networkByReference = new NetworkBuilder()
			.Build();

		await using IContainer container = new ContainerBuilder(CommonImages.Alpine)
			.WithCommand(CommonCommands.SleepInfinity)
			.Build();

		await networkByName.CreateAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		await networkByReference.CreateAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		await container.StartAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		IContainerRuntime runtime = RuntimeProvider.Get(null);

		// When
		await container.ConnectAsync(networkByName.Name, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		await container.ConnectAsync(networkByReference, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		ContainerInspectResponse response = await runtime.Containers.InspectAsync(container.Id, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Contains(networkByName.Name, response.NetworkSettings!.Networks!.Keys);
		Assert.Contains(networkByReference.Name, response.NetworkSettings.Networks.Keys);
	}
}
