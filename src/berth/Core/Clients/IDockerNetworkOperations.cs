// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Clients
{
	using System.Threading;
	using System.Threading.Tasks;

	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Models;

	internal interface IDockerNetworkOperations : IHasListOperations<NetworkResponse, NetworkResponse>
	{
		Task<string> CreateAsync(INetworkConfiguration configuration, CancellationToken ct = default);

		Task DeleteAsync(string id, CancellationToken ct = default);

		Task ConnectAsync(string networkId, string containerId, CancellationToken ct = default);
	}
}
