// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Containers;

/// <summary>
/// Docker container states.
/// </summary>
[PublicAPI]
[Flags]
[SuppressMessage("Design", "RCS1135:Declare enum member with zero value", Justification = "The states are bit masks; Undefined is the state of a container that does not exist, and HasFlag would match a zero member for every value.")]
public enum ContainerStates
{
	/// <summary>
	/// Docker container has not been created.
	/// </summary>
	[PublicAPI]
	Undefined = 0x1,

	/// <summary>
	/// Docker container is created.
	/// </summary>
	[PublicAPI]
	Created = 0x2,

	/// <summary>
	/// Docker container is restarting.
	/// </summary>
	[PublicAPI]
	Restarting = 0x4,

	/// <summary>
	/// Docker container is running.
	/// </summary>
	[PublicAPI]
	Running = 0x8,

	/// <summary>
	/// Docker container is paused.
	/// </summary>
	[PublicAPI]
	Paused = 0x10,

	/// <summary>
	/// Docker container is exited.
	/// </summary>
	[PublicAPI]
	Exited = 0x20,

	/// <summary>
	/// Docker container is dead.
	/// </summary>
	[PublicAPI]
	Dead = 0x40,
}
