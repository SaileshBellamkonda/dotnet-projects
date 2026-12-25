#nullable enable

using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Clients;
using GoldBull.Berth.Containers;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// The container operations of a runtime.
/// </summary>
internal interface IRuntimeContainerOperations
{
	/// <summary>
	/// Lists the containers, stopped ones included.
	/// </summary>
	/// <param name="filters">The filters, or <see langword="null" /> for every entry.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the containers, each with its labels as an inspection reports them.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task<IReadOnlyList<Models.ContainerListResponse>> ListAsync(FilterByProperty? filters, CancellationToken cancellationToken = default);

	/// <summary>
	/// Inspects one container.
	/// </summary>
	/// <param name="id">The container ID or name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the container.</returns>
	/// <exception cref="Models.DockerContainerNotFoundException">The container does not exist.</exception>
	Task<Models.ContainerInspectResponse> InspectAsync(string id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Creates a container without starting it and without pulling its image.
	/// </summary>
	/// <param name="parameters">The create request. Every property is applied or rejected.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the container ID.</returns>
	/// <exception cref="RuntimeSettingNotSupportedException">The runtime cannot apply a setting.</exception>
	/// <exception cref="Models.DockerImageNotFoundException">The image does not exist.</exception>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task<string> CreateAsync(Models.CreateContainerParameters parameters, CancellationToken cancellationToken = default);

	/// <summary>
	/// Starts a container.
	/// </summary>
	/// <param name="id">The container ID or name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that completes when the container has started.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task StartAsync(string id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Starts a container with its output attached, so that nothing it writes is missed.
	/// </summary>
	/// <param name="id">The id or name of the container.</param>
	/// <param name="standardOutput">The stream the standard output of the container goes to.</param>
	/// <param name="standardError">The stream the standard error of the container goes to.</param>
	/// <param name="detachToken">Stops the copying of the output, also after the method has returned. The container keeps running.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the start.</param>
	/// <returns>
	/// A task that returns once the container has started, with the task that copies the output until the container stops.
	/// </returns>
	/// <exception cref="Models.DockerApiException">Thrown when the container does not start.</exception>
	Task<Task> StartAttachedAsync(string id, Stream standardOutput, Stream standardError, CancellationToken detachToken, CancellationToken cancellationToken = default);

	/// <summary>
	/// Stops a container.
	/// </summary>
	/// <param name="id">The container ID or name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that completes when the container has stopped.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task StopAsync(string id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Pauses a container.
	/// </summary>
	/// <param name="id">The container ID or name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that completes when the container is paused.</returns>
	/// <exception cref="RuntimeSettingNotSupportedException">The runtime cannot pause.</exception>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task PauseAsync(string id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Resumes a paused container.
	/// </summary>
	/// <param name="id">The container ID or name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that completes when the container runs again.</returns>
	/// <exception cref="RuntimeSettingNotSupportedException">The runtime cannot pause.</exception>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task UnpauseAsync(string id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Removes a container and its anonymous volumes, stopping it if it runs.
	/// </summary>
	/// <param name="id">The container ID or name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that completes when the container is gone.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task RemoveAsync(string id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Waits until a container stops.
	/// </summary>
	/// <param name="id">The container ID or name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the exit code of the container.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task<long> WaitAsync(string id, CancellationToken cancellationToken = default);

	/// <summary>
	/// Runs a command in a running container.
	/// </summary>
	/// <param name="id">The container ID or name.</param>
	/// <param name="command">The command and its arguments.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the output and exit code of the command; another code than zero is no failure.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task<ExecResult> ExecAsync(string id, IReadOnlyList<string> command, CancellationToken cancellationToken = default);

	/// <summary>
	/// Writes the logs of a container, its standard output and standard error apart and undecoded.
	/// </summary>
	/// <param name="id">The container ID or name.</param>
	/// <param name="request">The part of the logs to read.</param>
	/// <param name="standardOutput">The destination of the output of the container.</param>
	/// <param name="standardError">The destination of the error output of the container.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that completes when the logs are written, or when a followed container stops.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task ReadLogsAsync(string id, ContainerLogsRequest request, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default);

	/// <summary>
	/// Unpacks a tar archive into a container, which need not run.
	/// </summary>
	/// <param name="id">The container ID or name.</param>
	/// <param name="directory">A directory that exists in the container; not every runtime creates one.</param>
	/// <param name="archive">The tar archive, with entries relative to the directory.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that completes when the files are in the container.</returns>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task CopyToAsync(string id, string directory, Stream archive, CancellationToken cancellationToken = default);

	/// <summary>
	/// Packs a file or directory of a container into a tar archive.
	/// </summary>
	/// <param name="id">The container ID or name.</param>
	/// <param name="path">The path in the container.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the tar archive, which the caller disposes.</returns>
	/// <exception cref="Models.DockerContainerNotFoundException">The container does not exist.</exception>
	/// <exception cref="Models.DockerApiException">The command failed.</exception>
	Task<Stream> CopyFromAsync(string id, string path, CancellationToken cancellationToken = default);
}
