// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Clients
{
	using System.Threading;
	using System.Threading.Tasks;
	using Docker.DotNet.Models;
	using GoldBull.Berth.Configurations;

	internal interface IDockerVolumeOperations : IHasListOperations<VolumeResponse, VolumeResponse>
	{
		Task<string> CreateAsync(IVolumeConfiguration configuration, CancellationToken ct = default);

		Task DeleteAsync(string name, CancellationToken ct = default);
	}
}
