// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.PubSub;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="PubSubContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class PubSubContainer(PubSubConfiguration configuration) : DockerContainer(configuration)
{
	/// <summary>
	/// Gets the PubSub emulator endpoint.
	/// </summary>
	/// <returns>The PubSub emulator endpoint.</returns>
	public string GetEmulatorEndpoint() => new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(PubSubBuilder.PUB_SUB_PORT)).ToString();
}
