// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Clients
{
	using System.Threading;
	using System.Threading.Tasks;

	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Models;
	using GoldBull.Berth.Runtimes.Cli;

	using Microsoft.Extensions.Logging;

	internal sealed class DockerSystemOperations : RuntimeClient, IDockerSystemOperations
	{
		public DockerSystemOperations(IContainerRuntime runtime, ILogger logger)
			: base(runtime, logger)
		{
		}

		public async Task<bool> GetIsWindowsEngineEnabled(CancellationToken ct = default)
		{
			return await Runtime.System.IsWindowsEngineAsync(ct)
				.ConfigureAwait(false);
		}

		public Task<SystemInfoResponse> GetInfoAsync(CancellationToken ct = default)
		{
			return Runtime.System.GetInfoAsync(ct);
		}

		public Task<VersionResponse> GetVersionAsync(CancellationToken ct = default)
		{
			return Runtime.System.GetVersionAsync(ct);
		}
	}
}
