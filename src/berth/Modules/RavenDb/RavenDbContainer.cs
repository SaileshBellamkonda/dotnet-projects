// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.RavenDb;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class RavenDbContainer : DockerContainer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="RavenDbContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public RavenDbContainer(RavenDbConfiguration configuration)
		: base(configuration)
	{
	}

	/// <summary>
	/// Gets the RavenDb connection string.
	/// </summary>
	/// <returns>The RavenDb connection string.</returns>
	public string GetConnectionString()
	{
		return new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(RavenDbBuilder.RavenDbPort)).ToString();
	}
}
