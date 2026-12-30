// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Weaviate;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="WeaviateContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class WeaviateContainer(WeaviateConfiguration configuration) : DockerContainer(configuration)
{
	/// <summary>
	/// Gets the Weaviate base address.
	/// </summary>
	/// <returns>The Weaviate base address.</returns>
	public string GetBaseAddress() => new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(WeaviateBuilder.WEAVIATE_HTTP_PORT)).ToString();
}
