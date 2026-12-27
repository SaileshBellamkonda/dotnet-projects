// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.RavenDb;

// Explicit, so that nothing starts the image unasked: using it accepts the license agreement of RavenDB.
public sealed class RavenDbContainerTest : IAsyncLifetime
{
	private readonly RavenDbContainer _ravenDbContainer = new RavenDbBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync()
	{
		await _ravenDbContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _ravenDbContainer.DisposeAsync();
	}

	[Fact(Explicit = true)]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void GetBuildNumberOperationReturnsBuildNumber()
	{
		// Given
		using DocumentStore documentStore = new DocumentStore();
		documentStore.Urls = [_ravenDbContainer.GetConnectionString()];
		documentStore.Initialize();

		// When
		BuildNumber buildNumber = documentStore.Maintenance.Server.Send(new GetBuildNumberOperation());

		// Then
		Assert.Contains(buildNumber.ProductVersion, _ravenDbContainer.Image.Tag, StringComparison.Ordinal);
		Assert.Equal(_ravenDbContainer.GetConnectionString(), _ravenDbContainer.GetConnectionString(ConnectionMode.Host));
	}
}
