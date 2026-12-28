#nullable enable

using System.Collections.Generic;

using GoldBull.Berth.Configurations;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Networks;
using GoldBull.Berth.Volumes;

namespace GoldBull.Berth.Compose;

/// <summary>
/// How one service is started.
/// </summary>
internal sealed record ComposeServicePlan
{
	public required ComposeService Service { get; init; }

	public required string Project { get; init; }

	/// <summary>Gets the number of the container within the service, from 1.</summary>
	public ushort Instance { get; init; } = 1;

	public required string Runtime { get; init; }

	/// <summary>Gets the engine names of the networks that exist before the project.</summary>
	public required IReadOnlyList<string> ExternalNetworks { get; init; }

	/// <summary>Gets the names of the service on its networks.</summary>
	public required IReadOnlyList<string> Aliases { get; init; }

	/// <summary>Gets the mounts, with the engine name of a named volume as source.</summary>
	public required IReadOnlyList<ComposeMount> Mounts { get; init; }

	/// <summary>Gets the published ports.</summary>
	public required IReadOnlyList<ComposePort> Ports { get; init; }

	/// <summary>Gets whether a dependent waits until the service is healthy.</summary>
	public bool AwaitHealthy { get; init; }

	/// <summary>Gets whether a dependent waits until the service has ended.</summary>
	public bool AwaitCompleted { get; init; }

	/// <summary>Gets the ports on which something has to listen.</summary>
	public IReadOnlyList<ushort> AwaitPorts { get; init; } = [];

	/// <summary>Gets what else tells that the service is ready.</summary>
	public IReadOnlyList<IWaitForContainerOS> Waits { get; init; } = [];
}

/// <summary>
/// Makes the resources of a project.
/// </summary>
internal interface IComposeResources
{
	INetwork CreateNetwork(ComposeResource network, string runtime, bool windows);

	IVolume CreateVolume(ComposeResource volume, string runtime);

	IContainer CreateContainer(ComposeServicePlan plan, IReadOnlyList<INetwork> networks);
}
