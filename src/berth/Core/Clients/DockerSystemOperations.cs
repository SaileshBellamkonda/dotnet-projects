// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Clients;

internal sealed class DockerSystemOperations(IContainerRuntime runtime, ILogger logger) : RuntimeClient(runtime, logger), IDockerSystemOperations
{
	public async Task<bool> GetIsWindowsEngineEnabled(CancellationToken ct = default) => await Runtime.System.IsWindowsEngineAsync(ct)
			.ConfigureAwait(false);

	public Task<SystemInfoResponse> GetInfoAsync(CancellationToken ct = default) => Runtime.System.GetInfoAsync(ct);

	public Task<VersionResponse> GetVersionAsync(CancellationToken ct = default) => Runtime.System.GetVersionAsync(ct);
}
