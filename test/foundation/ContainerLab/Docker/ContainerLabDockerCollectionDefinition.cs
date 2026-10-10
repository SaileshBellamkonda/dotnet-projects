// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Docker;

/// <summary>
/// Declares the shared, non-parallel xUnit test collection every Docker-gated test class in this project belongs to.
/// </summary>
/// <remarks>
/// <para>
/// Every <c>[Trait("Category","Docker")]</c> test class in this project joins this same, non-parallelized collection
/// (<see cref="CollectionDefinitionAttribute.DisableParallelization"/>) via <c>[Collection(NAME)]</c>, for two reasons. First, labs deploy one after another,
/// which keeps simultaneous deploys from competing for one daemon's CPU and mounts (the helper's bind-mount race itself is fixed at its root cause, see docs/dev/containerlab/testing.md section 15). Second,
/// <c>ContainerLabOrphanSweeperDockerDaemonUnavailableTests</c> joins it too, because it changes the process-wide <c>DOCKER_HOST</c> variable for a moment:
/// no caller of the Docker engine probe (the fixtures of these classes) may run while it is changed.
/// </para>
/// <para>
/// Serial execution is no longer needed to protect a lab from the sweeper: <see cref="ContainerLabOrphanSweeper.SweepOrphansAsync(CancellationToken)"/> removes only labs
/// whose helper container is gone, never one that is in use.
/// </para>
/// </remarks>
[CollectionDefinition(NAME, DisableParallelization = true)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers collection definitions by scanning public types.")]
public sealed class ContainerLabDockerCollectionDefinition
{
	/// <summary>The collection name every Docker-gated test class in this project references via <see cref="CollectionAttribute"/>.</summary>
	public const string NAME = "ContainerLab Docker";
}
