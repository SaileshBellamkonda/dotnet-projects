// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Clients
{
	using System;
	using System.Collections.Generic;
	using System.Linq;
	using System.Threading;
	using System.Threading.Tasks;

	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Models;
	using GoldBull.Berth.Runtimes.Cli;

	using Microsoft.Extensions.Logging;

	internal sealed class DockerVolumeOperations : RuntimeClient, IDockerVolumeOperations
	{
		public DockerVolumeOperations(IContainerRuntime runtime, ILogger logger)
			: base(runtime, logger)
		{
		}

		public async Task<IEnumerable<VolumeResponse>> GetAllAsync(CancellationToken ct = default)
		{
			return await Runtime.Volumes.ListAsync(null, ct)
				.ConfigureAwait(false);
		}

		public async Task<IEnumerable<VolumeResponse>> GetAllAsync(FilterByProperty filters, CancellationToken ct = default)
		{
			return await Runtime.Volumes.ListAsync(filters, ct)
				.ConfigureAwait(false);
		}

		public async Task<VolumeResponse> ByIdAsync(string id, CancellationToken ct = default)
		{
			return await Runtime.Volumes.InspectAsync(id, ct)
				.ConfigureAwait(false);
		}

		public async Task<bool> ExistsWithIdAsync(string id, CancellationToken ct = default)
		{
			try
			{
				_ = await ByIdAsync(id, ct)
					.ConfigureAwait(false);

				return true;
			}
			catch (DockerApiException)
			{
				return false;
			}
		}

		public async Task<string> CreateAsync(IVolumeConfiguration configuration, CancellationToken ct = default)
		{
			var createParameters = new VolumesCreateParameters
			{
				Name = configuration.Name,
				Labels = configuration.Labels.ToDictionary(item => item.Key, item => item.Value),
			};

			if (configuration.Reuse.HasValue && configuration.Reuse.Value)
			{
				createParameters.Labels.Add(TestcontainersClient.TestcontainersReuseHashLabel, configuration.GetReuseHash());
			}

			if (configuration.ParameterModifiers != null)
			{
				foreach (var parameterModifier in configuration.ParameterModifiers)
				{
					parameterModifier(createParameters);
				}
			}

			var name = await Runtime.Volumes.CreateAsync(createParameters, ct)
				.ConfigureAwait(false);

			Logger.DockerVolumeCreated(name);
			return name;
		}

		public Task DeleteAsync(string name, CancellationToken ct = default)
		{
			Logger.DeleteDockerVolume(name);
			return Runtime.Volumes.DeleteAsync(name, ct);
		}
	}
}
