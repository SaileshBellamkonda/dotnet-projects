// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Docker.DotNet;
using Docker.DotNet.Models;

using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;

namespace GoldBull.ContainerLab;

public static partial class ContainerLabEnvironment
{
	/// <summary>The port-map value that marks a bare port entry whose host port the Docker daemon assigns and that is read back after the deploy.</summary>
	internal const int DOCKER_ASSIGNED_HOST_PORT = 0;
	private const int HOST_PORT_READ_MAX_ATTEMPTS = 10;

	/// <summary>
	/// Rewrites a topology's name, management network, and node labels for a single deploy, and records every node port entry
	/// so the published host ports can be resolved after the deploy.
	/// </summary>
	/// <param name="topology">The caller's original topology.</param>
	/// <param name="resolvedLabName">The per-deploy-unique lab name to render instead of <paramref name="topology"/>'s own <see cref="Topology.ContainerLabTopology.Name"/>.</param>
	/// <param name="labId">The short unique suffix identifying this deploy, used for the ownership/run-id labels and the default management network name.</param>
	/// <param name="portMap">
	/// Receives the (node name, container port) to host port mapping for every node port entry: the given host port for an explicit
	/// <c>"host:container"</c> entry, and <see cref="DOCKER_ASSIGNED_HOST_PORT"/> for a bare entry, whose real host port the Docker daemon
	/// assigns and <see cref="ResolveAssignedHostPortsAsync"/> reads back after the deploy.
	/// </param>
	/// <returns>A new <see cref="Topology.ContainerLabTopology"/> with the resolution applied; <paramref name="topology"/> itself is never mutated.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="topology"/>, <paramref name="resolvedLabName"/>, or <paramref name="labId"/> is <see langword="null"/>.</exception>
	/// <exception cref="Exceptions.ContainerLabException">
	/// Thrown, coded <see cref="Exceptions.ContainerLabErrorCodes.INVALID_TOPOLOGY"/>, when a node's port entry is neither a bare port number nor
	/// a recognized <c>"host:container"</c> form.
	/// </exception>
	/// <remarks>
	/// Internal and unit-tested directly (see <c>ContainerLabEnvironmentPortResolutionTests</c>), since it touches no Docker or process state.
	/// </remarks>
	internal static Topology.ContainerLabTopology ResolveTopologyForDeploy(
		Topology.ContainerLabTopology topology,
		string resolvedLabName,
		string labId,
		out IReadOnlyDictionary<(string NodeName, int ContainerPort), int> portMap)
	{
		ArgumentNullException.ThrowIfNull(topology);
		ArgumentException.ThrowIfNullOrWhiteSpace(resolvedLabName);
		ArgumentException.ThrowIfNullOrWhiteSpace(labId);

		Dictionary<(string NodeName, int ContainerPort), int> resolvedPortMap = [];
		Dictionary<string, Topology.ContainerLabNode> resolvedNodes = new(StringComparer.Ordinal);

		foreach (KeyValuePair<string, Topology.ContainerLabNode> entry in topology.Nodes)
		{
			Dictionary<string, string> labels = new(entry.Value.Labels, StringComparer.Ordinal)
			{
				[OWNERSHIP_LABEL_KEY] = resolvedLabName,
				[RUN_ID_LABEL_KEY] = labId,
			};

			List<string> resolvedPorts = [];
			foreach (string port in entry.Value.Ports)
			{
				resolvedPorts.Add(ResolvePortEntry(entry.Key, port, resolvedPortMap));
			}

			resolvedNodes[entry.Key] = entry.Value with { Ports = resolvedPorts, Labels = labels };
		}

		Topology.ContainerLabMgmtNetwork mgmt = topology.Mgmt ?? new Topology.ContainerLabMgmtNetwork
		{
			Network = $"clab-mgmt-{labId}",
			Ipv4Subnet = "auto",
		};

		portMap = resolvedPortMap;
		return topology with { Name = resolvedLabName, Mgmt = mgmt, Nodes = resolvedNodes };
	}

	private static string ResolvePortEntry(string nodeName, string port, Dictionary<(string NodeName, int ContainerPort), int> portMap)
	{
		int colonIndex = port.IndexOf(':', StringComparison.Ordinal);
		if (colonIndex < 0)
		{
			if (!int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out int bareContainerPort))
			{
				throw Exceptions.ContainerLabException.Create(
					Exceptions.ContainerLabErrorCodes.INVALID_TOPOLOGY,
					$"Node '{nodeName}' has a port entry that is neither a bare port number nor a recognized 'host:container' form.");
			}

			// Left bare on purpose: the Docker daemon assigns the host port, which is read back after the deploy.
			portMap[(nodeName, bareContainerPort)] = DOCKER_ASSIGNED_HOST_PORT;
			return port;
		}

		string hostPart = port[..colonIndex];
		string containerPart = port[(colonIndex + 1)..];
		if (!int.TryParse(hostPart, NumberStyles.None, CultureInfo.InvariantCulture, out int explicitHostPort)
			|| !int.TryParse(containerPart, NumberStyles.None, CultureInfo.InvariantCulture, out int explicitContainerPort))
		{
			throw Exceptions.ContainerLabException.Create(
				Exceptions.ContainerLabErrorCodes.INVALID_TOPOLOGY,
				$"Node '{nodeName}' has a port entry ('{port}') that is neither a bare port number nor a recognized 'host:container' form.");
		}

		portMap[(nodeName, explicitContainerPort)] = explicitHostPort;
		return port;
	}

	/// <summary>
	/// Replaces every <see cref="DOCKER_ASSIGNED_HOST_PORT"/> placeholder in <paramref name="portMap"/> with the host port the Docker daemon actually
	/// assigned, read from the node container's published-port bindings.
	/// </summary>
	/// <param name="portMap">The map <see cref="ResolveTopologyForDeploy"/> produced.</param>
	/// <param name="prefix">The deployed topology's own container-name prefix, or <see langword="null"/> for containerlab's default.</param>
	/// <param name="resolvedLabName">The resolved lab name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the map with every host port resolved; <paramref name="portMap"/> itself when nothing was pending.</returns>
	/// <exception cref="Exceptions.ContainerLabException">
	/// Thrown, coded <see cref="Exceptions.ContainerLabErrorCodes.DOCKER_DAEMON_UNAVAILABLE"/>, when a Docker client cannot be created, or coded
	/// <see cref="Exceptions.ContainerLabErrorCodes.UNKNOWN"/> when a node's published port is still unbound after a short bounded wait.
	/// </exception>
	/// <remarks>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter. It talks to the Docker daemon
	/// directly (the same client resolution <see cref="ContainerLabOrphanSweeper"/> uses), not through the helper container.
	/// </remarks>
	internal static async Task<IReadOnlyDictionary<(string NodeName, int ContainerPort), int>> ResolveAssignedHostPortsAsync(
		IReadOnlyDictionary<(string NodeName, int ContainerPort), int> portMap,
		string? prefix,
		string resolvedLabName,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(portMap);
		ArgumentException.ThrowIfNullOrWhiteSpace(resolvedLabName);

		List<(string NodeName, int ContainerPort)> pending = [.. portMap.Where(static entry => entry.Value == DOCKER_ASSIGNED_HOST_PORT).Select(static entry => entry.Key)];
		if (pending.Count == 0)
		{
			return portMap;
		}

		DockerClient client;
		try
		{
			client = new DockerClientBuilder().Build();
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			throw Exceptions.ContainerLabException.Create(
				Exceptions.ContainerLabErrorCodes.DOCKER_DAEMON_UNAVAILABLE,
				"Could not create a Docker client to read back the published host ports of the deployed nodes.",
				ex);
		}

		using (client)
		{
			Dictionary<(string NodeName, int ContainerPort), int> resolved = new(portMap);
			foreach ((string nodeName, int containerPort) in pending)
			{
				string containerName = $"{prefix ?? DEFAULT_PREFIX}-{resolvedLabName}-{nodeName}";
				resolved[(nodeName, containerPort)] = await ReadAssignedHostPortAsync(client, containerName, nodeName, containerPort, cancellationToken).ConfigureAwait(false);
			}

			return resolved;
		}
	}

	/// <summary>
	/// Finds the host port bound to a container port in a container's published-port bindings.
	/// </summary>
	/// <param name="ports">The container's <c>NetworkSettings.Ports</c>, or <see langword="null"/> when it has none yet.</param>
	/// <param name="containerPort">The container port.</param>
	/// <returns>The first bound host port for <c>&lt;containerPort&gt;/tcp</c>, or <see langword="null"/> when the port is not bound (yet).</returns>
	/// <remarks>Internal and unit-tested directly, since it touches no Docker or process state.</remarks>
	internal static int? ExtractHostPort(IDictionary<string, IList<PortBinding>>? ports, int containerPort)
	{
		if (ports is null || !ports.TryGetValue($"{containerPort.ToString(CultureInfo.InvariantCulture)}/tcp", out IList<PortBinding>? bindings) || bindings is null)
		{
			return null;
		}

		foreach (PortBinding binding in bindings)
		{
			if (int.TryParse(binding.HostPort, NumberStyles.None, CultureInfo.InvariantCulture, out int hostPort) && hostPort > 0)
			{
				return hostPort;
			}
		}

		return null;
	}

	private static async Task<int> ReadAssignedHostPortAsync(DockerClient client, string containerName, string nodeName, int containerPort, CancellationToken cancellationToken)
	{
		for (int attempt = 1; attempt <= HOST_PORT_READ_MAX_ATTEMPTS; attempt++)
		{
			try
			{
				ContainerInspectResponse inspect = await client.Containers.InspectContainerAsync(containerName, cancellationToken).ConfigureAwait(false);
				if (ExtractHostPort(inspect.NetworkSettings?.Ports, containerPort) is { } hostPort)
				{
					return hostPort;
				}
			}
			catch (DockerContainerNotFoundException) when (attempt < HOST_PORT_READ_MAX_ATTEMPTS)
			{
				// containerlab reported the node, but the daemon may not list it by name for an instant yet: wait and look again.
			}

			if (attempt < HOST_PORT_READ_MAX_ATTEMPTS)
			{
				await Task.Delay(_hostPortReadRetryDelay, cancellationToken).ConfigureAwait(false);
			}
		}

		throw Exceptions.ContainerLabException.Create(
			Exceptions.ContainerLabErrorCodes.UNKNOWN,
			$"Node '{nodeName}' has no published host port for container port {containerPort.ToString(CultureInfo.InvariantCulture)} after deploy.");
	}
}
