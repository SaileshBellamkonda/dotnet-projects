// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Docker.DotNet;
using Docker.DotNet.Models;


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
/// non-zero exit code the same as a thrown exception; <see cref="ContainerLabOrphanSweeper"/>
/// remain the real backstops regardless.
/// </para>
/// </remarks>
/// <seealso cref="DeployedContainerLab"/>
public static partial class ContainerLabEnvironment
{
	internal const string OWNERSHIP_LABEL_KEY = "goldbull.containerlab";
	internal const string RUN_ID_LABEL_KEY = "goldbull.containerlab.run-id";

	// On helper containers only: the process that started them (see Runner.ContainerLabOwner).
	internal const string OWNER_LABEL_KEY = "goldbull.containerlab.owner";
	private const UnixFileMode TOPOLOGY_FILE_PERMISSIONS = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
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

			ContainerLabCommandResult deployResult = await helper.ExecAsync(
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
		ContainerLabCommandResult validateResult = await helper.ExecAsync(
			WithContainerlabBinary(Runner.ContainerLabArgumentBuilder.BuildValidate(topologyPath)), cancellationToken).ConfigureAwait(false);
		if (validateResult.ExitCode != 0)
		{
			throw Exceptions.ContainerLabException.Create(
				Exceptions.ContainerLabErrorCodes.INVALID_TOPOLOGY,
				$"containerlab validate rejected the topology (exit {validateResult.ExitCode}): {validateResult.Stdout} {validateResult.Stderr}");
		}
	}
	private static readonly TimeSpan _confirmNodesRetryDelay = TimeSpan.FromSeconds(1);
}
