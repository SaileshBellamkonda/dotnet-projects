#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Models;
using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Tests.Compose;

/// <summary>
/// An engine that runs one container, which writes what the test sets.
/// </summary>
internal sealed class FakeComposeRuntime(string name) : IContainerRuntime, IRuntimeContainerOperations, IRuntimeImageOperations
{
	public string Output { get; set; } = string.Empty;

	public string Error { get; set; } = string.Empty;

	public long ExitCode { get; set; }

	public CreateContainerParameters? Created { get; private set; }

	public bool Removed { get; private set; }

	public List<string> Pulled { get; } = [];

	public string Name => name;

	public RuntimeCapabilities Capabilities => RuntimeCapabilities.None;

	public Uri? EngineEndpoint => null;

	public IRuntimeContainerOperations Containers => this;

	public IRuntimeImageOperations Images => this;

	public IRuntimeNetworkOperations Networks => throw new NotSupportedException();

	public IRuntimeVolumeOperations Volumes => throw new NotSupportedException();

	public IRuntimeSystemOperations System => throw new NotSupportedException();

	public IReadOnlyList<SettingRejection> GetRejectedSettings(CreateContainerParameters parameters) => throw new NotSupportedException();

	public string GetPublishedPortHost(ContainerInspectResponse? container) => throw new NotSupportedException();

	public string ToRuntimePath(string hostPath) => throw new NotSupportedException();

	public string ToBindSource(string source) => throw new NotSupportedException();

	public Task<string> CreateAsync(CreateContainerParameters parameters, CancellationToken cancellationToken = default)
	{
		Created = parameters;
		return Task.FromResult("cli");
	}

	public Task StartAsync(string id, CancellationToken cancellationToken = default) => Task.CompletedTask;

	public Task<long> WaitAsync(string id, CancellationToken cancellationToken = default) => Task.FromResult(ExitCode);

	public Task ReadLogsAsync(string id, ContainerLogsRequest request, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
	{
		standardOutput.Write(Encoding.UTF8.GetBytes(Output));
		standardError.Write(Encoding.UTF8.GetBytes(Error));
		return Task.CompletedTask;
	}

	public Task RemoveAsync(string id, CancellationToken cancellationToken = default)
	{
		Removed = true;
		return Task.CompletedTask;
	}

	Task<ImageInspectResponse> IRuntimeImageOperations.InspectAsync(string reference, CancellationToken cancellationToken)
		=> throw new DockerImageNotFoundException(HttpStatusCode.NotFound, "No such image.");

	public Task PullAsync(ImagesCreateParameters parameters, AuthConfig? authConfig, IProgress<JSONMessage>? progress, CancellationToken cancellationToken = default)
	{
		Pulled.Add(parameters.FromImage!);
		return Task.CompletedTask;
	}

	public Task<IReadOnlyList<ContainerListResponse>> ListAsync(FilterByProperty? filters, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task<ContainerInspectResponse> InspectAsync(string id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task<Task> StartAttachedAsync(string id, Stream standardOutput, Stream standardError, CancellationToken detachToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task StopAsync(string id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task PauseAsync(string id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task UnpauseAsync(string id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task<ExecResult> ExecAsync(string id, IReadOnlyList<string> command, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task CopyToAsync(string id, string directory, Stream archive, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task<Stream> CopyFromAsync(string id, string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	Task<IReadOnlyList<ImagesListResponse>> IRuntimeImageOperations.ListAsync(FilterByProperty? filters, CancellationToken cancellationToken) => throw new NotSupportedException();

	public Task DeleteAsync(string reference, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task BuildAsync(ImageBuildRequest request, IProgress<JSONMessage>? progress, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
