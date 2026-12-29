// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.BigQuery;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="BigQueryContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class BigQueryContainer(BigQueryConfiguration configuration) : DockerContainer(configuration)
{
	/// <summary>
	/// Gets the BigQuery emulator endpoint.
	/// </summary>
	/// <returns>The BigQuery emulator endpoint.</returns>
	public string GetEmulatorEndpoint() => new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(BigQueryBuilder.BIG_QUERY_PORT)).ToString();
}
