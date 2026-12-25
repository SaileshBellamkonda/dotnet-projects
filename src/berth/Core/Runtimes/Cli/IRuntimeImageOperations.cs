#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Clients;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// The image operations of a runtime.
/// </summary>
internal interface IRuntimeImageOperations
{
	/// <summary>
	/// Lists the images.
	/// </summary>
	/// <param name="filters">The filters, or <see langword="null" /> for every entry.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the images.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task<IReadOnlyList<Models.ImagesListResponse>> ListAsync(FilterByProperty? filters, CancellationToken cancellationToken = default);

	/// <summary>
	/// Inspects one image.
	/// </summary>
	/// <param name="reference">The image reference or ID.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the image.</returns>
	/// <exception cref="Models.DockerImageNotFoundException">The image does not exist.</exception>
	Task<Models.ImageInspectResponse> InspectAsync(string reference, CancellationToken cancellationToken = default);

	/// <summary>
	/// Pulls an image.
	/// </summary>
	/// <param name="parameters">The image to pull.</param>
	/// <param name="authConfig">The registry credentials; a password reaches the command through its standard input only.</param>
	/// <param name="progress">The receiver of the progress messages.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that completes when the image is available.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task PullAsync(Models.ImagesCreateParameters parameters, Models.AuthConfig? authConfig, IProgress<Models.JSONMessage>? progress, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deletes an image, also if containers were created from it.
	/// </summary>
	/// <param name="reference">The image reference or ID.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that completes when the image is gone.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task DeleteAsync(string reference, CancellationToken cancellationToken = default);

	/// <summary>
	/// Builds an image with the builder of the runtime, without a helper container.
	/// </summary>
	/// <param name="request">The build.</param>
	/// <param name="progress">The receiver of the output of the build.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that completes when the image is built and available to the runtime.</returns>
	/// <exception cref="RuntimeSettingNotSupportedException">The runtime cannot apply a setting.</exception>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task BuildAsync(ImageBuildRequest request, IProgress<Models.JSONMessage>? progress, CancellationToken cancellationToken = default);
}
