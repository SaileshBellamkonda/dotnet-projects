// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Neo4j;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class Neo4jContainer : DockerContainer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="Neo4jContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public Neo4jContainer(Neo4jConfiguration configuration)
		: base(configuration)
	{
	}

	/// <summary>
	/// Gets the Neo4j connection string.
	/// </summary>
	/// <returns>The Neo4j connection string.</returns>
	public string GetConnectionString()
	{
		return new UriBuilder("neo4j", Hostname, GetMappedPublicPort(Neo4jBuilder.Neo4jBoltPort)).ToString();
	}
}
