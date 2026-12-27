// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Neo4j;

/// <summary>
/// Provides the Neo4j connection string.
/// </summary>
internal sealed class Neo4jConnectionStringProvider : ContainerConnectionStringProvider<Neo4jContainer, Neo4jConfiguration>
{
	/// <inheritdoc />
	protected override string GetHostConnectionString()
	{
		return Container.GetConnectionString();
	}
}
