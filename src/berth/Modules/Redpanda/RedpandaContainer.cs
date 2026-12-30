// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Redpanda;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="RedpandaContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class RedpandaContainer(RedpandaConfiguration configuration) : DockerContainer(configuration)
{
	/// <summary>
	/// Gets the Schema Registry address.
	/// </summary>
	/// <returns>The Schema Registry address.</returns>
	public string GetSchemaRegistryAddress() => new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(RedpandaBuilder.SCHEMA_REGISTRY_PORT)).ToString();

	/// <summary>
	/// Gets the bootstrap address.
	/// </summary>
	/// <returns>The bootstrap address.</returns>
	public string GetBootstrapAddress() => new UriBuilder("PLAINTEXT", Hostname, GetMappedPublicPort(RedpandaBuilder.REDPANDA_PORT)).ToString();
}
