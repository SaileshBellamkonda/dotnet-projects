// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.ArangoDb;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="ArangoDbContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class ArangoDbContainer(ArangoDbConfiguration configuration) : DockerContainer(configuration)
{
	/// <summary>
	/// Gets the transport address.
	/// </summary>
	/// <returns>The transport address.</returns>
	public string GetTransportAddress() => new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(ArangoDbBuilder.ARANGO_DB_PORT)).ToString();
}
