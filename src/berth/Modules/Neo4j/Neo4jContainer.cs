// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Neo4j;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="Neo4jContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class Neo4jContainer(Neo4jConfiguration configuration) : DockerContainer(configuration)
{
	/// <summary>
	/// Gets the Neo4j connection string.
	/// </summary>
	/// <returns>The Neo4j connection string.</returns>
	public string GetConnectionString() => new UriBuilder("neo4j", Hostname, GetMappedPublicPort(Neo4jBuilder.NEO4J_BOLT_PORT)).ToString();
}
