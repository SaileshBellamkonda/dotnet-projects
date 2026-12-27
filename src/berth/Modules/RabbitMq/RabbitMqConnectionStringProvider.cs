// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.RabbitMq;

/// <summary>
/// Provides the RabbitMq connection string.
/// </summary>
internal sealed class RabbitMqConnectionStringProvider : ContainerConnectionStringProvider<RabbitMqContainer, RabbitMqConfiguration>
{
	/// <inheritdoc />
	protected override string GetHostConnectionString()
	{
		return Container.GetConnectionString();
	}
}
