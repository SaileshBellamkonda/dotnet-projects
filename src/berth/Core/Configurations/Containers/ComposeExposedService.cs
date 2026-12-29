// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.Containers;

/// <summary>
/// An exposed Docker Compose service port.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="ComposeExposedService" /> class.
/// </remarks>
/// <param name="serviceName">The Docker Compose service name.</param>
/// <param name="instance">The number of the container within the Docker Compose service.</param>
/// <param name="port">The Docker Compose service port.</param>
[PublicAPI]
public sealed class ComposeExposedService(string serviceName, ushort instance, ushort port)
{
	/// <summary>
	/// Gets the Docker Compose service name.
	/// </summary>
	public string ServiceName { get; } = serviceName;

	/// <summary>
	/// Gets the number of the container within the Docker Compose service.
	/// </summary>
	public ushort Instance { get; } = instance;

	/// <summary>
	/// Gets the Docker Compose service port.
	/// </summary>
	public ushort Port { get; } = port;
}
