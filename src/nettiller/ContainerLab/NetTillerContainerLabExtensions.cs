// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.ContainerLab;

/// <summary>
/// Bridges a deployed containerlab lab node directly into a <see cref="NetTillerOptions"/> connection target.
/// </summary>
/// <remarks>
/// Lets a caller go straight from <see cref="ContainerLabEnvironment.DeployAsync"/> to opening a NetTiller session
/// against one of the deployed nodes, without hand-wiring the published SSH port
/// <see cref="DeployedContainerLab.GetNodeEndpoint(string, int)"/> already resolved for it.
/// </remarks>
public static class NetTillerContainerLabExtensions
{
	/// <summary>
	/// Resolves a deployed containerlab node's published SSH port into a ready <see cref="NetTillerOptions"/> connection target.
	/// </summary>
	/// <param name="deployedContainerLab">The deployed lab to resolve the node endpoint from.</param>
	/// <param name="nodeName">The bare topology node name.</param>
	/// <param name="containerPort">The container port the node published its SSH server on.</param>
	/// <returns>
	/// A <see cref="NetTillerOptions"/> whose <see cref="NetTillerOptions.Host"/> and <see cref="NetTillerOptions.Port"/> are set to the
	/// resolved, reachable endpoint; every other option is left at its default.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="deployedContainerLab"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="nodeName"/> is <see langword="null"/>, empty, or whitespace, or when
	/// <paramref name="nodeName"/>/<paramref name="containerPort"/> was not a port entry of the deployed topology.
	/// </exception>
	/// <exception cref="ObjectDisposedException">Thrown when <paramref name="deployedContainerLab"/> has already been disposed.</exception>
	public static NetTillerOptions ToNetTillerOptions(this DeployedContainerLab deployedContainerLab, string nodeName, int containerPort)
	{
		ArgumentNullException.ThrowIfNull(deployedContainerLab);
		ArgumentException.ThrowIfNullOrWhiteSpace(nodeName);

		return ResolveNetTillerOptions(deployedContainerLab.GetNodeEndpoint(nodeName, containerPort));
	}

	/// <summary>
	/// Maps a resolved node endpoint to a <see cref="NetTillerOptions"/> connection target.
	/// </summary>
	/// <param name="endpoint">The resolved, reachable node endpoint.</param>
	/// <returns>A <see cref="NetTillerOptions"/> with <see cref="NetTillerOptions.Host"/>/<see cref="NetTillerOptions.Port"/> set from <paramref name="endpoint"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="endpoint"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Factored out of <see cref="ToNetTillerOptions(DeployedContainerLab, string, int)"/>, the same way
	/// <c>ContainerLabEnvironment.ResolveTopologyForDeploy</c> factors its own pure logic out of Docker-coupled code, so the mapping
	/// is unit-testable without a real deployed lab: <see cref="DeployedContainerLab"/>'s constructor is internal, but
	/// <see cref="ContainerLabNodeEndpoint"/> is a plain public record a test can construct directly.
	/// </remarks>
	internal static NetTillerOptions ResolveNetTillerOptions(ContainerLabNodeEndpoint endpoint)
	{
		ArgumentNullException.ThrowIfNull(endpoint);

		return new NetTillerOptions
		{
			Host = endpoint.Host,
			Port = endpoint.Port,
		};
	}
}
