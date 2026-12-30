// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Ollama;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="OllamaContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class OllamaContainer(OllamaConfiguration configuration) : DockerContainer(configuration)
{
	/// <summary>
	/// Gets the Ollama base address.
	/// </summary>
	/// <returns>The Ollama base address.</returns>
	public string GetBaseAddress() => new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(OllamaBuilder.OLLAMA_PORT)).ToString();
}
