#nullable enable

using System.Linq;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Berth.Modules.ServiceBus;

public sealed class SidecarPlacementTest
{
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void DatabaseContainerFollowsTheBuilder()
	{
		var runtime = SidecarInspection.RuntimeOf(new ContainerBuilder(CommonImages.Alpine).Build());

		var container = new ServiceBusBuilder("mcr.microsoft.com/azure-messaging/servicebus-emulator:latest")
			.WithAcceptLicenseAgreement(true)
			.WithRuntime(runtime)
			.WithPauseSupport()
			.WithCleanUp(false)
			.WithLogger(NullLogger.Instance)
			.Build();

		var configuration = SidecarInspection.ConfigurationOf(container);
		var sidecar = SidecarInspection.ConfigurationOf(Assert.Single(configuration.Containers));
		Assert.Equal(runtime, sidecar.Runtime);
		Assert.True(sidecar.PauseSupport);
		Assert.Equal(Guid.Empty, sidecar.SessionId);
		Assert.Same(NullLogger.Instance, sidecar.Logger);

		var network = SidecarInspection.ConfigurationOf(Assert.Single(configuration.Networks));
		Assert.Equal(runtime, network.Runtime);
		Assert.Equal(Guid.Empty, network.SessionId);
		Assert.Same(NullLogger.Instance, network.Logger);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void SidecarLeavesWslcWithAPrivilegedContainer()
	{
		var runtime = SidecarInspection.RuntimeOf(new ContainerBuilder(CommonImages.Alpine).Build());

		var container = new ServiceBusBuilder("mcr.microsoft.com/azure-messaging/servicebus-emulator:latest")
			.WithAcceptLicenseAgreement(true)
			.WithPrivileged(true)
			.Build();

		// Of the runtimes, only wslc moves such a container to another engine, and pause support moves the sidecar along.
		var sidecar = SidecarInspection.ConfigurationOf(Assert.Single(SidecarInspection.ConfigurationOf(container).Containers));
		Assert.Equal(runtime == "wslc", sidecar.PauseSupport == true);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void SidecarOfTheUserStaysAsBuilt()
	{
		var network = new NetworkBuilder().Build();
		var sidecar = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04").WithNetwork(network).Build();

		var container = new ServiceBusBuilder("mcr.microsoft.com/azure-messaging/servicebus-emulator:latest")
			.WithAcceptLicenseAgreement(true)
			.WithMsSqlContainer(network, sidecar, "sidecar")
			.WithPauseSupport()
			.Build();

		Assert.Same(sidecar, Assert.Single(SidecarInspection.ConfigurationOf(container).Containers));
		Assert.NotEqual(true, SidecarInspection.ConfigurationOf(sidecar).PauseSupport);
	}
}
