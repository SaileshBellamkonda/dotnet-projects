// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests;

public sealed class PauseUnpauseTest : IAsyncLifetime
{
	private readonly IContainer _container = new ContainerBuilder(CommonImages.Alpine)
		.WithCommand(CommonCommands.SleepInfinity)
		.WithPauseSupport()
		.Build();

	public async ValueTask InitializeAsync()
	{
		RuntimeSkips.IfNoPause();

		await _container.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _container.DisposeAsync();
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task PausesAndUnpausesContainerSuccessfully()
	{
		await _container.PauseAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		Assert.Equal(TestcontainersStates.Paused, _container.State);

		await _container.UnpauseAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		Assert.Equal(TestcontainersStates.Running, _container.State);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public Task UnpausingRunningContainerThrowsDockerApiException()
	{
		return Assert.ThrowsAsync<DockerApiException>(() => _container.UnpauseAsync(TestContext.Current.CancellationToken));
	}
}
