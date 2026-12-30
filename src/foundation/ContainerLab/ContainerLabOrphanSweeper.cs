// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Docker.DotNet;
using Docker.DotNet.Models;

namespace GoldBull.ContainerLab;

/// <summary>
/// Finds and force-removes the containers and management networks of every lab this library owns but failed to clean up itself
/// — the orphan-removal backstop for a crashed process (once its helper container is gone, which leaves the node
/// containers and the network behind), a canceled <see cref="ContainerLabEnvironment.DeployAsync"/> call, or a
/// <c>containerlab destroy</c> that silently exited non-zero. A lab whose helper container is still alive, and whose owning process has not ended, is in use and is never
/// touched.
/// </summary>
/// <remarks>
/// <para>
/// Talks to the Docker daemon directly via <c>Docker.DotNet</c> (as
/// <see cref="Runner.ContainerLabEngineContainer"/> does), never through a containerlab helper container — there is nothing to deploy or
/// validate here, only Docker resources to list and remove. The client is built with
/// <c>new DockerClientBuilder().Build()</c>, which resolves the Docker endpoint using the same precedence as the
/// <c>docker</c> CLI itself (environment variables, the active Docker context, then the platform default).
/// </para>
/// <para>
/// <b>Algorithm.</b> (1) Lists every container (running or not) carrying the <see cref="ContainerLabEnvironment.OWNERSHIP_LABEL_KEY"/>
/// label (any value — a key-exists filter), reading each one's label value as the lab name it belongs to and, when
/// present, <see cref="ContainerLabEnvironment.RUN_ID_LABEL_KEY"/>'s value as that lab's ID (the run-id label is only
/// ever set on node containers, not on the helper container itself, so its absence on some matches is expected and
/// handled, not an error). A container with the ownership label and <b>without</b> the run-id label is that lab's
/// helper container; a lab with a live helper container (see <see cref="IsLiveHelperState"/>) is in use and is left out of
/// everything below, so only orphaned labs — those with no live helper — are swept. An exited or dead helper counts as
/// gone, and so does a helper whose <see cref="ContainerLabEnvironment.OWNER_LABEL_KEY"/> label names a process that has ended.
/// (2) For each distinct orphaned lab name, lists containers a second time, filtered
/// on containerlab's own auto-injected <c>containerlab=&lt;lab-name&gt;</c> label — an exact key<c>=</c>value match,
/// scoped to a lab name step 1 already confirmed this library owns, <b>never</b> a bare, host-wide match on the
/// <c>containerlab</c> key alone, which could catch an unrelated, hand-run containerlab lab on a shared Docker host
/// — and unions the results into the removal set. (3) Force-removes every container in the unioned set,
/// swallowing a per-item failure (already removed, a 404, or any other error) so one failure never stops the rest,
/// mirroring <see cref="ContainerLabEnvironment.DestroyBestEffortAsync(Runner.ContainerLabHelperContainer, string, CancellationToken)"/>'s
/// own best-effort philosophy. (4) Lists every network on the daemon and removes each one whose name is
/// <c>clab-mgmt-&lt;labId&gt;</c> for a <c>labId</c> step 1 collected from an orphaned lab — the default management network name
/// <see cref="ContainerLabEnvironment.ResolveTopologyForDeploy"/> generates — same best-effort swallow (a network
/// with live endpoints errors on removal; that is expected when its containers' own removal above failed).
/// </para>
/// <para>
/// <b>Scope.</b> Does not sweep the shared-workdir directories <see cref="ContainerLabEnvironment"/> creates under
/// <see cref="Runner.ContainerLabHostOptions.SharedWorkdirBasePath"/> — a deliberate, documented scope cut (a
/// leaked host directory is a lower-value problem than a leaked running container or network, and removing it
/// would need its own exec/container against the daemon's filesystem, not plain <c>System.IO</c> from this
/// process). Does not sweep a lab's own caller-supplied <see cref="Topology.ContainerLabTopology.Mgmt"/> network
/// either, only the default <c>clab-mgmt-&lt;labId&gt;</c> name <see cref="ContainerLabEnvironment"/> generates
/// when the caller did not set one.
/// </para>
/// <para>
/// <b>Safe to run while other labs are in use.</b> A lab is swept only when it has no live helper container, and the
/// helper container is what keeps a lab alive: it exists before any node and until the lab is destroyed or its owning
/// it is removed. So a lab that a concurrently running test or process is
/// deploying, exercising, or tearing down (on this daemon, from any test assembly or the NetTiller integration tier) is
/// skipped, and only a lab whose helper container is gone is removed. The helper counts as live in the states listed at
/// <see cref="IsLiveHelperState"/>, which deliberately include <c>created</c> (a helper in the middle of being started)
/// so that a sweep never removes a helper out from under a deploy that is still starting it. A lab whose owning process was killed keeps
/// its running helper; a sweep removes it with the lab when it can tell that the process ended, which it can only for a
/// process of the same machine, PID namespace and WSL distribution as its own (or of this distribution before its last
/// restart). Nothing sweeps on its own: a caller runs it.
/// </para>
/// </remarks>
/// <seealso cref="ContainerLabOrphanSweepResult"/>
/// <seealso cref="ContainerLabEnvironment"/>
public static class ContainerLabOrphanSweeper
{
	private const string CONTAINERLAB_LABEL_KEY = "containerlab";
	private const string LABEL_FILTER_KEY = "label";
	private const string MGMT_NETWORK_PREFIX = "clab-mgmt-";

	/// <summary>
	/// Finds and force-removes the containers and default management networks of every orphaned lab this library owns (a lab with no
	/// live helper container) on the Docker daemon this process resolves by default, leaving every lab that is in use untouched.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what was actually removed (empty when every lab found is in use).</returns>
	/// <exception cref="Exceptions.ContainerLabException">
	/// Thrown with code <see cref="Exceptions.ContainerLabErrorCodes.DOCKER_DAEMON_UNAVAILABLE"/> when the Docker client could not be created or the
	/// first container listing fails — for example the daemon is unreachable. No containerlab helper container is involved in this path at all,
	/// matching that code's own documented intent ("...for a reason unrelated to the helper container's own startup sequence"). Every later,
	/// per-item failure (a second lab-scoped listing, a single container removal, a single network removal) is swallowed instead of thrown; see
	/// this type's own remarks.
	/// </exception>
	/// <remarks>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter. See this type's class-level
	/// remarks for the full algorithm and why it is safe to call while other labs are in use.
	/// </remarks>
	public static async Task<ContainerLabOrphanSweepResult> SweepOrphansAsync(CancellationToken cancellationToken = default)
	{
		DockerClient client;
		try
		{
			client = new DockerClientBuilder().Build();
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			throw Exceptions.ContainerLabException.Create(
				Exceptions.ContainerLabErrorCodes.DOCKER_DAEMON_UNAVAILABLE,
				"Could not create a Docker client to sweep goldbull.containerlab-owned resources.",
				ex);
		}

		using (client)
		{
			IList<ContainerListResponse> ownedContainers;
			try
			{
				ownedContainers = await client.Containers.ListContainersAsync(
					new ContainersListParameters
					{
						All = true,
						Filters = new Dictionary<string, IDictionary<string, bool>>
						{
							[LABEL_FILTER_KEY] = new Dictionary<string, bool> { [ContainerLabEnvironment.OWNERSHIP_LABEL_KEY] = true },
						},
					},
					cancellationToken).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is not OperationCanceledException)
			{
				throw Exceptions.ContainerLabException.Create(
					Exceptions.ContainerLabErrorCodes.DOCKER_DAEMON_UNAVAILABLE,
					"Listing goldbull.containerlab-owned containers failed.",
					ex);
			}

			(HashSet<string> containerIds, HashSet<string> labNames, HashSet<string> labIds) = SelectOrphans(ownedContainers);

			foreach (string labName in labNames)
			{
				IList<ContainerListResponse> labContainers;
				try
				{
					labContainers = await client.Containers.ListContainersAsync(
						new ContainersListParameters
						{
							All = true,
							Filters = new Dictionary<string, IDictionary<string, bool>>
							{
								[LABEL_FILTER_KEY] = new Dictionary<string, bool> { [$"{CONTAINERLAB_LABEL_KEY}={labName}"] = true },
							},
						},
						cancellationToken).ConfigureAwait(false);
				}
				catch (Exception ex) when (ex is not OperationCanceledException)
				{
					// Best-effort, same philosophy as every later removal below: this lab name's containerlab-native
					// containers are simply not unioned in; the ownership-label pass above still drives removal.
					continue;
				}

				foreach (ContainerListResponse container in labContainers)
				{
					if (!string.IsNullOrEmpty(container.ID))
					{
						containerIds.Add(container.ID);
					}
				}
			}

			List<string> removedContainerIds = [];
			foreach (string containerId in containerIds)
			{
				try
				{
					await client.Containers.RemoveContainerAsync(containerId, new ContainerRemoveParameters { Force = true }, cancellationToken).ConfigureAwait(false);
					removedContainerIds.Add(containerId);
				}
				catch (Exception ex) when (ex is not OperationCanceledException)
				{
					// Best-effort: already removed, a 404, or any other per-item failure must never stop the rest.
				}
			}

			List<string> removedNetworkIds = [];
			if (labIds.Count > 0)
			{
				IList<NetworkResponse> networks;
				try
				{
					networks = await client.Networks.ListNetworksAsync(new NetworksListParameters(), cancellationToken).ConfigureAwait(false);
				}
				catch (Exception ex) when (ex is not OperationCanceledException)
				{
					networks = [];
				}

				foreach (NetworkResponse network in networks)
				{
					if (!IsOwnedManagementNetwork(network.Name, labIds))
					{
						continue;
					}

					try
					{
						await client.Networks.DeleteNetworkAsync(network.ID, cancellationToken).ConfigureAwait(false);
						removedNetworkIds.Add(network.ID);
					}
					catch (Exception ex) when (ex is not OperationCanceledException)
					{
						// Best-effort: a network still "in use" (its containers' own removal above failed, or is
						// still settling on the daemon) errors here; swallow and move on, same philosophy as above.
					}
				}
			}

			return new ContainerLabOrphanSweepResult
			{
				RemovedContainerIds = removedContainerIds,
				RemovedNetworkIds = removedNetworkIds,
			};
		}
	}

	/// <summary>
	/// Whether a container state (as <c>docker ps</c> reports it) means the container still keeps its lab alive.
	/// </summary>
	/// <param name="state">The container's <see cref="ContainerListResponse.State"/>, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> for <c>running</c>, <c>restarting</c>, <c>paused</c> and <c>created</c> (compared without regard to case); <see langword="false"/> for <c>exited</c>, <c>dead</c>, <c>removing</c>, an empty or unknown state, and <see langword="null"/>.</returns>
	/// <remarks>
	/// Pure and Docker-free. The alive set is deliberately wider than "running": <c>created</c> is a helper that Docker has made but not started yet — which
	/// happens during the helper's own start retries — and sweeping it would break the deploy that is starting it; <c>restarting</c> and <c>paused</c> are
	/// still processes that hold the lab. An exited or dead helper is gone for this purpose.
	/// </remarks>
	internal static bool IsLiveHelperState(string? state) =>
		string.Equals(state, "running", StringComparison.OrdinalIgnoreCase)
		|| string.Equals(state, "restarting", StringComparison.OrdinalIgnoreCase)
		|| string.Equals(state, "paused", StringComparison.OrdinalIgnoreCase)
		|| string.Equals(state, "created", StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// Finds the lab names that have a live helper container: a container carrying <see cref="ContainerLabEnvironment.OWNERSHIP_LABEL_KEY"/> but not
	/// <see cref="ContainerLabEnvironment.RUN_ID_LABEL_KEY"/> (node containers carry both), in a live state (see <see cref="IsLiveHelperState"/>).
	/// </summary>
	/// <param name="containers">The containers to inspect.</param>
	/// <returns>The names of the labs that are in use, using an ordinal string comparer.</returns>
	/// <remarks>
	/// Pure and Docker-free, factored out specifically so it is unit-testable without a Docker daemon. A node container never makes its lab live, however
	/// alive it is: only the helper does, because the helper stands for the process that deployed the lab, while the nodes outlive it. A helper
	/// whose owner label names a process that has ended does not either; a helper without that label counts by its state alone.
	/// </remarks>
	internal static HashSet<string> FindLiveLabNames(IEnumerable<ContainerListResponse> containers)
	{
		ArgumentNullException.ThrowIfNull(containers);

		HashSet<string> liveLabNames = new(StringComparer.Ordinal);
		foreach (ContainerListResponse container in containers)
		{
			if (container.Labels is null
				|| !container.Labels.TryGetValue(ContainerLabEnvironment.OWNERSHIP_LABEL_KEY, out string? labName)
				|| string.IsNullOrWhiteSpace(labName)
				|| (container.Labels.TryGetValue(ContainerLabEnvironment.RUN_ID_LABEL_KEY, out string? labId) && !string.IsNullOrWhiteSpace(labId))
				|| !IsLiveHelperState(container.State)
				|| (container.Labels.TryGetValue(ContainerLabEnvironment.OWNER_LABEL_KEY, out string? owner) && Runner.ContainerLabOwner.IsGone(owner)))
			{
				continue;
			}

			liveLabNames.Add(labName);
		}

		return liveLabNames;
	}

	/// <summary>
	/// Selects what a sweep may remove from a set of containers already confirmed (by the caller) to carry <see cref="ContainerLabEnvironment.OWNERSHIP_LABEL_KEY"/>:
	/// the containers, lab names and lab IDs of the labs that have no live helper container.
	/// </summary>
	/// <param name="containers">The containers to inspect, in any state.</param>
	/// <returns>The three extracted sets, each using an ordinal string comparer, covering orphaned labs only.</returns>
	/// <remarks>
	/// Pure and Docker-free, factored out specifically so it is unit-testable without a Docker daemon. A container whose lab has a live helper
	/// (see <see cref="FindLiveLabNames"/>) is skipped entirely — helper, nodes and all. A container whose label value is blank belongs to no lab that could
	/// be live, so it is selected as before. Everything else goes through <see cref="ExtractOwnership"/>.
	/// </remarks>
	internal static (HashSet<string> ContainerIds, HashSet<string> LabNames, HashSet<string> LabIds) SelectOrphans(IEnumerable<ContainerListResponse> containers)
	{
		ArgumentNullException.ThrowIfNull(containers);

		List<ContainerListResponse> all = [.. containers];
		HashSet<string> liveLabNames = FindLiveLabNames(all);

		return ExtractOwnership(all.Where(container =>
			container.Labels is null
			|| !container.Labels.TryGetValue(ContainerLabEnvironment.OWNERSHIP_LABEL_KEY, out string? labName)
			|| string.IsNullOrWhiteSpace(labName)
			|| !liveLabNames.Contains(labName)));
	}

	/// <summary>
	/// Extracts the owned container IDs, the distinct lab names, and the distinct lab IDs from a set of containers
	/// already confirmed (by the caller) to carry <see cref="ContainerLabEnvironment.OWNERSHIP_LABEL_KEY"/>.
	/// </summary>
	/// <param name="containers">The containers to inspect.</param>
	/// <returns>The three extracted sets, each using an ordinal string comparer.</returns>
	/// <remarks>
	/// Pure and Docker-free, factored out specifically so it is unit-testable without a Docker daemon: a container
	/// missing an ID is skipped entirely, and a container missing one of the two labels (the run-id label is never
	/// set on the helper container itself — see this sweeper's class-level remarks) contributes whichever of the
	/// two it does carry, never both-or-nothing.
	/// </remarks>
	internal static (HashSet<string> ContainerIds, HashSet<string> LabNames, HashSet<string> LabIds) ExtractOwnership(IEnumerable<ContainerListResponse> containers)
	{
		ArgumentNullException.ThrowIfNull(containers);

		HashSet<string> containerIds = new(StringComparer.Ordinal);
		HashSet<string> labNames = new(StringComparer.Ordinal);
		HashSet<string> labIds = new(StringComparer.Ordinal);

		foreach (ContainerListResponse container in containers)
		{
			if (string.IsNullOrEmpty(container.ID))
			{
				continue;
			}

			containerIds.Add(container.ID);

			if (container.Labels is null)
			{
				continue;
			}

			if (container.Labels.TryGetValue(ContainerLabEnvironment.OWNERSHIP_LABEL_KEY, out string? labName) && !string.IsNullOrWhiteSpace(labName))
			{
				labNames.Add(labName);
			}

			if (container.Labels.TryGetValue(ContainerLabEnvironment.RUN_ID_LABEL_KEY, out string? labId) && !string.IsNullOrWhiteSpace(labId))
			{
				labIds.Add(labId);
			}
		}

		return (containerIds, labNames, labIds);
	}

	/// <summary>
	/// Determines whether a network's name is the default management network of one of the given, already-confirmed-owned lab IDs.
	/// </summary>
	/// <param name="networkName">The network's name, or <see langword="null"/>.</param>
	/// <param name="labIds">The lab IDs this sweep has already confirmed it owns.</param>
	/// <returns><see langword="true"/> when <paramref name="networkName"/> is <c>clab-mgmt-&lt;labId&gt;</c> for one of <paramref name="labIds"/>; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// Pure and Docker-free, factored out specifically so it is unit-testable without a Docker daemon. Matching is scoped to a lab ID this sweep
	/// already confirmed ownership of via the container-label pass, never a bare prefix match against every <c>clab-mgmt-*</c> network on the host —
	/// the same ownership-scoping discipline the container-removal pass applies.
	/// </remarks>
	internal static bool IsOwnedManagementNetwork(string? networkName, IReadOnlySet<string> labIds)
	{
		ArgumentNullException.ThrowIfNull(labIds);

		if (string.IsNullOrEmpty(networkName) || !networkName.StartsWith(MGMT_NETWORK_PREFIX, StringComparison.Ordinal))
		{
			return false;
		}

		string labId = networkName[MGMT_NETWORK_PREFIX.Length..];
		return labIds.Contains(labId);
	}
}
