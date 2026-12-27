// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.BigQuery;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class BigQueryContainer : DockerContainer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="BigQueryContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public BigQueryContainer(BigQueryConfiguration configuration)
		: base(configuration)
	{
	}

	/// <summary>
	/// Gets the BigQuery emulator endpoint.
	/// </summary>
	/// <returns>The BigQuery emulator endpoint.</returns>
	public string GetEmulatorEndpoint()
	{
		return new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(BigQueryBuilder.BigQueryPort)).ToString();
	}
}
