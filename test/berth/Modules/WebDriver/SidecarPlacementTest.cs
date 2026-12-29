using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Berth.Modules.WebDriver;

public sealed class SidecarPlacementTest
{
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void RecordingContainerFollowsTheBuilder()
	{
		string runtime = SidecarInspection.RuntimeOf(new ContainerBuilder(CommonImages.Alpine).Build());

		WebDriverContainer container = new WebDriverBuilder("selenium/standalone-chrome:110.0@sha256:67185e70f55740ebe1920b132169ad9904c3fd6115ade639e0fe231b1ec5d4f7")
			.WithRecording()
			.WithRuntime(runtime)
			.WithPauseSupport()
			.WithCleanUp(false)
			.WithLogger(NullLogger.Instance)
			.Build();

		IContainerConfiguration configuration = SidecarInspection.ConfigurationOf(container);
		// The recording is asked for before the settings below, and takes them all the same.
		IContainer recording = (IContainer)typeof(WebDriverContainer)
			.GetField("_ffmpegContainer", BindingFlags.Instance | BindingFlags.NonPublic)!
			.GetValue(container)!;
		IContainerConfiguration sidecar = SidecarInspection.ConfigurationOf(recording);
		Assert.Equal(runtime, sidecar.Runtime);
		Assert.True(sidecar.PauseSupport);
		Assert.Equal(Guid.Empty, sidecar.SessionId);
		Assert.Same(NullLogger.Instance, sidecar.Logger);
		Assert.Same(Assert.Single(configuration.Networks), Assert.Single(sidecar.Networks));

		INetworkConfiguration network = SidecarInspection.ConfigurationOf(Assert.Single(configuration.Networks));
		Assert.Equal(runtime, network.Runtime);
		Assert.Equal(Guid.Empty, network.SessionId);
		Assert.Same(NullLogger.Instance, network.Logger);
	}
}
