using GoldBull.ContainerRuntimes.Docker;
using GoldBull.ContainerRuntimes.Nerdctl;

namespace GoldBull.Berth.Runtimes.Selection;

/// <summary>
/// What the client of Berth does differently with, or says about, a runtime of the library.
/// </summary>
public sealed class ClientOnRuntimeTest
{
	/// <summary>
	/// While host ports are forwarded, a container on its own networks gets the default network at its creation, since it
	/// cannot be connected later. Another runtime connects it afterwards and leaves the creation as it is.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ForwardingNetworkIsGivenAtCreation()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success("id"));
		NerdctlRuntime runtime = new(runner);
		CreateContainerParameters parameters = Create("net");
		CreateContainerParameters others = Create("net");
		CreateContainerParameters alone = Create();

		DockerContainerOperations.AddForwardingNetwork(parameters, runtime, isPortForwardingRunning: true);
		DockerContainerOperations.AddForwardingNetwork(others, new DockerRuntime(runner), isPortForwardingRunning: true);
		DockerContainerOperations.AddForwardingNetwork(alone, runtime, isPortForwardingRunning: true);
		_ = await runtime.Containers.CreateAsync(parameters, TestContext.Current.CancellationToken);

		Assert.Equal(["create", "--pull", "never", "--network", "net", "--network", "bridge", "alpine"], Assert.Single(runner.Commands).Arguments);
		Assert.Equal(["net"], others.NetworkingConfig!.EndpointsConfig!.Keys);
		Assert.Empty(alone.NetworkingConfig!.EndpointsConfig!);
	}

	/// <summary>
	/// The user and password of the engine address do not reach the log.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task RuntimeInformationOmitsTheUserOfTheAddress()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success(Recorded.Text("info.json")), FakeCliRunner.Success(Recorded.Text("version.json")));
		FakeLogger logger = new();

		await new DockerSystemOperations(new DockerRuntime(runner, _ => "tcp://admin:hunter2@engine:2376"), logger).LogContainerRuntimeInfoAsync(TestContext.Current.CancellationToken);

		string message = logger.LatestRecord.Message;
		Assert.Contains("tcp://engine:2376", message, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", message, StringComparison.Ordinal);
		Assert.DoesNotContain("admin", message, StringComparison.Ordinal);
	}

	private static CreateContainerParameters Create(params string[] networks)
		=> new()
		{
			Image = "alpine",
			NetworkingConfig = new() { EndpointsConfig = networks.ToDictionary(static network => network, static _ => new EndpointSettings()) },
		};
}
