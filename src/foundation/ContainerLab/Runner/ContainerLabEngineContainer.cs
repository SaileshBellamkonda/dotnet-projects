// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Formats.Tar;

namespace GoldBull.ContainerLab.Runner;

/// <summary>A container on the engine that this library created, started and removes when disposed.</summary>
internal sealed class ContainerLabEngineContainer : IAsyncDisposable
{
	private readonly IContainerRuntime _runtime;

	private readonly string _id;

	private ContainerLabEngineContainer(IContainerRuntime runtime, string id, string hostname)
	{
		_runtime = runtime;
		_id = id;
		Hostname = hostname;
	}

	/// <summary>Gets the name or address at which the published ports of the engine are reached.</summary>
	/// <value>The <c>TESTCONTAINERS_HOST_OVERRIDE</c> variable, else the published-port host of the runtime.</value>
	public string Hostname { get; }

	/// <summary>Creates and starts a container, pulling its image first when the engine does not have it.</summary>
	/// <param name="parameters">The container to create.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the running container.</returns>
	public static async Task<ContainerLabEngineContainer> StartAsync(CreateContainerParameters parameters, CancellationToken cancellationToken = default)
	{
		IContainerRuntime runtime = await ContainerLabRuntime.GetAsync(cancellationToken).ConfigureAwait(false);
		string? id = null;
		bool started = false;

		try
		{
			await PullIfMissingAsync(runtime, parameters.Image!, cancellationToken).ConfigureAwait(false);

			id = await runtime.Containers.CreateAsync(parameters, cancellationToken).ConfigureAwait(false);
			await runtime.Containers.StartAsync(id, cancellationToken).ConfigureAwait(false);

			started = true;
			return new ContainerLabEngineContainer(runtime, id, ContainerLabRuntime.ResolveHostname(runtime, Environment.GetEnvironmentVariable));
		}
		finally
		{
			if (!started && id is not null)
			{
				await RemoveAsync(runtime, id).ConfigureAwait(false);
			}
		}
	}

	/// <summary>Runs a command in the container and waits for it to end.</summary>
	/// <param name="command">The command and its arguments.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the output and the exit code.</returns>
	public async Task<ContainerLabCommandResult> ExecAsync(IList<string> command, CancellationToken cancellationToken = default)
	{
		ExecResult result = await _runtime.Containers.ExecAsync(_id, [.. command], cancellationToken).ConfigureAwait(false);

		return new ContainerLabCommandResult(result.Stdout, result.Stderr, result.ExitCode ?? -1);
	}

	/// <summary>Writes a file into the container, with the directories on its path.</summary>
	/// <param name="content">The content of the file.</param>
	/// <param name="path">The absolute path of the file in the container.</param>
	/// <param name="owner">The user that owns the file.</param>
	/// <param name="group">The group that owns the file.</param>
	/// <param name="permissions">The permissions of the file.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous operation.</returns>
	public async Task CopyAsync(byte[] content, string path, uint owner, uint group, UnixFileMode permissions, CancellationToken cancellationToken = default)
	{
		MemoryStream archive = new();
		await using (archive.ConfigureAwait(false))
		{
			TarWriter writer = new(archive, TarEntryFormat.Pax, leaveOpen: true);
			await using (writer.ConfigureAwait(false))
			{
				MemoryStream data = new(content, writable: false);
				await using (data.ConfigureAwait(false))
				{
					PaxTarEntry entry = new(TarEntryType.RegularFile, path.TrimStart('/'))
					{
						DataStream = data,
						Mode = permissions,
						Uid = checked((int)owner),
						Gid = checked((int)group),
					};

					await writer.WriteEntryAsync(entry, cancellationToken).ConfigureAwait(false);
				}
			}

			archive.Position = 0;

			await _runtime.Containers.CopyToAsync(_id, "/", archive, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => await RemoveAsync(_runtime, _id).ConfigureAwait(false);

	private static async Task RemoveAsync(IContainerRuntime runtime, string id)
	{
		try
		{
			await runtime.Containers.RemoveAsync(id).ConfigureAwait(false);
		}
		catch (DockerContainerNotFoundException)
		{
			// Already removed.
		}
	}

	private static async Task PullIfMissingAsync(IContainerRuntime runtime, string image, CancellationToken cancellationToken)
	{
		try
		{
			_ = await runtime.Images.InspectAsync(image, cancellationToken).ConfigureAwait(false);
			return;
		}
		catch (DockerImageNotFoundException)
		{
			// Pulled below.
		}

		try
		{
			await runtime.Images.PullAsync(new ImagesCreateParameters { FromImage = image }, authConfig: null, progress: null, cancellationToken).ConfigureAwait(false);
			_ = await runtime.Images.InspectAsync(image, cancellationToken).ConfigureAwait(false);
		}
		catch (DockerApiException exception)
		{
			throw new InvalidOperationException($"The image '{image}' could not be pulled: {exception.ResponseBody}", exception);
		}
	}
}

/// <summary>What a command run in a container wrote, and how it ended.</summary>
/// <param name="Stdout">The standard output.</param>
/// <param name="Stderr">The standard error.</param>
/// <param name="ExitCode">The exit code.</param>
internal sealed record ContainerLabCommandResult(string Stdout, string Stderr, long ExitCode);

