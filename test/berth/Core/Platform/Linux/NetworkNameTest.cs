namespace GoldBull.Berth.Platform.Linux;

/// <summary>
/// Containers of a network find each other by name, which a runtime without network aliases still has to offer.
/// </summary>
[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
public sealed class NetworkNameTest
{
	[Fact]
	public async Task ContainersReachEachOtherByName()
	{
		string name = "berth-" + Guid.NewGuid().ToString("N");

		await using INetwork network = new NetworkBuilder()
			.Build();

		await using IContainer target = new ContainerBuilder(CommonImages.Alpine)
			.WithEntrypoint(CommonCommands.SleepInfinity)
			.WithNetwork(network)
			.WithName(name)
			.Build();

		await using IContainer source = new ContainerBuilder(CommonImages.Alpine)
			.WithEntrypoint(CommonCommands.SleepInfinity)
			.WithNetwork(network)
			.Build();

		await target.StartAsync(TestContext.Current.CancellationToken);
		await source.StartAsync(TestContext.Current.CancellationToken);

		ExecResult result = await source.ExecAsync(["ping", "-c", "1", name], TestContext.Current.CancellationToken);

		ExecResult hosts = await source.ExecAsync(["cat", "/etc/hosts"], TestContext.Current.CancellationToken);

		// The output tells a name that does not resolve from a host that does not answer.
		Assert.True(result.ExitCode == 0, $"ping {name}: {result.Stdout}{result.Stderr}\n/etc/hosts of the caller:\n{hosts.Stdout}");
	}
}
