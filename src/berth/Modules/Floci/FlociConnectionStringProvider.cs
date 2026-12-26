// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Floci;

/// <summary>
/// Provides the Floci connection string.
/// </summary>
internal sealed class FlociConnectionStringProvider : ContainerConnectionStringProvider<FlociContainer, FlociConfiguration>
{
	/// <inheritdoc />
	protected override string GetHostConnectionString()
	{
		return Container.GetConnectionString();
	}
}
