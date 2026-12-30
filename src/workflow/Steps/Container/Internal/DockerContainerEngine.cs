// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Docker.DotNet;
using Docker.DotNet.Models;

namespace GoldBull.Workflow.Steps.Container.Internal;

/// <summary>Opens the engine of an address.</summary>
internal sealed class ContainerEngines
{
	/// <summary>Gets what opens an engine; the tests give one in memory.</summary>
	public Func<Uri?, IContainerEngine> Open { get; init; } = static endpoint => new DockerContainerEngine(endpoint);
}

/// <summary>A container engine that speaks the Docker Engine API.</summary>
internal sealed class DockerContainerEngine : IContainerEngine
{
	private const int BUFFER = 16 * 1024;

	private readonly DockerClient _client;

	public DockerContainerEngine(Uri? endpoint)
	{
		DockerClientBuilder builder = new();
		_client = (endpoint is null ? builder : builder.WithEndpoint(endpoint)).Build();
	}

	public async Task<ContainerState?> InspectAsync(string name, CancellationToken cancellationToken)
	{
		try
		{
			ContainerInspectResponse found = await _client.Containers.InspectContainerAsync(name, cancellationToken).ConfigureAwait(false);
			return new ContainerState(found.ID, found.State?.Status ?? string.Empty, found.Config?.Labels ?? new Dictionary<string, string>());
		}
		catch (DockerContainerNotFoundException)
		{
			return null;
		}
	}

	public async Task<string?> CreateAsync(CreateContainerParameters parameters, CancellationToken cancellationToken)
	{
		try
		{
			return (await _client.Containers.CreateContainerAsync(parameters, cancellationToken).ConfigureAwait(false)).ID;
		}
		catch (DockerApiException exception) when (exception.StatusCode == HttpStatusCode.Conflict)
		{
			return null;
		}
	}

	public async Task StartAsync(string id, CancellationToken cancellationToken)
		=> _ = await _client.Containers.StartContainerAsync(id, new ContainerStartParameters(), cancellationToken).ConfigureAwait(false);

	public async Task<long> WaitAsync(string id, CancellationToken cancellationToken)
	{
		ContainerWaitResponse ended = await _client.Containers.WaitContainerAsync(id, cancellationToken).ConfigureAwait(false);
		return ended.Error?.Message is { Length: > 0 } message
			? throw new DockerApiException(HttpStatusCode.InternalServerError, message)
			: ended.StatusCode;
	}

	public async Task<ContainerLogs> ReadLogsAsync(string id, int maxBytes, CancellationToken cancellationToken)
	{
		ContainerLogsParameters parameters = new() { ShowStdout = true, ShowStderr = true };
		using MultiplexedStream stream = await _client.Containers.GetContainerLogsAsync(id, parameters, cancellationToken).ConfigureAwait(false);

		byte[] buffer = new byte[BUFFER];
		using MemoryStream held = new();
		bool cut = false;
		while (await stream.ReadOutputAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false) is { EOF: false } read)
		{
			await held.WriteAsync(buffer.AsMemory(0, read.Count), cancellationToken).ConfigureAwait(false);

			// Only the end is kept, so the logs of a container never fill the memory of the worker
			if (held.Length > 2L * maxBytes)
			{
				byte[] tail = held.ToArray()[^maxBytes..];
				held.SetLength(0);
				await held.WriteAsync(tail, cancellationToken).ConfigureAwait(false);
				cut = true;
			}
		}

		byte[] all = held.ToArray();
		return all.Length > maxBytes ? new ContainerLogs(all[^maxBytes..], true) : new ContainerLogs(all, cut);
	}

	public async Task RemoveAsync(string id, CancellationToken cancellationToken)
	{
		try
		{
			await _client.Containers
				.RemoveContainerAsync(id, new ContainerRemoveParameters { Force = true, RemoveVolumes = true }, cancellationToken)
				.ConfigureAwait(false);
		}
		catch (DockerContainerNotFoundException)
		{
			// Gone already
		}
	}

	public void Dispose() => _client.Dispose();
}
