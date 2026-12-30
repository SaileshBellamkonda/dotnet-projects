// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Docker.DotNet;
using Docker.DotNet.Models;

namespace GoldBull.Workflow.Steps.Container.Internal;

/// <summary>Opens the engine of an address, and judges the address the client would take.</summary>
internal sealed class ContainerEngines
{
	public ContainerEngines() => Open = OpenDocker;

	/// <summary>Gets what finds the address when the options name none: the environment and the Docker configuration.</summary>
	public Func<Uri> Discover { get; init; } = static () => DockerConfig.Instance.GetEndpoint();

	/// <summary>Gets what opens an engine; the tests give one in memory.</summary>
	public Func<Uri?, IContainerEngine> Open { get; init; }

	/// <summary>Says whether an address can carry secrets: a local socket or pipe, or this machine.</summary>
	/// <remarks><c>https</c> is not among them: the step sends no certificate of its own, so such an engine would take anyone's calls.</remarks>
	public static bool IsUsable(Uri endpoint)
		=> endpoint.IsAbsoluteUri
			&& (endpoint.Scheme is "unix" or "npipe" || (endpoint.Scheme is "tcp" or "http" && endpoint.IsLoopback));

	// The client gets the address that was judged, so that it cannot take another one
	private DockerContainerEngine OpenDocker(Uri? endpoint)
	{
		Uri effective = endpoint ?? Discover();
		return IsUsable(effective)
			? new DockerContainerEngine(effective)
			: throw new StepFailureException(
				"The address of the container engine, from the options, DOCKER_HOST or the Docker context, is not a unix or npipe address or on this machine.",
				(FailureDetails?)null);
	}
}

/// <summary>A container engine that speaks the Docker Engine API.</summary>
internal sealed class DockerContainerEngine : IContainerEngine
{
	private const int BUFFER = 16 * 1024;

	private readonly DockerClient _client;

	public DockerContainerEngine(Uri endpoint) => _client = new DockerClientBuilder().WithEndpoint(endpoint).Build();

	public async Task<ContainerState?> InspectAsync(string name, CancellationToken cancellationToken)
	{
		try
		{
			ContainerInspectResponse found = await _client.Containers.InspectContainerAsync(name, cancellationToken).ConfigureAwait(false);
			return new ContainerState(found.ID, found.State?.Status ?? string.Empty, found.Config?.Labels ?? new Dictionary<string, string>(), found.Config?.Env ?? []);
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
		using LogTail tail = new(maxBytes);
		while (await stream.ReadOutputAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false) is { EOF: false } read)
		{
			tail.Add(buffer.AsSpan(0, read.Count));
		}

		return tail.ToLogs();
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
