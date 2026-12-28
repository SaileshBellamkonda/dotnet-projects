#nullable enable

using System;
using System.Collections.Generic;

namespace GoldBull.Berth.Compose;

/// <summary>
/// The operating system a compose service runs on.
/// </summary>
internal enum ComposePlatform
{
	/// <summary>A Linux container, also when the service names no platform.</summary>
	Linux,

	/// <summary>A Windows container.</summary>
	Windows,
}

/// <summary>
/// What a dependency has to reach before the service that names it starts.
/// </summary>
internal enum ComposeCondition
{
	/// <summary>The dependency runs.</summary>
	Started,

	/// <summary>The health check of the dependency passes.</summary>
	Healthy,

	/// <summary>The dependency has ended with exit code 0.</summary>
	CompletedSuccessfully,
}

/// <summary>
/// The project of one or more compose files.
/// </summary>
internal sealed record ComposeProject(
	string Name,
	IReadOnlyDictionary<string, ComposeService> Services,
	IReadOnlyDictionary<string, ComposeResource> Networks,
	IReadOnlyDictionary<string, ComposeResource> Volumes);

/// <summary>
/// A network or a named volume of a project.
/// </summary>
/// <param name="Name">The name on the engine.</param>
/// <param name="External">Whether it exists already and is neither made nor removed.</param>
/// <param name="Driver">The driver, or <see langword="null" /> for the default of the engine.</param>
/// <param name="DriverOptions">The options of the driver.</param>
/// <param name="Labels">The labels.</param>
internal sealed record ComposeResource(
	string Name,
	bool External,
	string? Driver,
	IReadOnlyDictionary<string, string> DriverOptions,
	IReadOnlyDictionary<string, string> Labels);

/// <summary>
/// A service of a project.
/// </summary>
internal sealed record ComposeService
{
	public required string Name { get; init; }

	public required string Image { get; init; }

	public ComposePlatform Platform { get; init; }

	/// <summary>Gets the platform as written, such as <c>linux/arm64</c>.</summary>
	public string? PlatformName { get; init; }

	/// <summary>Gets the command; <see langword="null" /> keeps the one of the image and an empty one clears it.</summary>
	public IReadOnlyList<string>? Command { get; init; }

	/// <summary>Gets the entrypoint; <see langword="null" /> keeps the one of the image and an empty one clears it.</summary>
	public IReadOnlyList<string>? Entrypoint { get; init; }

	public required IReadOnlyDictionary<string, string> Environment { get; init; }

	public required IReadOnlyList<ComposePort> Ports { get; init; }

	public required IReadOnlyList<ComposePort> Expose { get; init; }

	public required IReadOnlyList<ComposeMount> Mounts { get; init; }

	/// <summary>Gets the networks by their key in the file, each with the further names of the service on it.</summary>
	public required IReadOnlyDictionary<string, IReadOnlyList<string>> Networks { get; init; }

	public required IReadOnlyDictionary<string, ComposeDependency> DependsOn { get; init; }

	public ComposeHealthCheck? HealthCheck { get; init; }

	public required IReadOnlyDictionary<string, string> Labels { get; init; }

	public string? Restart { get; init; }

	public string? User { get; init; }

	public string? WorkingDirectory { get; init; }

	public required IReadOnlyList<string> AddedCapabilities { get; init; }

	/// <summary>Gets the temporary file systems, each a path with its options after a colon.</summary>
	public required IReadOnlyList<string> TemporaryFileSystems { get; init; }

	public string? Hostname { get; init; }
}

/// <summary>
/// A port of a service.
/// </summary>
/// <param name="ContainerPort">The port inside the container.</param>
/// <param name="Protocol">The protocol, such as <c>tcp</c>.</param>
/// <param name="HostPort">The fixed port of the host, or <see langword="null" /> for one the engine chooses.</param>
/// <param name="HostIp">The host address to publish on, or <see langword="null" /> for the default.</param>
internal sealed record ComposePort(ushort ContainerPort, string Protocol, ushort? HostPort = null, string? HostIp = null);

/// <summary>
/// A mount of a service.
/// </summary>
/// <param name="Type"><c>bind</c>, <c>volume</c> or <c>tmpfs</c>.</param>
/// <param name="Source">The full host path of a bind, the key of a named volume, or <see langword="null" />.</param>
/// <param name="Target">The path inside the container.</param>
/// <param name="ReadOnly">Whether the container cannot write to it.</param>
/// <param name="Size">The size limit of a temporary file system in bytes.</param>
/// <param name="Mode">The file mode of a temporary file system.</param>
internal sealed record ComposeMount(string Type, string? Source, string Target, bool ReadOnly = false, long? Size = null, long? Mode = null);

/// <summary>
/// A dependency of a service on another one.
/// </summary>
/// <param name="Condition">What the dependency has to reach.</param>
/// <param name="Required">Whether the service fails when the dependency cannot reach it.</param>
internal sealed record ComposeDependency(ComposeCondition Condition, bool Required = true);

/// <summary>
/// The health check of a service.
/// </summary>
/// <param name="Disabled">Whether the check of the image is switched off.</param>
/// <param name="Test">The command, led by <c>CMD</c> or <c>CMD-SHELL</c>; empty keeps the one of the image.</param>
/// <param name="Interval">The time between two checks.</param>
/// <param name="Timeout">The time one check may take.</param>
/// <param name="StartPeriod">The time in which failures do not count.</param>
/// <param name="Retries">The failures in a row that make the container unhealthy.</param>
internal sealed record ComposeHealthCheck(
	bool Disabled,
	IReadOnlyList<string> Test,
	TimeSpan? Interval = null,
	TimeSpan? Timeout = null,
	TimeSpan? StartPeriod = null,
	int? Retries = null);
