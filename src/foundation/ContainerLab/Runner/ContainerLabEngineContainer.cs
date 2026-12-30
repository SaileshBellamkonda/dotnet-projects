// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Formats.Tar;

using Docker.DotNet;
using Docker.DotNet.Models;

namespace GoldBull.ContainerLab.Runner;

/// <summary>A container on the Docker engine that this library created, started and removes when disposed.</summary>
internal sealed class ContainerLabEngineContainer : IAsyncDisposable
{
	private const string HOST_OVERRIDE_VARIABLE = "TESTCONTAINERS_HOST_OVERRIDE";

	private readonly DockerClient _client;

	private readonly string _id;

	private ContainerLabEngineContainer(DockerClient client, string id, string hostname)
	{
		_client = client;
		_id = id;
		Hostname = hostname;
	}

	/// <summary>Gets the name or address at which the published ports of the engine are reached.</summary>
	/// <value>The <c>TESTCONTAINERS_HOST_OVERRIDE</c> variable, the host of a TCP <c>DOCKER_HOST</c>, or <c>localhost</c>.</value>
	public string Hostname { get; }

	/// <summary>Creates and starts a container, pulling its image first when the engine does not have it.</summary>
	/// <param name="parameters">The container to create.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the running container.</returns>
	public static async Task<ContainerLabEngineContainer> StartAsync(CreateContainerParameters parameters, CancellationToken cancellationToken = default)
	{
		DockerClient client = new DockerClientBuilder().Build();
		string? id = null;
		bool started = false;

		try
		{
			await PullIfMissingAsync(client, parameters.Image, cancellationToken).ConfigureAwait(false);

			CreateContainerResponse created = await client.Containers.CreateContainerAsync(parameters, cancellationToken).ConfigureAwait(false);
			id = created.ID;

			_ = await client.Containers.StartContainerAsync(id, new ContainerStartParameters(), cancellationToken).ConfigureAwait(false);

			started = true;
			return new ContainerLabEngineContainer(client, id, ResolveHostname());
		}
		finally
		{
			if (!started)
			{
				if (id is not null)
				{
					await RemoveAsync(client, id).ConfigureAwait(false);
				}

				client.Dispose();
			}
		}
	}

	/// <summary>Runs a command in the container and waits for it to end.</summary>
	/// <param name="command">The command and its arguments.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the output and the exit code.</returns>
	public async Task<ContainerLabCommandResult> ExecAsync(IList<string> command, CancellationToken cancellationToken = default)
	{
		ContainerExecCreateResponse exec = await _client.Exec.CreateContainerExecAsync(
			_id,
			new ContainerExecCreateParameters { Cmd = command, AttachStdout = true, AttachStderr = true },
			cancellationToken).ConfigureAwait(false);

		string stdout;
		string stderr;

		using (MultiplexedStream stream = await _client.Exec.StartContainerExecAsync(exec.ID, new ContainerExecStartParameters(), cancellationToken).ConfigureAwait(false))
		{
			(stdout, stderr) = await stream.ReadOutputToEndAsync(cancellationToken).ConfigureAwait(false);
		}

		ContainerExecInspectResponse inspect = await _client.Exec.InspectContainerExecAsync(exec.ID, cancellationToken).ConfigureAwait(false);

		return new ContainerLabCommandResult(stdout, stderr, inspect.ExitCode ?? -1);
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

			await _client.Containers.ExtractArchiveToContainerAsync(_id, new CopyToContainerParameters { Path = "/" }, archive, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await RemoveAsync(_client, _id).ConfigureAwait(false);
		_client.Dispose();
	}

	private static async Task RemoveAsync(DockerClient client, string id)
	{
		try
		{
			await client.Containers.RemoveContainerAsync(id, new ContainerRemoveParameters { Force = true, RemoveVolumes = true }).ConfigureAwait(false);
		}
		catch (DockerContainerNotFoundException)
		{
			// Already removed.
		}
	}

	private static async Task PullIfMissingAsync(DockerClient client, string image, CancellationToken cancellationToken)
	{
		try
		{
			_ = await client.Images.InspectImageAsync(image, cancellationToken).ConfigureAwait(false);
			return;
		}
		catch (DockerImageNotFoundException)
		{
			// Pulled below.
		}

		// A digest names the image on its own; otherwise the tag follows the last colon of the last path segment.
		int colon = image.LastIndexOf(':');
		bool tagged = !image.Contains('@', StringComparison.Ordinal) && colon > image.LastIndexOf('/');
		ImagesCreateParameters parameters = image.Contains('@', StringComparison.Ordinal)
			? new ImagesCreateParameters { FromImage = image }
			: new ImagesCreateParameters { FromImage = tagged ? image[..colon] : image, Tag = tagged ? image[(colon + 1)..] : "latest" };

		string? failure = null;
		await client.Images.CreateImageAsync(
			parameters,
			authConfig: null,
			new Progress<JSONMessage>(message => failure ??= message.Error?.Message),
			cancellationToken).ConfigureAwait(false);

		try
		{
			_ = await client.Images.InspectImageAsync(image, cancellationToken).ConfigureAwait(false);
		}
		catch (DockerImageNotFoundException exception)
		{
			throw new InvalidOperationException($"The image '{image}' could not be pulled{(failure is null ? "." : $": {failure}")}", exception);
		}
	}

	private static string ResolveHostname()
	{
		string? overridden = Environment.GetEnvironmentVariable(HOST_OVERRIDE_VARIABLE);
		if (!string.IsNullOrWhiteSpace(overridden))
		{
			return overridden.Trim();
		}

		return Uri.TryCreate(Environment.GetEnvironmentVariable("DOCKER_HOST"), UriKind.Absolute, out Uri? endpoint) && endpoint.Scheme is "tcp" or "http" or "https"
			? endpoint.Host
			: "localhost";
	}
}

/// <summary>What a command run in a container wrote, and how it ended.</summary>
/// <param name="Stdout">The standard output.</param>
/// <param name="Stderr">The standard error.</param>
/// <param name="ExitCode">The exit code.</param>
internal sealed record ContainerLabCommandResult(string Stdout, string Stderr, long ExitCode);

