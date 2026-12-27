// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Redpanda;

/// <summary>
/// Provides the Redpanda connection string.
/// </summary>
internal sealed class RedpandaConnectionStringProvider : ContainerConnectionStringProvider<RedpandaContainer, RedpandaConfiguration>
{
	/// <inheritdoc />
	protected override string GetHostConnectionString()
	{
		return Container.GetBootstrapAddress();
	}
}
