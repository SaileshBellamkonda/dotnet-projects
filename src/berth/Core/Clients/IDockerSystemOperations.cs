// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Clients
{
	using System.Threading;
	using System.Threading.Tasks;

	using GoldBull.Berth.Models;

	internal interface IDockerSystemOperations
	{
		Task LogContainerRuntimeInfoAsync(CancellationToken ct = default);

		Task<bool> GetIsWindowsEngineEnabled(CancellationToken ct = default);

		Task<SystemInfoResponse> GetInfoAsync(CancellationToken ct = default);

		Task<VersionResponse> GetVersionAsync(CancellationToken ct = default);
	}
}
