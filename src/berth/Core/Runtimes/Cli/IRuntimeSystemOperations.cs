#nullable enable

using System.Threading;
using System.Threading.Tasks;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// The engine operations of a runtime.
/// </summary>
internal interface IRuntimeSystemOperations
{
	/// <summary>
	/// Gets whether the runtime runs Windows containers.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns <see langword="true" /> for Windows containers.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task<bool> IsWindowsEngineAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Gets facts about the host of the runtime.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the facts the runtime reports.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task<Models.SystemInfoResponse> GetInfoAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Gets the version of the runtime.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the version.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task<Models.VersionResponse> GetVersionAsync(CancellationToken cancellationToken = default);
}
