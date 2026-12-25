// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Clients
{
	using System;
	using System.Threading;
	using System.Threading.Tasks;
	using Docker.DotNet.Models;
	using GoldBull.Berth.Configurations;
	using Microsoft.Extensions.Logging;

	internal sealed class DockerSystemOperations : DockerApiClient, IDockerSystemOperations
	{
		public DockerSystemOperations(Guid sessionId, IDockerEndpointAuthenticationConfiguration dockerEndpointAuthConfig, ILogger logger)
			: base(sessionId, dockerEndpointAuthConfig, logger)
		{
		}

		public async Task<bool> GetIsWindowsEngineEnabled(CancellationToken ct = default)
		{
			var version = await GetVersionAsync(ct)
				.ConfigureAwait(false);

			return version.Os.IndexOf("Windows", StringComparison.OrdinalIgnoreCase) > -1;
		}

		public Task<SystemInfoResponse> GetInfoAsync(CancellationToken ct = default)
		{
			return DockerClient.System.GetSystemInfoAsync(ct);
		}

		public Task<VersionResponse> GetVersionAsync(CancellationToken ct = default)
		{
			return DockerClient.System.GetVersionAsync(ct);
		}
	}
}
