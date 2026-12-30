// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.MongoDb;

public sealed class MongoDbReplicaSetReuseTest : IAsyncLifetime
{
	private readonly string _labelKey = Guid.NewGuid().ToString("D");

	private readonly string _labelValue = Guid.NewGuid().ToString("D");

	private readonly List<MongoDbContainer> _containers = [];

	public async ValueTask InitializeAsync()
	{
		for (int _ = 0; _ < 3; _++)
		{
			MongoDbContainer container = new MongoDbBuilder(TestSession.GetImageFromDockerfile())
				.WithReplicaSet()
				.WithLabel(_labelKey, _labelValue)
				.WithReuse(true)
				.Build();

			await container.StartAsync()
				.ConfigureAwait(false);

			_containers.Add(container);
		}
	}

	public async ValueTask DisposeAsync() => await Task.WhenAll(_containers
			.Take(1)
			.Select(container =>
			{
				// We do not want to leak resources, but `WithCleanUp(true)` cannot be used
				// alongside `WithReuse(true)`. As a workaround, we set the `SessionId` using
				// reflection afterward to delete the container.
				container.AsDynamic()._configuration.SessionId = ResourceCleanup.DefaultSessionId;
				return container.DisposeAsync().AsTask();
			}))
			.ConfigureAwait(false);

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ReusesSameContainerAcrossMultipleStarts()
	{
		// Given
		const string scriptContent = "rs.status().ok;";

		MongoDbContainer mongoDbContainer = _containers[^1];

		// When
		ExecResult execResult = await mongoDbContainer.ExecScriptAsync(scriptContent, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.True(0L.Equals(execResult.ExitCode), execResult.Stderr);
		Assert.Empty(execResult.Stderr);
		Assert.Single(_containers.Select(container => container.Id).Distinct());
	}
}
