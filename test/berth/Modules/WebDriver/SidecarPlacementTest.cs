#nullable enable

using System.Linq;
using System.Reflection;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Berth.Modules.WebDriver;

public sealed class SidecarPlacementTest
{
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void RecordingContainerFollowsTheBuilder()
	{
		var runtime = SidecarInspection.RuntimeOf(new ContainerBuilder(CommonImages.Alpine).Build());

		var container = new WebDriverBuilder("selenium/standalone-chrome:110.0")
			.WithRecording()
			.WithRuntime(runtime)
			.WithPauseSupport()
			.WithCleanUp(false)
			.WithLogger(NullLogger.Instance)
			.Build();

		var configuration = SidecarInspection.ConfigurationOf(container);
		// The recording is asked for before the settings below, and takes them all the same.
		var recording = (IContainer)typeof(WebDriverContainer)
			.GetField("_ffmpegContainer", BindingFlags.Instance | BindingFlags.NonPublic)!
			.GetValue(container)!;
		var sidecar = SidecarInspection.ConfigurationOf(recording);
		Assert.Equal(runtime, sidecar.Runtime);
		Assert.True(sidecar.PauseSupport);
		Assert.Equal(Guid.Empty, sidecar.SessionId);
		Assert.Same(NullLogger.Instance, sidecar.Logger);
		Assert.Same(Assert.Single(configuration.Networks), Assert.Single(sidecar.Networks));

		var network = SidecarInspection.ConfigurationOf(Assert.Single(configuration.Networks));
		Assert.Equal(runtime, network.Runtime);
		Assert.Equal(Guid.Empty, network.SessionId);
		Assert.Same(NullLogger.Instance, network.Logger);
	}
}
