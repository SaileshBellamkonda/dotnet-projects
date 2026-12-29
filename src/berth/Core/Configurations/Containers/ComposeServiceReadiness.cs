// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.Containers;

/// <summary>
/// The readiness of a Docker Compose service.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="ComposeServiceReadiness" /> class.
/// </remarks>
/// <param name="serviceName">The Docker Compose service name.</param>
/// <param name="instance">The number of the container within the Docker Compose service.</param>
/// <param name="waitStrategy">What tells that the service is ready.</param>
[PublicAPI]
public sealed class ComposeServiceReadiness(string serviceName, ushort instance, IWaitForContainerOS waitStrategy)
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
	/// Gets what tells that the service is ready.
	/// </summary>
	public IWaitForContainerOS WaitStrategy { get; } = waitStrategy;
}
