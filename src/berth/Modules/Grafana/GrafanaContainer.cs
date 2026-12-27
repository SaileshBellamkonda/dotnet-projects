// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Grafana;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class GrafanaContainer : DockerContainer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="GrafanaContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public GrafanaContainer(GrafanaConfiguration configuration)
		: base(configuration)
	{
	}

	/// <summary>
	/// Gets the Grafana base address.
	/// </summary>
	/// <returns>The Grafana base address.</returns>
	public string GetBaseAddress()
	{
		return new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(GrafanaBuilder.GrafanaPort)).ToString();
	}
}
