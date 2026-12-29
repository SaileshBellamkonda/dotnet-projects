#nullable enable

using System.Runtime.CompilerServices;

using GoldBull.Berth.Containers;
using GoldBull.Berth.Models;

namespace GoldBull.Berth.Modules.MongoDb;

public sealed class MongoDbStartupFailureTest
{
	// The image's entrypoint runs a temporary mongod, and shutting it down returns before the process has ended, so
	// the final one can find the port in use and exit with code 48.
	[Theory]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	[InlineData(null)]
	[InlineData("v5_0_32")]
	[InlineData("v4_4_30")]
	public async Task TheImageWaitsForItsTemporaryServerToExit(string? stage)
	{
		MongoDbContainer container = new MongoDbBuilder(stage is null ? TestSession.GetImageFromDockerfile() : TestSession.GetImageFromDockerfile(stage: stage))
			.Build();

		await using ConfiguredAsyncDisposable disposal = container.ConfigureAwait(true);

		await container.StartAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		(string stdout, string stderr) = await container.GetLogsAsync(ct: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Contains("The temporary mongod has exited.", stdout + stderr, StringComparison.Ordinal);
	}

	// The server stands for one that ends while the replica set is being set up, which the module does before its
	// readiness checks.
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task AContainerThatEndsDuringTheStartupIsReportedWithItsExitCodeAndLog()
	{
		MongoDbContainer container = new MongoDbBuilder(TestSession.GetImageFromDockerfile())
			.WithReplicaSet()
			.WithEntrypoint("/bin/sh", "-c", "echo the last words; sleep 3; exit 3")
			.Build();

		await using ConfiguredAsyncDisposable disposal = container.ConfigureAwait(true);

		ContainerNotRunningException exception = await Assert.ThrowsAsync<ContainerNotRunningException>(
				() => container.StartAsync(TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		Assert.Contains("exited with code 3.", exception.Message, StringComparison.Ordinal);
		Assert.Contains("the last words", exception.Message, StringComparison.Ordinal);
		Assert.IsType<DockerApiException>(exception.InnerException, exactMatch: false);
	}
}
