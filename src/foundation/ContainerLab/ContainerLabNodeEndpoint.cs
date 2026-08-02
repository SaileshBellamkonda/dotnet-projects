// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab;

/// <summary>
/// A reachable host/port pair for one published container port of a deployed node.
/// </summary>
/// <remarks>
/// <para>
/// Returned by <see cref="DeployedContainerLab.GetNodeEndpoint(string, int)"/>. <see cref="Host"/> is always the
/// containerlab helper container's own reachable hostname (which honors <c>TESTCONTAINERS_HOST_OVERRIDE</c>), never
/// a hardcoded <c>"127.0.0.1"</c> literal, and <see cref="Port"/> is the host port Docker actually assigned for the
/// requested node and container port — never a management-network IP address, which early research found
/// unreachable from the test process on at least one real Docker setup (Rancher Desktop/WSL2).
/// </para>
/// </remarks>
/// <seealso cref="DeployedContainerLab"/>
public sealed record ContainerLabNodeEndpoint
{
	/// <summary>Gets the reachable host.</summary>
	/// <value>The containerlab helper container's own hostname.</value>
	public required string Host { get; init; }

	/// <summary>Gets the reachable host port.</summary>
	/// <value>The host port Docker assigned for the requested node's container port.</value>
	public required int Port { get; init; }
}
