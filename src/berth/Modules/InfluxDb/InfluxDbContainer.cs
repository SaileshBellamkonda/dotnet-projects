// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.InfluxDb;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="InfluxDbContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class InfluxDbContainer(InfluxDbConfiguration configuration) : DockerContainer(configuration)
{
	/// <summary>
	/// Gets the InfluxDb address.
	/// </summary>
	/// <returns>The InfluxDb address.</returns>
	public string GetAddress() => new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(InfluxDbBuilder.INFLUX_DB_PORT)).ToString();
}
