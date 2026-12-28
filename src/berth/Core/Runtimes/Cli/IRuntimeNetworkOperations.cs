#nullable enable

using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Clients;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// The network operations of a runtime.
/// </summary>
internal interface IRuntimeNetworkOperations
{
	/// <summary>
	/// Lists the networks.
	/// </summary>
	/// <param name="filters">The filters, or <see langword="null" /> for every entry.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the networks.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task<IReadOnlyList<Models.NetworkResponse>> ListAsync(FilterByProperty? filters, CancellationToken cancellationToken = default);

	/// <summary>
	/// Inspects one network.
	/// </summary>
	/// <param name="id">The network ID or name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the network.</returns>
	/// <exception cref="Models.DockerNetworkNotFoundException">The network does not exist.</exception>
	Task<Models.NetworkResponse> InspectAsync(string id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Creates a network.
	/// </summary>
	/// <param name="parameters">The create request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the network ID or name.</returns>
	/// <exception cref="RuntimeSettingNotSupportedException">The runtime cannot apply a setting.</exception>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task<string> CreateAsync(Models.NetworksCreateParameters parameters, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deletes a network.
	/// </summary>
	/// <param name="id">The network ID or name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that completes when the network is gone.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task DeleteAsync(string id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Gets the gateway and the subnet of a network.
	/// </summary>
	/// <param name="id">The network ID or name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the gateway and the subnet.</returns>
	/// <exception cref="NotSupportedException">The runtime does not report them.</exception>
	Task<(IPAddress Gateway, IPNetwork Subnet)> GetAddressAsync(string id, CancellationToken cancellationToken = default)
		=> throw new NotSupportedException("This runtime does not report the addresses of a network.");

	/// <summary>
	/// Connects a container to a network.
	/// </summary>
	/// <param name="networkId">The network ID or name.</param>
	/// <param name="containerId">The container ID or name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that completes when the container is connected.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task ConnectAsync(string networkId, string containerId, CancellationToken cancellationToken = default);
}
