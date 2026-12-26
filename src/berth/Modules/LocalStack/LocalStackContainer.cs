// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.LocalStack;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class LocalStackContainer : DockerContainer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="LocalStackContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public LocalStackContainer(LocalStackConfiguration configuration)
		: base(configuration)
	{
	}

	/// <summary>
	/// Gets the LocalStack connection string.
	/// </summary>
	/// <returns>The LocalStack connection string.</returns>
	public string GetConnectionString()
	{
		return new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(LocalStackBuilder.LocalStackPort)).ToString();
	}
}
