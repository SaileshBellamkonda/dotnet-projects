// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Container.Internal;

/// <summary>A container that is there.</summary>
internal sealed record ContainerState(string Id, string Status, IDictionary<string, string> Labels, IList<string> Environment);

/// <summary>The last bytes of one stream of the logs, and whether earlier ones were dropped.</summary>
internal sealed record LogPart(byte[] Tail, bool Cut);

/// <summary>The end of the standard output and of the standard error.</summary>
internal sealed record ContainerLogs(LogPart Output, LogPart Error);

/// <summary>The calls of the step to a container engine.</summary>
internal interface IContainerEngine : IDisposable
{
	Task<ContainerState?> InspectAsync(string name, CancellationToken cancellationToken);

	/// <summary>Creates a container; <see langword="null"/> when its name is taken.</summary>
	Task<string?> CreateAsync(CreateContainerParameters parameters, CancellationToken cancellationToken);

	Task StartAsync(string id, CancellationToken cancellationToken);

	/// <summary>Waits for the end of a container and returns its exit code.</summary>
	Task<long> WaitAsync(string id, CancellationToken cancellationToken);

	Task<ContainerLogs> ReadLogsAsync(string id, int maxBytes, CancellationToken cancellationToken);

	/// <summary>Stops a running container and removes it with its anonymous volumes; a container that is gone is no failure.</summary>
	Task RemoveAsync(string id, CancellationToken cancellationToken);
}
