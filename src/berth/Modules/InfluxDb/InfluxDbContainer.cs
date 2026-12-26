// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.InfluxDb;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class InfluxDbContainer : DockerContainer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="InfluxDbContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public InfluxDbContainer(InfluxDbConfiguration configuration)
		: base(configuration)
	{
	}

	/// <summary>
	/// Gets the InfluxDb address.
	/// </summary>
	/// <returns>The InfluxDb address.</returns>
	public string GetAddress()
	{
		return new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(InfluxDbBuilder.InfluxDbPort)).ToString();
	}
}
