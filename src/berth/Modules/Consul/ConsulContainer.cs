// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Consul;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="ConsulContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class ConsulContainer(ConsulConfiguration configuration) : DockerContainer(configuration)
{
	/// <summary>
	/// Gets the Consul base address.
	/// </summary>
	/// <returns>The Consul base address.</returns>
	public string GetBaseAddress() => new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(ConsulBuilder.CONSUL_HTTP_PORT)).ToString();
}
