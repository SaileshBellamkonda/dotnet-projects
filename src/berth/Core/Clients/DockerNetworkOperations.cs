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

	internal sealed class DockerNetworkOperations : RuntimeClient, IDockerNetworkOperations
	{
		public DockerNetworkOperations(IContainerRuntime runtime, ILogger logger)
			: base(runtime, logger)
		{
		}

		public async Task<IEnumerable<NetworkResponse>> GetAllAsync(CancellationToken ct = default)
		{
			return await Runtime.Networks.ListAsync(null, ct)
				.ConfigureAwait(false);
		}

		public async Task<IEnumerable<NetworkResponse>> GetAllAsync(FilterByProperty filters, CancellationToken ct = default)
		{
			return await Runtime.Networks.ListAsync(filters, ct)
				.ConfigureAwait(false);
		}

		public async Task<NetworkResponse> ByIdAsync(string id, CancellationToken ct = default)
		{
			return await Runtime.Networks.InspectAsync(id, ct)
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
			catch (DockerNetworkNotFoundException)
			{
				return false;
			}
		}

		public async Task<string> CreateAsync(INetworkConfiguration configuration, CancellationToken ct = default)
		{
			var createParameters = new NetworksCreateParameters
			{
				Name = configuration.Name,
				Driver = configuration.Driver.Value,
				Options = configuration.Options.ToDictionary(item => item.Key, item => item.Value),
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

			var id = await Runtime.Networks.CreateAsync(createParameters, ct)
				.ConfigureAwait(false);

			Logger.DockerNetworkCreated(id);
			return id;
		}

		public Task DeleteAsync(string id, CancellationToken ct = default)
		{
			Logger.DeleteDockerNetwork(id);
			return Runtime.Networks.DeleteAsync(id, ct);
		}

		public Task ConnectAsync(string networkId, string containerId, CancellationToken ct = default)
		{
			Logger.ConnectToDockerNetwork(networkId, containerId);
			return Runtime.Networks.ConnectAsync(networkId, containerId, ct);
		}
	}
}
