#nullable enable

namespace GoldBull.Berth.Tests;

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

		await using var network = new NetworkBuilder()
			.Build();

		await using var target = new ContainerBuilder(CommonImages.Alpine)
			.WithEntrypoint(CommonCommands.SleepInfinity)
			.WithNetwork(network)
			.WithName(name)
			.Build();

		await using var source = new ContainerBuilder(CommonImages.Alpine)
			.WithEntrypoint(CommonCommands.SleepInfinity)
			.WithNetwork(network)
			.Build();

		await target.StartAsync(TestContext.Current.CancellationToken);
		await source.StartAsync(TestContext.Current.CancellationToken);

		ExecResult result = await source.ExecAsync(["ping", "-c", "1", name], TestContext.Current.CancellationToken);

		Assert.Equal(0, result.ExitCode);
	}
}
