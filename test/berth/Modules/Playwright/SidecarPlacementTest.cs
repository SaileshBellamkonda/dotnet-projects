#nullable enable

using System.Linq;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Berth.Modules.Playwright;

public sealed class SidecarPlacementTest
{
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void NetworkFollowsTheBuilder()
	{
		var runtime = SidecarInspection.RuntimeOf(new ContainerBuilder(CommonImages.Alpine).Build());

		var container = new PlaywrightBuilder("mcr.microsoft.com/playwright:v1.55.1")
			.WithRuntime(runtime)
			.WithPauseSupport()
			.WithCleanUp(false)
			.WithLogger(NullLogger.Instance)
			.Build();

		var configuration = SidecarInspection.ConfigurationOf(container);

		var network = SidecarInspection.ConfigurationOf(Assert.Single(configuration.Networks));
		Assert.Equal(runtime, network.Runtime);
		Assert.Equal(Guid.Empty, network.SessionId);
		Assert.Same(NullLogger.Instance, network.Logger);
	}
}
