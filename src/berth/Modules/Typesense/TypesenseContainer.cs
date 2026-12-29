// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Typesense;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="TypesenseContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class TypesenseContainer(TypesenseConfiguration configuration) : DockerContainer(configuration)
{
	/// <summary>
	/// Gets the Typesense base address.
	/// </summary>
	/// <returns>The Typesense base address.</returns>
	public string GetBaseAddress() => new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(TypesenseBuilder.TYPESENSE_PORT)).ToString();
}
