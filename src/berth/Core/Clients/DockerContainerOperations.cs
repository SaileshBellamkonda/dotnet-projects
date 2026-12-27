// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Clients
{
	using System;
	using System.Collections.Generic;
	using System.Globalization;
	using System.IO;
	using System.Linq;
	using System.Text;
	using System.Threading;
	using System.Threading.Tasks;

	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Containers;
	using GoldBull.Berth.Models;
	using GoldBull.Berth.Runtimes.Cli;

	using Microsoft.Extensions.Logging;

	internal sealed class DockerContainerOperations : RuntimeClient, IDockerContainerOperations
	{
		public DockerContainerOperations(IContainerRuntime runtime, ILogger logger)
			: base(runtime, logger)
		{
		}

		public async Task<IEnumerable<ContainerListResponse>> GetAllAsync(CancellationToken ct = default)
		{
			return await Runtime.Containers.ListAsync(null, ct)
				.ConfigureAwait(false);
		}

		public async Task<IEnumerable<ContainerListResponse>> GetAllAsync(FilterByProperty filters, CancellationToken ct = default)
		{
			return await Runtime.Containers.ListAsync(filters, ct)
				.ConfigureAwait(false);
		}

		public async Task<ContainerInspectResponse> ByIdAsync(string id, CancellationToken ct = default)
		{
			return await Runtime.Containers.InspectAsync(id, ct)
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
			catch (DockerContainerNotFoundException)
			{
				return false;
			}
		}

		public Task<long> GetExitCodeAsync(string id, CancellationToken ct = default)
		{
			return Runtime.Containers.WaitAsync(id, ct);
		}

		public async Task<(string Stdout, string Stderr)> GetLogsAsync(string id, TimeSpan since, TimeSpan until, bool timestampsEnabled = true, CancellationToken ct = default)
		{
			var logsRequest = new ContainerLogsRequest
			{
				Since = ToTimestamp(since),
				Until = ToTimestamp(until),
				Timestamps = timestampsEnabled,
			};

			using (var stdout = new MemoryStream())
			{
				using (var stderr = new MemoryStream())
				{
					await Runtime.Containers.ReadLogsAsync(id, logsRequest, stdout, stderr, ct)
						.ConfigureAwait(false);

					return (Encoding.UTF8.GetString(stdout.ToArray()), Encoding.UTF8.GetString(stderr.ToArray()));
				}
			}
		}

		public Task StartAsync(string id, CancellationToken ct = default)
		{
			Logger.StartDockerContainer(id);
			return Runtime.Containers.StartAsync(id, ct);
		}

		public Task StopAsync(string id, CancellationToken ct = default)
		{
			Logger.StopDockerContainer(id);
			return Runtime.Containers.StopAsync(id, ct);
		}

		public Task PauseAsync(string id, CancellationToken ct = default)
		{
			Logger.PauseDockerContainer(id);
			return Runtime.Containers.PauseAsync(id, ct);
		}

		public Task UnpauseAsync(string id, CancellationToken ct = default)
		{
			Logger.UnpauseDockerContainer(id);
			return Runtime.Containers.UnpauseAsync(id, ct);
		}

		public Task RemoveAsync(string id, CancellationToken ct = default)
		{
			Logger.DeleteDockerContainer(id);
			return Runtime.Containers.RemoveAsync(id, ct);
		}

		public Task ExtractArchiveToContainerAsync(string id, string path, TarOutputMemoryStream tarStream, CancellationToken ct = default)
		{
			Logger.CopyArchiveToDockerContainer(id, tarStream.ContentLength);

			return Runtime.Containers.CopyToAsync(id, path, tarStream, ct);
		}

		public async Task<Stream> GetArchiveFromContainerAsync(string id, string path, CancellationToken ct = default)
		{
			Logger.ReadArchiveFromDockerContainer(id, path);

			return await Runtime.Containers.CopyFromAsync(id, path, ct)
				.ConfigureAwait(false);
		}

		public async Task<IAsyncDisposable?> StartWithOutputAsync(string id, IOutputConsumer outputConsumer, CancellationToken ct = default)
		{
			var container = await Runtime.Containers.InspectAsync(id, ct)
				.ConfigureAwait(false);

			Logger.AttachToDockerContainer(id, outputConsumer.GetType());
			Logger.StartDockerContainer(id);

			// An attached start forwards the signals of this process to the container, so it is used only where the output
			// would otherwise be lost with the container.
			if (container.HostConfig?.AutoRemove == true && container.State?.Status != "running")
			{
				return await AttachedStream.StartAsync(Runtime.Containers, id, outputConsumer, Logger, ct)
					.ConfigureAwait(false);
			}

			await Runtime.Containers.StartAsync(id, ct)
				.ConfigureAwait(false);

			return AttachedStream.Follow(Runtime.Containers, id, OutputSince(container.State), outputConsumer, Logger);
		}

		public async Task<IAsyncDisposable?> FollowOutputAsync(string id, IOutputConsumer outputConsumer, CancellationToken ct = default)
		{
			if (!outputConsumer.Enabled)
			{
				return null;
			}

			var container = await Runtime.Containers.InspectAsync(id, ct)
				.ConfigureAwait(false);

			Logger.AttachToDockerContainer(id, outputConsumer.GetType());

			return AttachedStream.Follow(Runtime.Containers, id, OutputSince(container.State), outputConsumer, Logger);
		}

		// The state is the one before the start: a running container only adds what it writes from now on, and one that
		// ran before what follows its last end. Neither depends on the clock of this host.
		private static ContainerLogsRequest OutputSince(State? state)
		{
			if (state?.Status is "running" or "paused")
			{
				return new ContainerLogsRequest { Tail = 0, Follow = true };
			}

			// A container that never ran reports the first day of year one.
			var ran = DateTimeOffset.TryParse(state?.FinishedAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var finishedAt) && finishedAt.Year > 1;

			return new ContainerLogsRequest { Since = ran ? finishedAt : null, Follow = true };
		}

		public async Task<ExecResult> ExecAsync(string id, IList<string> command, CancellationToken ct = default)
		{
			Logger.ExecuteCommandInDockerContainer(id, command);

			return await Runtime.Containers.ExecAsync(id, command.ToArray(), ct)
				.ConfigureAwait(false);
		}

		public async Task<string> RunAsync(IContainerConfiguration configuration, CancellationToken ct = default)
		{
			var createParameters = GetCreateParameters(configuration);

			AddForwardingNetwork(createParameters, Runtime, PortForwardingContainer.Instance != null && TestcontainersStates.Running.Equals(PortForwardingContainer.Instance.State));

			// The engine used to refuse to create a container for a network it does not know; the command line only fails
			// when the container starts.
			foreach (var network in createParameters.NetworkingConfig?.EndpointsConfig?.Keys.ToArray() ?? Array.Empty<string>())
			{
				_ = await Runtime.Networks.InspectAsync(network, ct)
					.ConfigureAwait(false);
			}

			var containerId = await Runtime.Containers.CreateAsync(createParameters, ct)
				.ConfigureAwait(false);

			Logger.DockerContainerCreated(containerId);
			return containerId;
		}

		/// <summary>
		/// Gets the container as it would be created, after the parameter modifiers of the builder.
		/// </summary>
		/// <param name="configuration">The container configuration.</param>
		/// <returns>The parameters.</returns>
		internal static CreateContainerParameters GetCreateParameters(IContainerConfiguration configuration)
		{
			var converter = new ContainerConfigurationConverter(configuration);

			var hostConfig = new HostConfig
			{
				AutoRemove = configuration.AutoRemove.HasValue && configuration.AutoRemove.Value,
				Privileged = configuration.Privileged.HasValue && configuration.Privileged.Value,
				ExtraHosts = converter.ExtraHosts,
				PortBindings = converter.PortBindings,
				Mounts = converter.Mounts,
			};

			var networkingConfig = new NetworkingConfig
			{
				EndpointsConfig = converter.Networks,
			};

			var createParameters = new CreateContainerParameters
			{
				Image = configuration.Image.FullName,
				Platform = configuration.Image.Platform,
				Name = configuration.Name,
				Hostname = configuration.Hostname,
				WorkingDir = configuration.WorkingDirectory,
				Entrypoint = converter.Entrypoint,
				Cmd = converter.Command,
				Env = converter.Environments,
				Labels = converter.Labels!, // A built configuration has labels.
				ExposedPorts = converter.ExposedPorts,
				HostConfig = hostConfig,
				NetworkingConfig = networkingConfig,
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

			return createParameters;
		}

		/// <summary>
		/// Gives a container on networks of its own the default network too, on which it reaches the forwarded ports of the
		/// host, where the runtime cannot connect that network after the creation.
		/// </summary>
		/// <param name="parameters">The parameters of the container.</param>
		/// <param name="runtime">The runtime that creates the container.</param>
		/// <param name="isPortForwardingRunning">Whether host ports are being forwarded.</param>
		internal static void AddForwardingNetwork(CreateContainerParameters parameters, IContainerRuntime runtime, bool isPortForwardingRunning)
		{
			if (isPortForwardingRunning
					&& runtime.Capabilities.HasFlag(RuntimeCapabilities.NetworksAtCreationOnly)
					&& parameters.NetworkingConfig?.EndpointsConfig is { Count: > 0 } networks)
			{
				_ = networks.TryAdd("bridge", new EndpointSettings());
			}
		}

		// The default time stands for no limit; the engine takes whole seconds.
		private static DateTimeOffset? ToTimestamp(TimeSpan sinceUnixEpoch)
		{
			var seconds = (long)Math.Floor(sinceUnixEpoch.TotalSeconds);

			return seconds > 0 ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;
		}
	}
}
