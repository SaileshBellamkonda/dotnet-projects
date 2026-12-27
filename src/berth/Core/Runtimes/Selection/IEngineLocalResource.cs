#nullable enable

using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Runtimes.Selection;

/// <summary>
/// A network or a volume, which exists on one engine only.
/// </summary>
internal interface IEngineLocalResource
{
	/// <summary>
	/// Makes the resource usable by a container of a runtime, before the container is created there.
	/// </summary>
	/// <param name="runtime">The runtime of the container.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	Task ClaimAsync(IContainerRuntime runtime, CancellationToken cancellationToken = default);
}
