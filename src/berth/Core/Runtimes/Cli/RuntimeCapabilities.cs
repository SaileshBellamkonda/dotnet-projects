#nullable enable

using System;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// Names what a runtime can do beyond the common operations. The library reads it to place a container, and to decide what
/// it cannot use on a runtime, before anything is created.
/// </summary>
[Flags]
internal enum RuntimeCapabilities
{
	/// <summary>
	/// None of the optional features.
	/// </summary>
	None = 0,

	/// <summary>
	/// Containers can be paused and unpaused.
	/// </summary>
	Pause = 1 << 0,

	/// <summary>
	/// Containers can run privileged.
	/// </summary>
	Privileged = 1 << 1,

	/// <summary>
	/// Containers can get additional host name mappings.
	/// </summary>
	ExtraHosts = 1 << 2,

	/// <summary>
	/// The cgroup namespace mode of a container can be chosen.
	/// </summary>
	CgroupNamespace = 1 << 3,

	/// <summary>
	/// The MAC address of a container can be chosen.
	/// </summary>
	MacAddress = 1 << 4,

	/// <summary>
	/// The platform of an image or container can be chosen.
	/// </summary>
	Platform = 1 << 5,

	/// <summary>
	/// The socket of the engine can be mounted into a container.
	/// </summary>
	EngineSocket = 1 << 6,

	/// <summary>
	/// A container gets all its networks when it is created; none can be connected later.
	/// </summary>
	NetworksAtCreationOnly = 1 << 7,
}
