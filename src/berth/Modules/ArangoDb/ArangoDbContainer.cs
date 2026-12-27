// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.ArangoDb;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class ArangoDbContainer : DockerContainer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="ArangoDbContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public ArangoDbContainer(ArangoDbConfiguration configuration)
		: base(configuration)
	{
	}

	/// <summary>
	/// Gets the transport address.
	/// </summary>
	/// <returns>The transport address.</returns>
	public string GetTransportAddress()
	{
		return new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(ArangoDbBuilder.ArangoDbPort)).ToString();
	}
}
