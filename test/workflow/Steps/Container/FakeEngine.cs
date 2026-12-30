// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using Docker.DotNet;
using Docker.DotNet.Models;

namespace GoldBull.Workflow.Steps.Container;

/// <summary>A container engine in memory.</summary>
internal sealed class FakeEngine : IContainerEngine
{
	/// <summary>Gets what was called; a refused request leaves it empty.</summary>
	public List<string> Calls { get; } = [];

	public Dictionary<string, (CreateContainerParameters Parameters, string Status)> Containers { get; } = new(StringComparer.Ordinal);

	public List<CreateContainerParameters> Created { get; } = [];

	public string Logs { get; set; } = "done\n";

	public long ExitCode { get; set; }

	/// <summary>Gets or sets what the wait does instead of ending at once.</summary>
	public Func<CancellationToken, Task>? OnWait { get; set; }

	public Exception? OnCreate { get; set; }

	public Exception? OnRemove { get; set; }

	public Task<ContainerState?> InspectAsync(string name, CancellationToken cancellationToken)
	{
		Calls.Add("inspect");
		return Task.FromResult(Containers.TryGetValue(name, out (CreateContainerParameters Parameters, string Status) held)
			? new ContainerState(name, held.Status, held.Parameters.Labels!)
			: null);
	}

	public Task<string?> CreateAsync(CreateContainerParameters parameters, CancellationToken cancellationToken)
	{
		Calls.Add("create");
		if (OnCreate is not null)
		{
			return Task.FromException<string?>(OnCreate);
		}

		Created.Add(parameters);
		Containers[parameters.Name!] = (parameters, "created");
		return Task.FromResult<string?>(parameters.Name);
	}

	public Task StartAsync(string id, CancellationToken cancellationToken)
	{
		Calls.Add("start");
		Containers[id] = (Containers[id].Parameters, "running");
		return Task.CompletedTask;
	}

	public async Task<long> WaitAsync(string id, CancellationToken cancellationToken)
	{
		Calls.Add("wait");
		if (OnWait is not null)
		{
			await OnWait(cancellationToken).ConfigureAwait(false);
		}

		return ExitCode;
	}

	public Task<ContainerLogs> ReadLogsAsync(string id, int maxBytes, CancellationToken cancellationToken)
	{
		Calls.Add("logs");
		byte[] all = Encoding.UTF8.GetBytes(Logs);
		return Task.FromResult(new ContainerLogs(all[Math.Max(0, all.Length - maxBytes)..], all.Length > maxBytes));
	}

	public Task RemoveAsync(string id, CancellationToken cancellationToken)
	{
		Calls.Add("remove");
		if (OnRemove is not null)
		{
			return Task.FromException(OnRemove);
		}

		_ = Containers.Remove(id);
		return Task.CompletedTask;
	}

	public void Dispose()
	{
	}
}
