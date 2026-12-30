// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Chroma;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="ChromaContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class ChromaContainer(ChromaConfiguration configuration) : DockerContainer(configuration)
{
	/// <summary>
	/// Gets the Chroma base address.
	/// </summary>
	/// <returns>The Chroma base address.</returns>
	public string GetBaseAddress() => new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(ChromaBuilder.CHROMA_PORT)).ToString();
}
