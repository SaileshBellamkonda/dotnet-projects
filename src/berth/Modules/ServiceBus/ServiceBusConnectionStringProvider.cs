// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.ServiceBus;

/// <summary>
/// Provides the Service Bus connection string.
/// </summary>
internal sealed class ServiceBusConnectionStringProvider : ContainerConnectionStringProvider<ServiceBusContainer, ServiceBusConfiguration>
{
	/// <inheritdoc />
	protected override string GetHostConnectionString()
	{
		return Container.GetConnectionString();
	}
}
