// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Wait;

/// <summary>
/// Determines whether a containerlab node is ready to use, probed at its reachable published endpoint.
/// </summary>
/// <remarks>
/// <para>
/// Deliberately not a copy of Testcontainers' own <c>IWaitUntil</c>: that interface probes a container's internal state through the Docker API (for example its
/// health check or log output), a target reached through the Docker daemon. An implementation of this interface instead opens a real TCP connection to
/// <see cref="ContainerLabNodeEndpoint.Host"/>/<see cref="ContainerLabNodeEndpoint.Port"/> from the calling process — the same published-port endpoint
/// <c>DeployedContainerLab.GetNodeEndpoint</c> (a different layer, not part of this folder) returns — and there is no Docker API involved at all.
/// </para>
/// <para>
/// containerlab's own <c>running</c> container state is not the same as "the node finished booting," which is why this check exists at all. Implementations
/// are composed by the caller after a lab has been deployed, typically through <see cref="ContainerLabWaitStrategyExtensions.WaitUntilReadyAsync"/>, which polls
/// <see cref="IsReadyAsync"/> on an interval until it returns <see langword="true"/> or a timeout elapses. Built-in implementations: <see cref="TcpPortOpenWaitStrategy"/>,
/// <see cref="SshBannerWaitStrategy"/>, and <see cref="DelegateWaitStrategy"/> for arbitrary custom checks.
/// </para>
/// </remarks>
/// <seealso cref="ContainerLabWaitStrategyExtensions"/>
/// <seealso cref="ContainerLabNodeEndpoint"/>
public interface IContainerLabWaitStrategy
{
	/// <summary>
	/// Determines whether the node at <paramref name="endpoint"/> is currently ready.
	/// </summary>
	/// <param name="endpoint">The reachable host/port pair to probe.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the node is currently ready; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// <para>
	/// A single call represents one probe attempt, not a wait loop: it returns as soon as the current state is known, whether or not the node is ready. Polling
	/// and timeout behavior belong to the caller, for example through <see cref="ContainerLabWaitStrategyExtensions.WaitUntilReadyAsync"/>.
	/// </para>
	/// </remarks>
	Task<bool> IsReadyAsync(ContainerLabNodeEndpoint endpoint, CancellationToken cancellationToken = default);
}
