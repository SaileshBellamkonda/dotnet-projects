// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.PubSub;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class PubSubContainer : DockerContainer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="PubSubContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public PubSubContainer(PubSubConfiguration configuration)
		: base(configuration)
	{
	}

	/// <summary>
	/// Gets the PubSub emulator endpoint.
	/// </summary>
	/// <returns>The PubSub emulator endpoint.</returns>
	public string GetEmulatorEndpoint()
	{
		return new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(PubSubBuilder.PubSubPort)).ToString();
	}
}
