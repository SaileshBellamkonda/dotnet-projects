// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.PostgreSql;

/// <summary>
/// Provides the PostgreSql connection string.
/// </summary>
internal sealed class PostgreSqlConnectionStringProvider : ContainerConnectionStringProvider<PostgreSqlContainer, PostgreSqlConfiguration>
{
	/// <inheritdoc />
	protected override string GetHostConnectionString()
	{
		return Container.GetConnectionString();
	}
}
