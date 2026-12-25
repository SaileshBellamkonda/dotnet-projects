// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Clients
{
	using System;
	using System.Collections.Generic;
	using System.IO;
	using System.Threading;
	using System.Threading.Tasks;
	using Docker.DotNet.Models;
	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Containers;

	internal interface IDockerContainerOperations : IHasListOperations<ContainerListResponse, ContainerInspectResponse>
	{
		Task<long> GetExitCodeAsync(string id, CancellationToken ct = default);

		Task<(string Stdout, string Stderr)> GetLogsAsync(string id, TimeSpan since, TimeSpan until, bool timestampsEnabled = true, CancellationToken ct = default);

		Task StartAsync(string id, CancellationToken ct = default);

		Task StopAsync(string id, CancellationToken ct = default);

		Task PauseAsync(string id, CancellationToken ct = default);

		Task UnpauseAsync(string id, CancellationToken ct = default);

		Task RemoveAsync(string id, CancellationToken ct = default);

		Task ExtractArchiveToContainerAsync(string id, string path, TarOutputMemoryStream tarStream, CancellationToken ct = default);

		Task<Stream> GetArchiveFromContainerAsync(string id, string path, CancellationToken ct = default);

		Task<IDisposable> AttachAsync(string id, IOutputConsumer outputConsumer, CancellationToken ct = default);

		Task<ExecResult> ExecAsync(string id, IList<string> command, CancellationToken ct = default);

		Task<string> RunAsync(IContainerConfiguration configuration, CancellationToken ct = default);
	}
}
