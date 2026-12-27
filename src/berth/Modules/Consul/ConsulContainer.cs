// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Consul;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class ConsulContainer : DockerContainer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="ConsulContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public ConsulContainer(ConsulConfiguration configuration)
		: base(configuration)
	{
	}

	/// <summary>
	/// Gets the Consul base address.
	/// </summary>
	/// <returns>The Consul base address.</returns>
	public string GetBaseAddress()
	{
		return new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(ConsulBuilder.ConsulHttpPort)).ToString();
	}
}
