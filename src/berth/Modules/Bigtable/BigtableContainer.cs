// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Bigtable;

/// <inheritdoc cref="DockerContainer"/>
[PublicAPI]
public sealed class BigtableContainer : DockerContainer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="BigtableContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public BigtableContainer(IContainerConfiguration configuration)
		: base(configuration)
	{
	}

	/// <summary>
	/// Gets the Bigtable emulator endpoint.
	/// </summary>
	/// <returns>The Bigtable emulator endpoint.</returns>
	public string GetEmulatorEndpoint()
	{
		return new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(BigtableBuilder.BigtablePort)).ToString();
	}
}
