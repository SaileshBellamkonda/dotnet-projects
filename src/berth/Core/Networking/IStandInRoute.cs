#nullable enable

using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Models;
using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Networking;

/// <summary>
/// Knows how a container of one engine forwards to a service on another.
/// </summary>
internal interface IStandInRoute
{
	/// <summary>
	/// Describes the stand-in of a service on another engine: its image, which is present on that engine when the call
	/// returns, and the command that forwards each published port over TCP to where the service is reached from there.
	/// </summary>
	/// <remarks>The network, the names, the exposed ports and the labels are set by the caller.</remarks>
	/// <param name="service">The service to stand in for.</param>
	/// <param name="engine">The engine the stand-in runs on.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the settings of the stand-in.</returns>
	Task<CreateContainerParameters> CreateStandInAsync(ServiceMember service, IContainerRuntime engine, CancellationToken cancellationToken = default);
}
