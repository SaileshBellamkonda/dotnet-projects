using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Berth.Modules.EventHubs;

public sealed class SidecarPlacementTest
{
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void AzuriteContainerFollowsTheBuilder()
	{
		string runtime = SidecarInspection.RuntimeOf(new ContainerBuilder(CommonImages.Alpine).Build());

		// Version 1.0.0, published on 2026-06-30.
		EventHubsContainer container = new EventHubsBuilder("mcr.microsoft.com/azure-messaging/eventhubs-emulator:latest@sha256:be413f0d59541621879e6d197d73f64f3b3ac5fa45861641fdc1430252b8b44b")
			.WithAcceptLicenseAgreement(true)
			.WithConfigurationBuilder(EventHubsServiceConfiguration.Create().WithEntity("events", 1))
			.WithRuntime(runtime)
			.WithPauseSupport()
			.WithCleanUp(false)
			.WithLogger(NullLogger.Instance)
			.Build();

		IContainerConfiguration configuration = SidecarInspection.ConfigurationOf(container);
		IContainerConfiguration sidecar = SidecarInspection.ConfigurationOf(Assert.Single(configuration.Containers));
		Assert.Equal(runtime, sidecar.Runtime);
		Assert.True(sidecar.PauseSupport);
		Assert.Equal(Guid.Empty, sidecar.SessionId);
		Assert.Same(NullLogger.Instance, sidecar.Logger);

		INetworkConfiguration network = SidecarInspection.ConfigurationOf(Assert.Single(configuration.Networks));
		Assert.Equal(runtime, network.Runtime);
		Assert.Equal(Guid.Empty, network.SessionId);
		Assert.Same(NullLogger.Instance, network.Logger);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void SidecarOfTheUserStaysAsBuilt()
	{
		INetwork network = new NetworkBuilder().Build();
		AzuriteContainer sidecar = new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite:3.28.0@sha256:b2edf4c05060390f368fef3dde4b82981b7125c763a3c6fdeb16e74b20094375").WithNetwork(network).Build();

		// Version 1.0.0, published on 2026-06-30.
		EventHubsContainer container = new EventHubsBuilder("mcr.microsoft.com/azure-messaging/eventhubs-emulator:latest@sha256:be413f0d59541621879e6d197d73f64f3b3ac5fa45861641fdc1430252b8b44b")
			.WithAcceptLicenseAgreement(true)
			.WithConfigurationBuilder(EventHubsServiceConfiguration.Create().WithEntity("events", 1))
			.WithAzuriteContainer(network, sidecar, "sidecar")
			.WithPauseSupport()
			.Build();

		Assert.Same(sidecar, Assert.Single(SidecarInspection.ConfigurationOf(container).Containers));
		Assert.NotEqual(true, SidecarInspection.ConfigurationOf(sidecar).PauseSupport);
	}
}
