// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.CouchDb;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="CouchDbContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class CouchDbContainer(CouchDbConfiguration configuration) : DockerContainer(configuration)
{
	private readonly CouchDbConfiguration _configuration = configuration;

	/// <summary>
	/// Gets the CouchDb connection string.
	/// </summary>
	/// <returns>The CouchDb connection string.</returns>
	public string GetConnectionString()
	{
		var endpoint = new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(CouchDbBuilder.COUCH_DB_PORT))
		{
			UserName = Uri.EscapeDataString(_configuration.Username),
			Password = Uri.EscapeDataString(_configuration.Password)
		};
		return endpoint.ToString();
	}
}
