#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Models;
using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Tests.Networking;

/// <summary>
/// An engine that only records the containers it is asked to create, start and remove.
/// </summary>
internal sealed class FakeEngine(string name) : IContainerRuntime, IRuntimeContainerOperations, IRuntimeImageOperations, IRuntimeNetworkOperations
{
	private int _next;

	/// <summary>Gets the containers that exist, by id.</summary>
	public Dictionary<string, CreateContainerParameters> Existing { get; } = new(StringComparer.Ordinal);

	public List<string> Started { get; } = [];

	public List<string> Removed { get; } = [];

	public bool FailStart { get; set; }

	/// <summary>The host port the engine gives every published port.</summary>
	public const ushort PublishedPort = 32768;

	/// <summary>Gets the images that were pulled; an image that was pulled is present.</summary>
	public List<string> Pulled { get; } = [];

	/// <summary>Gets or sets what every container has written.</summary>
	public string Logs { get; set; } = string.Empty;

	public string Name => name;

	public RuntimeCapabilities Capabilities => RuntimeCapabilities.None;

	public Uri? EngineEndpoint { get; set; }

	public IRuntimeContainerOperations Containers => this;

	public IRuntimeImageOperations Images => this;

	public IRuntimeNetworkOperations Networks => this;

	public IRuntimeVolumeOperations Volumes => throw new NotSupportedException();

	public IRuntimeSystemOperations System => throw new NotSupportedException();

	public IReadOnlyList<SettingRejection> GetRejectedSettings(CreateContainerParameters parameters) => throw new NotSupportedException();

	public string GetPublishedPortHost(ContainerInspectResponse? container) => throw new NotSupportedException();

	public string ToRuntimePath(string hostPath) => throw new NotSupportedException();

	public string ToBindSource(string source) => throw new NotSupportedException();

	public Task<string> CreateAsync(CreateContainerParameters parameters, CancellationToken cancellationToken = default)
	{
		string id = $"{name}-{++_next}";
		Existing.Add(id, parameters);
		return Task.FromResult(id);
	}

	public Task StartAsync(string id, CancellationToken cancellationToken = default)
	{
		if (FailStart)
		{
			throw new InvalidOperationException("The container does not start.");
		}

		Started.Add(id);
		return Task.CompletedTask;
	}

	public Task RemoveAsync(string id, CancellationToken cancellationToken = default)
	{
		_ = Existing.Remove(id);
		Removed.Add(id);
		return Task.CompletedTask;
	}

	public Task<IReadOnlyList<ContainerListResponse>> ListAsync(FilterByProperty? filters, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task<ContainerInspectResponse> InspectAsync(string id, CancellationToken cancellationToken = default)
		=> Task.FromResult(new ContainerInspectResponse
		{
			ID = id,
			NetworkSettings = new NetworkSettings
			{
				Ports = (Existing[id].ExposedPorts ?? new Dictionary<string, EmptyStruct>(StringComparer.Ordinal)).Keys.ToDictionary(
					static port => port,
					static _ => (IList<PortBinding>)[new PortBinding { HostPort = "32768" }],
					StringComparer.Ordinal),
			},
		});

	public Task<Task> StartAttachedAsync(string id, Stream standardOutput, Stream standardError, CancellationToken detachToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task StopAsync(string id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task PauseAsync(string id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task UnpauseAsync(string id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task<long> WaitAsync(string id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task<ExecResult> ExecAsync(string id, IReadOnlyList<string> command, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task ReadLogsAsync(string id, ContainerLogsRequest request, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
	{
		standardOutput.Write(Encoding.UTF8.GetBytes(Logs));
		return Task.CompletedTask;
	}

	public Task CopyToAsync(string id, string directory, Stream archive, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task<Stream> CopyFromAsync(string id, string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public IPAddress Gateway { get; init; } = IPAddress.Parse("172.20.0.1");

	public IPNetwork Subnet { get; init; } = IPNetwork.Parse("172.20.0.0/20");

	public Task<(IPAddress Gateway, IPNetwork Subnet)> GetAddressAsync(string id, CancellationToken cancellationToken = default)
		=> Task.FromResult((Gateway, Subnet));

	Task<ImageInspectResponse> IRuntimeImageOperations.InspectAsync(string reference, CancellationToken cancellationToken)
		=> Pulled.Contains(reference)
			? Task.FromResult(new ImageInspectResponse())
			: throw new DockerImageNotFoundException(HttpStatusCode.NotFound, "No such image.");

	public Task PullAsync(ImagesCreateParameters parameters, AuthConfig? authConfig, IProgress<JSONMessage>? progress, CancellationToken cancellationToken = default)
	{
		Pulled.Add(parameters.FromImage!);
		return Task.CompletedTask;
	}

	Task<IReadOnlyList<ImagesListResponse>> IRuntimeImageOperations.ListAsync(FilterByProperty? filters, CancellationToken cancellationToken) => throw new NotSupportedException();

	public Task DeleteAsync(string reference, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task BuildAsync(ImageBuildRequest request, IProgress<JSONMessage>? progress, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	Task<IReadOnlyList<NetworkResponse>> IRuntimeNetworkOperations.ListAsync(FilterByProperty? filters, CancellationToken cancellationToken) => throw new NotSupportedException();

	Task<NetworkResponse> IRuntimeNetworkOperations.InspectAsync(string id, CancellationToken cancellationToken) => throw new NotSupportedException();

	public Task<string> CreateAsync(NetworksCreateParameters parameters, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task ConnectAsync(string networkId, string containerId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
