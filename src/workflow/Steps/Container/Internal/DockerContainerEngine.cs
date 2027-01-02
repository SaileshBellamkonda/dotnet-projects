// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Workflow.Steps.Container.Internal;

/// <summary>Opens the engine of an address, and judges the address the command would take.</summary>
internal sealed class ContainerEngines
{
	// A folder that does not exist, as the configuration of the commands: that of the user can add its proxies to a container
	private static readonly string _noConfiguration = Path.Combine(AppContext.BaseDirectory, "gb-no-docker-config");

	public ContainerEngines() => Open = OpenDocker;

	/// <summary>Gets what finds the address when the options name none: the environment and the Docker context.</summary>
	public Func<Uri?> Discover { get; init; } = static () => new DockerRuntime().EngineEndpoint;

	/// <summary>Gets what makes the runtime whose commands get the variables; the tests give one that only records.</summary>
	public Func<IReadOnlyDictionary<string, string>, IContainerRuntime> Runtime { get; init; } = static variables => new DockerRuntime(variables);

	/// <summary>Gets what opens an engine; the tests give one in memory.</summary>
	public Func<Uri?, IContainerEngine> Open { get; init; }

	/// <summary>Says whether an address can carry secrets: a local socket or pipe, or this machine.</summary>
	/// <remarks><c>https</c> is not among them: the step sends no certificate of its own, so such an engine would take anyone's calls.</remarks>
	public static bool IsUsable(Uri endpoint)
		=> endpoint.IsAbsoluteUri
			&& (endpoint.Scheme is "unix" or "npipe" || (endpoint.Scheme is "tcp" or "http" && endpoint.IsLoopback));

	// Rebuilt from the parts that were judged; the command knows no http scheme
	private static string Address(Uri endpoint)
		=> endpoint.Scheme is "unix" or "npipe" ? endpoint.OriginalString
			: endpoint.Port < 0 ? $"tcp://{endpoint.Host}"
			: string.Create(CultureInfo.InvariantCulture, $"tcp://{endpoint.Host}:{endpoint.Port}");

	// The command gets the address that was judged, so that it cannot take another one
	private DockerContainerEngine OpenDocker(Uri? endpoint)
	{
		Uri effective = endpoint ?? Discover()
			?? throw Refuse("The address of the container engine could not be found; the worker needs the docker command line, or ContainerStepOptions.Endpoint.");
		return IsUsable(effective)
			? new DockerContainerEngine(Runtime(new Dictionary<string, string>
			{
				["DOCKER_HOST"] = Address(effective),
				["DOCKER_CONFIG"] = _noConfiguration,
				// Empty is unset: the step sends no certificate
				["DOCKER_CONTEXT"] = string.Empty,
				["DOCKER_TLS"] = string.Empty,
				["DOCKER_TLS_VERIFY"] = string.Empty,
				["DOCKER_CERT_PATH"] = string.Empty,
			}).Containers)
			: throw Deny("The address of the container engine, from the options, DOCKER_HOST or the Docker context, is not a unix or npipe address or on this machine.");

		static StepFailureException Refuse(string message) => new(message, (FailureDetails?)null);
		static StepFailureException Deny(string message) => new(message, new FailureDetails(typeof(StepFailureException).FullName!, message, isNonRetriable: true));
	}
}

/// <summary>A container engine driven through the <c>docker</c> command.</summary>
internal sealed class DockerContainerEngine(IRuntimeContainerOperations containers) : IContainerEngine
{
	public async Task<ContainerState?> InspectAsync(string name, CancellationToken cancellationToken)
	{
		try
		{
			ContainerInspectResponse found = await containers.InspectAsync(name, cancellationToken).ConfigureAwait(false);
			return new ContainerState(
				found.ID ?? name, found.State?.Status ?? string.Empty, found.Config?.Labels ?? new Dictionary<string, string>(), found.Config?.Env ?? []);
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
			return await containers.CreateAsync(parameters, cancellationToken).ConfigureAwait(false);
		}
		catch (DockerApiException exception) when (exception.StatusCode == HttpStatusCode.Conflict)
		{
			return null;
		}
	}

	public Task StartAsync(string id, CancellationToken cancellationToken) => containers.StartAsync(id, cancellationToken);

	public Task<long> WaitAsync(string id, CancellationToken cancellationToken) => containers.WaitAsync(id, cancellationToken);

	public async Task<ContainerLogs> ReadLogsAsync(string id, int maxBytes, CancellationToken cancellationToken)
	{
		LogTail output = new(maxBytes);
		await using (output.ConfigureAwait(false))
		{
			LogTail error = new(maxBytes);
			await using (error.ConfigureAwait(false))
			{
				try
				{
					await containers.ReadLogsAsync(id, new ContainerLogsRequest(), output, error, cancellationToken).ConfigureAwait(false);
				}
				catch (DockerApiException exception) when (exception is not DockerContainerNotFoundException)
				{
					// Its message is the end of the standard error, where a secret can start in the middle and escape the redaction
					throw new DockerApiException(exception.StatusCode, "the logs could not be read.");
				}

				return LogTail.ToLogs(output, error);
			}
		}
	}

	public async Task RemoveAsync(string id, CancellationToken cancellationToken)
	{
		try
		{
			await containers.RemoveAsync(id, cancellationToken).ConfigureAwait(false);
		}
		catch (DockerContainerNotFoundException)
		{
			// Gone already
		}
	}

	public void Dispose()
	{
		// Every call is a process of its own
	}
}
