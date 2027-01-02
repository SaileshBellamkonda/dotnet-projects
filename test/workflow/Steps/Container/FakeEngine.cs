// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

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

	/// <summary>Gets or sets what the call of a creation that did create throws, as when its answer is lost.</summary>
	public Exception? AfterCreate { get; set; }

	/// <summary>Gets or sets whether the engine leaves the environment out of what it says about a container.</summary>
	public bool HidesEnvironment { get; set; }

	/// <summary>Gets or sets what happens once, after a container was looked for in vain.</summary>
	public Action? OnInspectMissing { get; set; }

	public Exception? OnRemove { get; set; }

	/// <summary>Gets or sets what every look for a container throws once a creation was tried.</summary>
	public Exception? OnInspectAfterCreate { get; set; }

	public Task<ContainerState?> InspectAsync(string name, CancellationToken cancellationToken)
	{
		Calls.Add("inspect");
		if (OnInspectAfterCreate is not null && Calls.Contains("create"))
		{
			return Task.FromException<ContainerState?>(OnInspectAfterCreate);
		}

		if (Containers.TryGetValue(name, out (CreateContainerParameters Parameters, string Status) held))
		{
			return Task.FromResult<ContainerState?>(new ContainerState(name, held.Status, held.Parameters.Labels!, HidesEnvironment ? [] : held.Parameters.Env!));
		}

		OnInspectMissing?.Invoke();
		OnInspectMissing = null;
		return Task.FromResult<ContainerState?>(null);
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
		return AfterCreate is null ? Task.FromResult<string?>(parameters.Name) : Task.FromException<string?>(AfterCreate);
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

		Require(id);
		return ExitCode;
	}

	public async Task<ContainerLogs> ReadLogsAsync(string id, int maxBytes, CancellationToken cancellationToken)
	{
		Calls.Add("logs");
		Require(id);
		using LogTail output = new(maxBytes);
		using LogTail error = new(maxBytes);
		await output.WriteAsync(Encoding.UTF8.GetBytes(Logs), cancellationToken).ConfigureAwait(false);
		return LogTail.ToLogs(output, error);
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

	private void Require(string id)
	{
		if (!Containers.ContainsKey(id))
		{
			throw new DockerContainerNotFoundException(System.Net.HttpStatusCode.NotFound, "no such container");
		}
	}
}
