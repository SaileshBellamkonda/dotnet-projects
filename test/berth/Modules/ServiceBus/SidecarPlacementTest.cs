using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Berth.Modules.ServiceBus;

public sealed class SidecarPlacementTest
{
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void DatabaseContainerFollowsTheBuilder()
	{
		string runtime = SidecarInspection.RuntimeOf(new ContainerBuilder(CommonImages.Alpine).Build());

		// Version 1.0.0, published on 2026-07-01.
		ServiceBusContainer container = new ServiceBusBuilder("mcr.microsoft.com/azure-messaging/servicebus-emulator:latest@sha256:5a96d893b245031740f7d46e0fe5ff282d24b78c4b7d761dd57590f3f010a9b3")
			.WithAcceptLicenseAgreement(true)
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
	public void SidecarLeavesWslcWithAPrivilegedContainer()
	{
		string runtime = SidecarInspection.RuntimeOf(new ContainerBuilder(CommonImages.Alpine).Build());

		// Version 1.0.0, published on 2026-07-01.
		ServiceBusContainer container = new ServiceBusBuilder("mcr.microsoft.com/azure-messaging/servicebus-emulator:latest@sha256:5a96d893b245031740f7d46e0fe5ff282d24b78c4b7d761dd57590f3f010a9b3")
			.WithAcceptLicenseAgreement(true)
			.WithPrivileged(true)
			.Build();

		// Of the runtimes, only wslc moves such a container to another engine, and pause support moves the sidecar along.
		IContainerConfiguration sidecar = SidecarInspection.ConfigurationOf(Assert.Single(SidecarInspection.ConfigurationOf(container).Containers));
		Assert.Equal(runtime == "wslc", sidecar.PauseSupport == true);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void SidecarOfTheUserStaysAsBuilt()
	{
		INetwork network = new NetworkBuilder().Build();
		MsSqlContainer sidecar = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04@sha256:c1aa8afe9b06eab64c9774a4802dcd032205d1be785b1fd51e1c0151e7586b74").WithNetwork(network).Build();

		// Version 1.0.0, published on 2026-07-01.
		ServiceBusContainer container = new ServiceBusBuilder("mcr.microsoft.com/azure-messaging/servicebus-emulator:latest@sha256:5a96d893b245031740f7d46e0fe5ff282d24b78c4b7d761dd57590f3f010a9b3")
			.WithAcceptLicenseAgreement(true)
			.WithMsSqlContainer(network, sidecar, "sidecar")
			.WithPauseSupport()
			.Build();

		Assert.Same(sidecar, Assert.Single(SidecarInspection.ConfigurationOf(container).Containers));
		Assert.NotEqual(true, SidecarInspection.ConfigurationOf(sidecar).PauseSupport);
	}
}
