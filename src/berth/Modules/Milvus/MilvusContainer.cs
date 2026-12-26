// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Milvus;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class MilvusContainer : DockerContainer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="MilvusContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public MilvusContainer(MilvusConfiguration configuration)
		: base(configuration)
	{
	}

	/// <summary>
	/// Gets the Milvus endpoint.
	/// </summary>
	/// <returns>The Milvus endpoint.</returns>
	public Uri GetEndpoint()
	{
		return new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(MilvusBuilder.MilvusGrpcPort)).Uri;
	}
}
