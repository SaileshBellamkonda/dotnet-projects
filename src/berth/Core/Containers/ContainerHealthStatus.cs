// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Containers;

/// <summary>
/// Docker container health status.
/// </summary>
[PublicAPI]
[Flags]
[SuppressMessage("Design", "RCS1135:Declare enum member with zero value", Justification = "The states are bit masks; Undefined is the state of a container that does not exist, and HasFlag would match a zero member for every value.")]
public enum ContainerHealthStatus
{
	/// <summary>
	/// Docker container has not been created.
	/// </summary>
	[PublicAPI]
	Undefined = 0x1,

	/// <summary>
	/// Docker container has no health check assigned.
	/// </summary>
	[PublicAPI]
	None = 0x2,

	/// <summary>
	/// Docker container is starting.
	/// </summary>
	[PublicAPI]
	Starting = 0x4,

	/// <summary>
	/// Docker container is healthy.
	/// </summary>
	[PublicAPI]
	Healthy = 0x8,

	/// <summary>
	/// Docker container is unhealthy.
	/// </summary>
	[PublicAPI]
	Unhealthy = 0x10,
}
