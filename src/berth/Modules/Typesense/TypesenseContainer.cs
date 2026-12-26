// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Typesense;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class TypesenseContainer : DockerContainer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="TypesenseContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public TypesenseContainer(TypesenseConfiguration configuration)
		: base(configuration)
	{
	}

	/// <summary>
	/// Gets the Typesense base address.
	/// </summary>
	/// <returns>The Typesense base address.</returns>
	public string GetBaseAddress()
	{
		return new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(TypesenseBuilder.TypesensePort)).ToString();
	}
}
