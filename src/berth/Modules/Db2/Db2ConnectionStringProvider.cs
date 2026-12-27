// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Db2;

/// <summary>
/// Provides the Db2 connection string.
/// </summary>
internal sealed class Db2ConnectionStringProvider : ContainerConnectionStringProvider<Db2Container, Db2Configuration>
{
	/// <inheritdoc />
	protected override string GetHostConnectionString()
	{
		return Container.GetConnectionString();
	}
}
