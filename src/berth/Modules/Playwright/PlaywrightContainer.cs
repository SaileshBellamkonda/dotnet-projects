// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Playwright;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="PlaywrightContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class PlaywrightContainer(PlaywrightConfiguration configuration) : DockerContainer(configuration)
{
	private readonly PlaywrightConfiguration _configuration = configuration;

	/// <summary>
	/// Gets the Playwright connection string.
	/// </summary>
	/// <returns>The Playwright connection string.</returns>
	public string GetConnectionString() => new UriBuilder("ws", Hostname, GetMappedPublicPort(PlaywrightBuilder.PLAYWRIGHT_PORT)).ToString();

	/// <summary>
	/// Gets the Playwright network.
	/// </summary>
	/// <returns>The Playwright network.</returns>
	public INetwork GetNetwork() => _configuration.Networks.Single();
}
