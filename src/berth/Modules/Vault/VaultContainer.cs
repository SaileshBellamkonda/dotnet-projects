// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Vault;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class VaultContainer : DockerContainer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="VaultContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public VaultContainer(VaultConfiguration configuration)
		: base(configuration)
	{
	}

	/// <summary>
	/// Gets the Vault base address.
	/// </summary>
	/// <returns>The Vault base address.</returns>
	public string GetBaseAddress()
	{
		return new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(VaultBuilder.VaultPort)).ToString();
	}
}
