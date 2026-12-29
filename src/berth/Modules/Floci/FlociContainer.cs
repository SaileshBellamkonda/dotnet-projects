// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Floci;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="FlociContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class FlociContainer(FlociConfiguration configuration) : DockerContainer(configuration)
{
	/// <summary>
	/// Gets the Floci connection string.
	/// </summary>
	/// <returns>The Floci connection string.</returns>
	public string GetConnectionString() => new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(FlociBuilder.FLOCI_PORT)).ToString();
}
