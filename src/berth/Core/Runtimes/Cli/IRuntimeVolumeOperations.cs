#nullable enable

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Clients;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// The volume operations of a runtime.
/// </summary>
internal interface IRuntimeVolumeOperations
{
	/// <summary>
	/// Lists the volumes.
	/// </summary>
	/// <param name="filters">The filters, or <see langword="null" /> for every entry.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the volumes.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task<IReadOnlyList<Models.VolumeResponse>> ListAsync(FilterByProperty? filters, CancellationToken cancellationToken = default);

	/// <summary>
	/// Inspects one volume.
	/// </summary>
	/// <param name="name">The volume name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the volume.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task<Models.VolumeResponse> InspectAsync(string name, CancellationToken cancellationToken = default);

	/// <summary>
	/// Creates a volume.
	/// </summary>
	/// <param name="parameters">The create request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the volume name.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task<string> CreateAsync(Models.VolumesCreateParameters parameters, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deletes a volume.
	/// </summary>
	/// <param name="name">The volume name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that completes when the volume is gone.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task DeleteAsync(string name, CancellationToken cancellationToken = default);
}
