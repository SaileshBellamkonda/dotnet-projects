using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Berth.Modules.Playwright;

public sealed class SidecarPlacementTest
{
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void NetworkFollowsTheBuilder()
	{
		string runtime = SidecarInspection.RuntimeOf(new ContainerBuilder(CommonImages.Alpine).Build());

		PlaywrightContainer container = new PlaywrightBuilder("mcr.microsoft.com/playwright:v1.55.1@sha256:2f29369043d81d6d69a815ceb80760f55e85f5020371ad06a4d996f18503ad1c")
			.WithRuntime(runtime)
			.WithPauseSupport()
			.WithCleanUp(false)
			.WithLogger(NullLogger.Instance)
			.Build();

		IContainerConfiguration configuration = SidecarInspection.ConfigurationOf(container);

		INetworkConfiguration network = SidecarInspection.ConfigurationOf(Assert.Single(configuration.Networks));
		Assert.Equal(runtime, network.Runtime);
		Assert.Equal(Guid.Empty, network.SessionId);
		Assert.Same(NullLogger.Instance, network.Logger);
	}
}
