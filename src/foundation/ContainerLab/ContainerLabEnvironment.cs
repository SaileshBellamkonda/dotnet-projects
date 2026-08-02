// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Docker.DotNet;
using Docker.DotNet.Models;

using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;

namespace GoldBull.ContainerLab;

/// <summary>
/// The entry point for deploying and validating containerlab topologies.
/// </summary>
/// <remarks>
/// <para>
/// Wires together the <see cref="Topology"/>, <see cref="Runner"/>, <see cref="Inspect"/>, and
/// <see cref="Exceptions"/> layers into the deploy/validate lifecycle: start the containerlab
/// helper container, render and copy the topology into its shared workdir, run <c>containerlab validate</c>, then
/// (for <see cref="DeployAsync"/> only) <c>deploy</c> and a confirming <c>inspect</c>.
/// </para>
/// <para>
/// <b>Per-deploy isolation.</b> xUnit (and any other test runner) may run multiple tests in parallel, so two
/// concurrent deploys using the same caller-supplied lab name must never collide on the
/// <c>clab-&lt;lab&gt;-&lt;node&gt;</c> container names containerlab derives from it. Every call here appends a
/// short unique suffix to the topology's name before rendering it, and defaults its management network to a
/// per-lab-unique name with <c>Ipv4Subnet = "auto"</c> when the caller did not already set one (confirmed a real,
/// valid literal directly against containerlab's own topology schema). The caller only ever sees the name they
/// originally chose; the resolved (suffixed) name is tracked internally by the returned
/// <see cref="DeployedContainerLab"/>.
/// </para>
/// <para>
/// <b>Host ports.</b> A bare port-number entry in a node's <see cref="Topology.ContainerLabNode.Ports"/> (for example <c>"2222"</c>) is
/// passed to containerlab unchanged, so the Docker daemon itself assigns a random free host port when it creates the node's container. After
/// <c>deploy</c> succeeds, the assigned host port is read back from the Docker API (the node container's <c>NetworkSettings.Ports</c>),
/// because <c>containerlab inspect</c> models no ports. Letting the daemon assign the port is deliberate and not only a convenience: on Rancher
/// Desktop for WSL2, only Docker-assigned host ports are forwarded to the WSL distribution, while an explicitly chosen host port (such as one
/// reserved up front) is silently not forwarded and refuses every connection from the test process.
/// An entry the caller already wrote in <c>"host:container"</c> form is left unchanged and its host port is read directly from the string; it
/// inherits that forwarding limitation on such a setup.
/// </para>
/// <para>
/// <b>Required resilience, not speculative hardening.</b> The early Docker spike found <c>destroy --cleanup</c>
/// failing intermittently on at least one real Docker setup across multiple attempts. Every <c>destroy</c> this
/// type (and <see cref="DeployedContainerLab"/>) runs is therefore wrapped in a small bounded retry that treats a
/// non-zero exit code the same as a thrown exception; Testcontainers/Ryuk and <see cref="ContainerLabOrphanSweeper"/>
/// remain the real backstops regardless.
/// </para>
/// </remarks>
/// <seealso cref="DeployedContainerLab"/>
public static class ContainerLabEnvironment
{
	/// <summary>The port-map value that marks a bare port entry whose host port the Docker daemon assigns and that is read back after the deploy.</summary>
	internal const int DOCKER_ASSIGNED_HOST_PORT = 0;

	internal const string OWNERSHIP_LABEL_KEY = "goldbull.containerlab";
	internal const string RUN_ID_LABEL_KEY = "goldbull.containerlab.run-id";

	private const int DESTROY_MAX_ATTEMPTS = 2;
	private const int HOST_PORT_READ_MAX_ATTEMPTS = 10;
	private const UnixFileModes TOPOLOGY_FILE_PERMISSIONS = UnixFileModes.UserRead | UnixFileModes.UserWrite | UnixFileModes.GroupRead | UnixFileModes.OtherRead;
	private static readonly TimeSpan _destroyRetryDelay = TimeSpan.FromSeconds(2);
	private static readonly TimeSpan _hostPortReadRetryDelay = TimeSpan.FromMilliseconds(300);

	/// <summary>
	/// Deploys a containerlab topology: starts the helper container, validates and deploys the topology, and
	/// confirms the deployed nodes are reported before returning.
	/// </summary>
	/// <param name="topology">The topology to deploy.</param>
	/// <param name="options">The helper container options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the deployed lab's handle.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="topology"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown, before any container is created, when <see cref="Runner.ContainerLabHostOptions.SharedWorkdirBasePath"/> is not an absolute path below <c>/</c>
	/// without <c>.</c>, <c>..</c> or empty segments, or when the name of <paramref name="topology"/> holds a slash.
	/// </exception>
	/// <exception cref="Exceptions.ContainerLabException">
	/// Thrown when the helper container could not be started (coded <see cref="Exceptions.ContainerLabErrorCodes.HELPER_CONTAINER_UNAVAILABLE"/>),
	/// the rendered topology fails <c>containerlab validate</c> (coded <see cref="Exceptions.ContainerLabErrorCodes.INVALID_TOPOLOGY"/>), or
	/// <c>containerlab deploy</c> or the confirming <c>inspect</c> fails (coded <see cref="Exceptions.ContainerLabErrorCodes.COMMAND_FAILED"/>
	/// or <see cref="Exceptions.ContainerLabErrorCodes.UNKNOWN"/>). On any failure after the helper container starts, the lab is torn down
	/// (best-effort) and the helper container disposed before the exception propagates: a failed deploy never leaks a running helper or
	/// partially-deployed nodes.
	/// </exception>
	/// <remarks>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </remarks>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership of the helper container moves to the returned DeployedContainerLab, which disposes it in DisposeAsync; the catch block below disposes it itself on every failure path instead.")]
	public static async Task<DeployedContainerLab> DeployAsync(
		Topology.ContainerLabTopology topology,
		Runner.ContainerLabHostOptions? options = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(topology);
		options ??= new Runner.ContainerLabHostOptions();

		string labId = NewLabId();
		string resolvedLabName = $"{topology.Name}-{labId}";
		string sharedWorkdirHostPath = BuildSharedWorkdirHostPath(options, resolvedLabName);
		string topologyPath = $"{sharedWorkdirHostPath}/{resolvedLabName}.clab.yml";

		Topology.ContainerLabTopology resolved = ResolveTopologyForDeploy(
			topology,
			resolvedLabName,
			labId,
			out IReadOnlyDictionary<(string NodeName, int ContainerPort), int> portMap);

		string document = Topology.ContainerLabTopologyDocumentWriter.Write(resolved);

		Runner.ContainerLabHelperContainer helper = await Runner.ContainerLabHelperContainer.StartAsync(
			sharedWorkdirHostPath, resolvedLabName, options, logger: null, cancellationToken).ConfigureAwait(false);

		try
		{
			await helper.CopyAsync(
				System.Text.Encoding.UTF8.GetBytes(document), topologyPath, owner: 0, group: 0, TOPOLOGY_FILE_PERMISSIONS, cancellationToken)
				.ConfigureAwait(false);

			await RunValidateAsync(helper, topologyPath, cancellationToken).ConfigureAwait(false);

			ExecResult deployResult = await helper.ExecAsync(
				WithContainerlabBinary(Runner.ContainerLabArgumentBuilder.BuildDeploy(topologyPath)), cancellationToken).ConfigureAwait(false);
			if (deployResult.ExitCode != 0)
			{
				throw Exceptions.ContainerLabException.Create(
					Exceptions.ContainerLabErrorCodes.COMMAND_FAILED,
					$"containerlab deploy exited with code {deployResult.ExitCode}: {deployResult.Stderr}");
			}

			await ConfirmNodesReportedAsync(helper, topologyPath, resolved.Prefix, resolvedLabName, resolved.Nodes.Keys, cancellationToken).ConfigureAwait(false);

			IReadOnlyDictionary<(string NodeName, int ContainerPort), int> resolvedPortMap =
				await ResolveAssignedHostPortsAsync(portMap, resolved.Prefix, resolvedLabName, cancellationToken).ConfigureAwait(false);

			return new DeployedContainerLab(helper, resolvedLabName, resolved.Prefix, topologyPath, sharedWorkdirHostPath, resolvedPortMap);
		}
		catch (Exception)
		{
			// Cleanup must run for every failure, including a cancellation after the helper container has already
			// started — otherwise canceling a DeployAsync call mid-flight would leak the helper container, any
			// already-created node containers, and the shared workdir. Both cleanup calls use CancellationToken.None,
			// not the (possibly already-canceled) cancellationToken parameter, matching the pattern
			// DeployedContainerLab.DisposeAsync already uses: best-effort cleanup must never itself be cut short by
			// the same cancellation it exists to clean up after.
			await DestroyBestEffortAsync(helper, topologyPath, CancellationToken.None).ConfigureAwait(false);
			await helper.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>
	/// Validates a containerlab topology without deploying it: starts the helper container, renders and copies the
	/// topology into its shared workdir, and runs <c>containerlab validate</c>.
	/// </summary>
	/// <param name="topology">The topology to validate.</param>
	/// <param name="options">The helper container options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the topology has been confirmed valid.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="topology"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown, before any container is created, when <see cref="Runner.ContainerLabHostOptions.SharedWorkdirBasePath"/> is not an absolute path below <c>/</c>
	/// without <c>.</c>, <c>..</c> or empty segments, or when the name of <paramref name="topology"/> holds a slash.
	/// </exception>
	/// <exception cref="Exceptions.ContainerLabException">
	/// Thrown when the helper container could not be started (coded <see cref="Exceptions.ContainerLabErrorCodes.HELPER_CONTAINER_UNAVAILABLE"/>)
	/// or the rendered topology fails <c>containerlab validate</c> (coded <see cref="Exceptions.ContainerLabErrorCodes.INVALID_TOPOLOGY"/>).
	/// Nothing is ever deployed by this method, so there is nothing to tear down on failure beyond the helper container itself, which this
	/// method always disposes before returning or throwing.
	/// </exception>
	/// <remarks>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </remarks>
	public static async Task ValidateAsync(
		Topology.ContainerLabTopology topology,
		Runner.ContainerLabHostOptions? options = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(topology);
		options ??= new Runner.ContainerLabHostOptions();

		string labId = NewLabId();
		string resolvedLabName = $"{topology.Name}-{labId}";
		string sharedWorkdirHostPath = BuildSharedWorkdirHostPath(options, resolvedLabName);
		string topologyPath = $"{sharedWorkdirHostPath}/{resolvedLabName}.clab.yml";

		Topology.ContainerLabTopology resolved = ResolveTopologyForDeploy(topology, resolvedLabName, labId, out _);
		string document = Topology.ContainerLabTopologyDocumentWriter.Write(resolved);

		Runner.ContainerLabHelperContainer helper = await Runner.ContainerLabHelperContainer.StartAsync(
			sharedWorkdirHostPath, resolvedLabName, options, logger: null, cancellationToken).ConfigureAwait(false);

		try
		{
			await helper.CopyAsync(
				System.Text.Encoding.UTF8.GetBytes(document), topologyPath, owner: 0, group: 0, TOPOLOGY_FILE_PERMISSIONS, cancellationToken)
				.ConfigureAwait(false);

			await RunValidateAsync(helper, topologyPath, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			// Nothing was deployed, so there is nothing for `destroy` to tear down; removing the shared workdir
			// directly is enough to avoid leaking a directory under the configured base path. CancellationToken.None,
			// not the (possibly already-canceled) cancellationToken parameter: a cancellation must not propagate out
			// of this best-effort cleanup and mask the real exception or result.
			await RemoveSharedWorkdirBestEffortAsync(helper, sharedWorkdirHostPath, CancellationToken.None).ConfigureAwait(false);
			await helper.DisposeAsync().ConfigureAwait(false);
		}
	}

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

	/// <summary>
	/// Prepends the <c>containerlab</c> binary name to an argv built by <see cref="Runner.ContainerLabArgumentBuilder"/>.
	/// </summary>
	/// <remarks>
	/// <see cref="Runner.ContainerLabArgumentBuilder"/> deliberately omits the binary name itself (its own tests assert argv
	/// starting with the subcommand, for example <c>["validate", "-t", path]</c>). That is correct when a command runs
	/// through an image's own <c>ENTRYPOINT containerlab</c>, but <see cref="Runner.ContainerLabHelperContainer"/> overrides
	/// the helper's entrypoint to a long-running <c>sleep infinity</c> for keep-alive (see its own remarks), so Docker's
	/// <c>exec</c> always runs a fresh process by its own argv, never through that entrypoint. Every call into the helper
	/// container therefore needs the binary name prepended here, not inside <see cref="Runner.ContainerLabArgumentBuilder"/>
	/// itself, which stays correct and unit-testable on its own terms.
	/// </remarks>
	internal static IList<string> WithContainerlabBinary(IReadOnlyList<string> argv) => ["containerlab", .. argv];

	private static string NewLabId() => Guid.NewGuid().ToString("N")[..8];

	/// <summary>
	/// Builds the shared workdir of one lab, refusing a base path or a lab name that would let it name anything else than a directory of its own below the base.
	/// </summary>
	/// <param name="options">The helper container options that hold the base path.</param>
	/// <param name="resolvedLabName">The per-deploy-unique lab name.</param>
	/// <returns>The host path of the workdir.</returns>
	/// <exception cref="ArgumentException">
	/// Thrown when <see cref="Runner.ContainerLabHostOptions.SharedWorkdirBasePath"/> is not an absolute path below <c>/</c> without <c>.</c>, <c>..</c> or empty
	/// segments, or when <paramref name="resolvedLabName"/> holds a slash.
	/// </exception>
	/// <remarks>
	/// The workdir is removed recursively when the lab ends, so it is checked before any container exists.
	/// </remarks>
	internal static string BuildSharedWorkdirHostPath(Runner.ContainerLabHostOptions options, string resolvedLabName)
	{
		string basePath = options.SharedWorkdirBasePath;
		if (!IsNormalizedDirectoryBelowRoot(basePath))
		{
			throw new ArgumentException(
				$"{nameof(Runner.ContainerLabHostOptions.SharedWorkdirBasePath)} must be an absolute path below '/' without '.', '..' or empty segments, but is '{basePath}'.",
				nameof(options));
		}

		if (resolvedLabName.Contains('/', StringComparison.Ordinal))
		{
			throw new ArgumentException($"The lab name '{resolvedLabName}' must not contain a slash: it names one directory of the shared workdir.", nameof(resolvedLabName));
		}

		return $"{basePath.TrimEnd('/')}/{resolvedLabName}";
	}

	private static bool IsNormalizedDirectoryBelowRoot(string? path)
	{
		if (path is not ['/', _, ..])
		{
			return false;
		}

		// One trailing slash is allowed, as in the default base path.
		ReadOnlySpan<char> segments = path.AsSpan(1);
		if (segments[^1] == '/')
		{
			segments = segments[..^1];
		}

		foreach (Range segment in segments.Split('/'))
		{
			if (segments[segment] is "" or "." or "..")
			{
				return false;
			}
		}

		return true;
	}

	private static async Task RunValidateAsync(Runner.ContainerLabHelperContainer helper, string topologyPath, CancellationToken cancellationToken)
	{
		ExecResult validateResult = await helper.ExecAsync(
			WithContainerlabBinary(Runner.ContainerLabArgumentBuilder.BuildValidate(topologyPath)), cancellationToken).ConfigureAwait(false);
		if (validateResult.ExitCode != 0)
		{
			throw Exceptions.ContainerLabException.Create(
				Exceptions.ContainerLabErrorCodes.INVALID_TOPOLOGY,
				$"containerlab validate rejected the topology (exit {validateResult.ExitCode}): {validateResult.Stdout} {validateResult.Stderr}");
		}
	}

	// For the dict-keyed shape, `inspect --format json` reports a node's `name` field as the FULL container name
	// containerlab derives (`<prefix>-<lab>-<node>`, prefix defaulting to "clab" when the topology does not set
	// one), never the bare topology node name, so the nodes are compared by that full name. The brief bounded retry
	// covers the small gap that can remain between `deploy` returning and `inspect` reflecting every node.
	private const int CONFIRM_NODES_MAX_ATTEMPTS = 3;
	private const string DEFAULT_PREFIX = "clab";
	private static readonly TimeSpan _confirmNodesRetryDelay = TimeSpan.FromSeconds(1);

	private static async Task ConfirmNodesReportedAsync(
		Runner.ContainerLabHelperContainer helper,
		string topologyPath,
		string? prefix,
		string resolvedLabName,
		IEnumerable<string> expectedNodeNames,
		CancellationToken cancellationToken)
	{
		List<string> expectedContainerNames = [.. expectedNodeNames.Select(nodeName => $"{prefix ?? DEFAULT_PREFIX}-{resolvedLabName}-{nodeName}")];
		string lastStdout = string.Empty;

		for (int attempt = 1; attempt <= CONFIRM_NODES_MAX_ATTEMPTS; attempt++)
		{
			ExecResult inspectResult = await helper.ExecAsync(
				WithContainerlabBinary(Runner.ContainerLabArgumentBuilder.BuildInspect(topologyPath)), cancellationToken).ConfigureAwait(false);
			if (inspectResult.ExitCode != 0)
			{
				throw Exceptions.ContainerLabException.Create(
					Exceptions.ContainerLabErrorCodes.COMMAND_FAILED,
					$"containerlab inspect exited with code {inspectResult.ExitCode}: {inspectResult.Stderr}");
			}

			lastStdout = inspectResult.Stdout;
			IReadOnlyList<Inspect.ContainerLabNodeStatus> nodes = ParseInspectNodes(lastStdout);
			HashSet<string> reportedNames = new(nodes.Select(static node => node.Name), StringComparer.Ordinal);
			if (expectedContainerNames.TrueForAll(reportedNames.Contains))
			{
				return;
			}

			if (attempt < CONFIRM_NODES_MAX_ATTEMPTS)
			{
				await Task.Delay(_confirmNodesRetryDelay, cancellationToken).ConfigureAwait(false);
			}
		}

		throw Exceptions.ContainerLabException.Create(
			Exceptions.ContainerLabErrorCodes.UNKNOWN,
			$"containerlab deploy succeeded but not every expected node was reported by inspect after {CONFIRM_NODES_MAX_ATTEMPTS} attempt(s). Raw stdout of the last attempt: {lastStdout}");
	}

	/// <summary>
	/// Parses <c>containerlab inspect --format json</c> output, which may be either a flat array of nodes or an
	/// object keyed by lab name whose values are arrays of nodes (the raw wire shape is unverified; both are
	/// registered in <see cref="Inspect.ContainerLabJsonContext"/>).
	/// </summary>
	internal static IReadOnlyList<Inspect.ContainerLabNodeStatus> ParseInspectNodes(string stdout)
	{
		try
		{
			List<Inspect.ContainerLabNodeStatus>? flat = JsonSerializer.Deserialize(
				stdout, Inspect.ContainerLabJsonContext.Instance.ListContainerLabNodeStatus);
			if (flat is not null)
			{
				return flat;
			}
		}
		catch (JsonException)
		{
			// Fall through to the keyed-object shape below.
		}

		try
		{
			Dictionary<string, List<Inspect.ContainerLabNodeStatus>>? keyed = JsonSerializer.Deserialize(
				stdout, Inspect.ContainerLabJsonContext.Instance.DictionaryStringListContainerLabNodeStatus);
			if (keyed is not null)
			{
				return [.. keyed.Values.SelectMany(static list => list)];
			}
		}
		catch (JsonException)
		{
			// Neither candidate shape matched; the caller surfaces this as ContainerLabErrorCodes.UNKNOWN.
		}

		throw Exceptions.ContainerLabException.Create(
			Exceptions.ContainerLabErrorCodes.UNKNOWN,
			"containerlab inspect --format json output matched neither candidate wire shape this library models.");
	}

	/// <summary>
	/// Runs <c>containerlab destroy --cleanup</c> with a small bounded retry, logging (nowhere, today — a future
	/// piece may add a logger parameter) and swallowing every failure: this is defense-in-depth cleanup, never
	/// something a caller should have to handle. Testcontainers/Ryuk and <see cref="ContainerLabOrphanSweeper"/> are
	/// the real backstops regardless of whether this method's own retries succeed.
	/// </summary>
	/// <remarks>
	/// A non-zero <see cref="ExecResult.ExitCode"/> from the exec call is treated exactly like a thrown exception:
	/// both go through the same bounded retry/give-up/delay sequence below, rather than a non-zero exit being
	/// mistaken for success (the early Docker spike found <c>destroy --cleanup</c> failing this way, not just throwing,
	/// on at least one real Docker setup).
	/// </remarks>
	internal static async Task DestroyBestEffortAsync(Runner.ContainerLabHelperContainer helper, string topologyPath, CancellationToken cancellationToken)
	{
		for (int attempt = 1; attempt <= DESTROY_MAX_ATTEMPTS; attempt++)
		{
			try
			{
				ExecResult result = await helper.ExecAsync(WithContainerlabBinary(Runner.ContainerLabArgumentBuilder.BuildDestroy(topologyPath)), cancellationToken).ConfigureAwait(false);
				if (result.ExitCode == 0)
				{
					return;
				}
			}
			catch (Exception ex) when (ex is not OperationCanceledException)
			{
				// Falls through to the same give-up/delay tail below as a non-zero exit code: neither is treated as success.
			}

			if (attempt == DESTROY_MAX_ATTEMPTS)
			{
				return;
			}

			try
			{
				await Task.Delay(_destroyRetryDelay, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				return;
			}
		}
	}

	private static async Task RemoveSharedWorkdirBestEffortAsync(Runner.ContainerLabHelperContainer helper, string sharedWorkdirHostPath, CancellationToken cancellationToken)
	{
		try
		{
			await helper.ExecAsync(["rm", "-rf", sharedWorkdirHostPath], cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			// Best-effort: a leaked workdir under the configured base path is a known, accepted risk.
			// ContainerLabOrphanSweeper deliberately does not cover this directory (see its own remarks) — only
			// containers and networks.
		}
	}
}
