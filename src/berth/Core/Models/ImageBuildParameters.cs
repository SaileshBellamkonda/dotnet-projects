#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes an image build.
/// </summary>
[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "Parameter modifiers and the runtime driver assign the collections, as with the types these replace.")]
[PublicAPI]
public sealed class ImageBuildParameters
{
	/// <summary>
	/// Gets or sets the path of the Dockerfile.
	/// </summary>
	/// <value>The path of the Dockerfile. The default is <see langword="null" />.</value>
	public string? Dockerfile { get; set; }

	/// <summary>
	/// Gets or sets the build stage to build.
	/// </summary>
	/// <value>The build stage to build. The default is <see langword="null" />.</value>
	public string? Target { get; set; }

	/// <summary>
	/// Gets or sets the target platform.
	/// </summary>
	/// <value>The target platform. The default is <see langword="null" />.</value>
	public string? Platform { get; set; }

	/// <summary>
	/// Gets or sets the image references to tag the result with.
	/// </summary>
	/// <value>The image references to tag the result with. The default is an empty list.</value>
	public IList<string> Tags { get; set; } = [];

	/// <summary>
	/// Gets or sets the build arguments.
	/// </summary>
	/// <value>The build arguments. The default is <see langword="null" />.</value>
	public IDictionary<string, string>? BuildArgs { get; set; }

	/// <summary>
	/// Gets or sets the image labels.
	/// </summary>
	/// <value>The image labels. The default is an empty dictionary.</value>
	public IDictionary<string, string> Labels { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);

	/// <summary>
	/// Gets or sets the network used while building.
	/// </summary>
	/// <value>The network used while building. The default is <see langword="null" />.</value>
	public string? NetworkMode { get; set; }

	/// <summary>
	/// Gets or sets the size of <c>/dev/shm</c> in bytes.
	/// </summary>
	/// <value>The size of <c>/dev/shm</c> in bytes. The default is <see langword="null" />.</value>
	public long? ShmSize { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the build cache is ignored.
	/// </summary>
	/// <value>A value indicating whether the build cache is ignored. The default is <see langword="null" />.</value>
	public bool? NoCache { get; set; }

	/// <summary>
	/// Gets or sets the pull behavior for base images.
	/// </summary>
	/// <value>The pull behavior for base images. The default is <see langword="null" />.</value>
	public string? Pull { get; set; }

	/// <summary>
	/// Gets or sets the additional host name mappings, each as <c>host:address</c>.
	/// </summary>
	/// <value>The additional host name mappings, each as <c>host:address</c>. The default is <see langword="null" />.</value>
	public IList<string>? ExtraHosts { get; set; }

	/// <summary>
	/// Gets or sets the images used as cache sources.
	/// </summary>
	/// <value>The images used as cache sources. The default is <see langword="null" />.</value>
	public IList<string>? CacheFrom { get; set; }

	/// <summary>
	/// Gets or sets the registry credentials, keyed by registry.
	/// </summary>
	/// <value>The registry credentials, keyed by registry. The default is <see langword="null" />.</value>
	public IDictionary<string, AuthConfig>? AuthConfigs { get; set; }

	/// <summary>
	/// Gets or sets the remote build context.
	/// </summary>
	/// <value>The remote build context. The default is <see langword="null" />.</value>
	public string? RemoteContext { get; set; }

	/// <summary>
	/// Gets or sets the build output specification.
	/// </summary>
	/// <value>The build output specification. The default is <see langword="null" />.</value>
	public string? Outputs { get; set; }

	/// <summary>
	/// Gets or sets the builder version.
	/// </summary>
	/// <value>The builder version. The default is <see langword="null" />.</value>
	public string? Version { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether intermediate containers are removed after a successful build.
	/// </summary>
	/// <value>A value indicating whether intermediate containers are removed after a successful build. The default is <see langword="null" />.</value>
	public bool? Remove { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether intermediate containers are always removed.
	/// </summary>
	/// <value>A value indicating whether intermediate containers are always removed. The default is <see langword="null" />.</value>
	public bool? ForceRemove { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the new layers are squashed into one.
	/// </summary>
	/// <value>A value indicating whether the new layers are squashed into one. The default is <see langword="null" />.</value>
	public bool? Squash { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether build output is suppressed.
	/// </summary>
	/// <value>A value indicating whether build output is suppressed. The default is <see langword="null" />.</value>
	public bool? SuppressOutput { get; set; }

	/// <summary>
	/// Gets or sets the CPUs the build may use.
	/// </summary>
	/// <value>The CPUs the build may use. The default is <see langword="null" />.</value>
	public string? CPUSetCPUs { get; set; }

	/// <summary>
	/// Gets or sets the relative CPU weight.
	/// </summary>
	/// <value>The relative CPU weight. The default is <see langword="null" />.</value>
	public long? CPUShares { get; set; }

	/// <summary>
	/// Gets or sets the CPU time in microseconds available in one period.
	/// </summary>
	/// <value>The CPU time in microseconds available in one period. The default is <see langword="null" />.</value>
	public long? CPUQuota { get; set; }

	/// <summary>
	/// Gets or sets the CPU scheduler period in microseconds.
	/// </summary>
	/// <value>The CPU scheduler period in microseconds. The default is <see langword="null" />.</value>
	public long? CPUPeriod { get; set; }

	/// <summary>
	/// Gets or sets the memory limit in bytes.
	/// </summary>
	/// <value>The memory limit in bytes. The default is <see langword="null" />.</value>
	public long? Memory { get; set; }

	/// <summary>
	/// Gets or sets the limit of memory plus swap in bytes.
	/// </summary>
	/// <value>The limit of memory plus swap in bytes. The default is <see langword="null" />.</value>
	public long? MemorySwap { get; set; }
}
