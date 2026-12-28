#nullable enable

using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Networking;

/// <summary>
/// Knows how a container of one engine forwards to a service on another.
/// </summary>
internal interface IStandInRoute
{
	/// <summary>
	/// Tells whether containers of one engine can reach services of another. Without a route there is no stand-in.
	/// </summary>
	/// <param name="service">The engine of the service.</param>
	/// <param name="engine">The engine of the containers that call it.</param>
	/// <returns><see langword="true" /> when a stand-in on <paramref name="engine" /> can reach the service.</returns>
	bool Connects(IContainerRuntime service, IContainerRuntime engine);

	/// <summary>
	/// Describes the stand-in of a service on another engine: its image, which is present on that engine when the call
	/// returns, and the command that forwards each published port over TCP to where the service is reached from there.
	/// </summary>
	/// <remarks>The network, the names, the exposed ports and the labels are set by the caller.</remarks>
	/// <param name="service">The service to stand in for.</param>
	/// <param name="engine">The engine the stand-in runs on.</param>
	/// <param name="network">The name of the network.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the stand-in.</returns>
	Task<StandIn> CreateStandInAsync(ServiceMember service, IContainerRuntime engine, string network, CancellationToken cancellationToken = default);
}
