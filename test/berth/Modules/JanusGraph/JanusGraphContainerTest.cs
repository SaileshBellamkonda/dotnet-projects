// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.JanusGraph;

public sealed class JanusGraphContainerTest : IAsyncLifetime
{
	private readonly JanusGraphContainer _janusGraphContainer = new JanusGraphBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync()
	{
		await _janusGraphContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _janusGraphContainer.DisposeAsync();
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task InsertedVertexCanBeFound()
	{
		// Given
		string label = Guid.NewGuid().ToString("D");

		using GremlinClient client = new GremlinClient(new GremlinServer(_janusGraphContainer.Hostname, _janusGraphContainer.GetMappedPublicPort(JanusGraphBuilder.JANUS_GRAPH_PORT)), new JanusGraphGraphSONMessageSerializer());

		using DriverRemoteConnection connection = new DriverRemoteConnection(client);

		GraphTraversalSource graphTraversalSource = AnonymousTraversalSource.Traversal().WithRemote(connection);

		// When
		await graphTraversalSource.AddV(label).Promise(traversal => traversal.Iterate(), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		long? count = await graphTraversalSource.V().HasLabel(label).Count().Promise(traversal => traversal.Next(), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(1, count);
	}
}
