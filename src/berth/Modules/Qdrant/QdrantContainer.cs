// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Qdrant;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="QdrantContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class QdrantContainer(QdrantConfiguration configuration) : DockerContainer(configuration)
{
	private readonly QdrantConfiguration _configuration = configuration;

	/// <summary>
	/// Gets the connection string for connecting to Qdrant REST APIs.
	/// </summary>
	public string GetHttpConnectionString()
	{
		string scheme = _configuration.TlsEnabled ? Uri.UriSchemeHttps : Uri.UriSchemeHttp;
		var endpoint = new UriBuilder(scheme, Hostname, GetMappedPublicPort(QdrantBuilder.QDRANT_HTTP_PORT));
		return endpoint.ToString();
	}

	/// <summary>
	/// Gets the connection string for connecting to Qdrant gRPC APIs.
	/// </summary>
	public string GetGrpcConnectionString()
	{
		string scheme = _configuration.TlsEnabled ? Uri.UriSchemeHttps : Uri.UriSchemeHttp;
		var endpoint = new UriBuilder(scheme, Hostname, GetMappedPublicPort(QdrantBuilder.QDRANT_GRPC_PORT));
		return endpoint.ToString();
	}
}
