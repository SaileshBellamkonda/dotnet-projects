// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.DynamoDb;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class DynamoDbContainer : DockerContainer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="DynamoDbContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public DynamoDbContainer(DynamoDbConfiguration configuration)
		: base(configuration)
	{
	}

	/// <summary>
	/// Gets the DynamoDb connection string.
	/// </summary>
	/// <returns>The DynamoDb connection string.</returns>
	public string GetConnectionString()
	{
		return new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(DynamoDbBuilder.DynamoDbPort)).ToString();
	}
}
