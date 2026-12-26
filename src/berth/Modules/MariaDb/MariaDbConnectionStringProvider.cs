// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.MariaDb;

/// <summary>
/// Provides the MariaDb connection string.
/// </summary>
internal sealed class MariaDbConnectionStringProvider : ContainerConnectionStringProvider<MariaDbContainer, MariaDbConfiguration>
{
	/// <inheritdoc />
	protected override string GetHostConnectionString()
	{
		return Container.GetConnectionString();
	}
}
