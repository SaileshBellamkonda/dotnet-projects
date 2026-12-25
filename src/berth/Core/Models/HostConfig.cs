#nullable enable

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes the container settings that depend on the host.
/// </summary>
[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "Parameter modifiers and the runtime driver assign the collections, as with the types these replace.")]
[PublicAPI]
public sealed class HostConfig
{
	/// <summary>
	/// Gets or sets a value indicating whether the container is removed when it exits.
	/// </summary>
	/// <value>A value indicating whether the container is removed when it exits. The default is <see langword="false" />.</value>
	public bool AutoRemove { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the container runs privileged.
	/// </summary>
	/// <value>A value indicating whether the container runs privileged. The default is <see langword="false" />.</value>
	public bool Privileged { get; set; }

	/// <summary>
	/// Gets or sets the additional host name mappings, each as <c>host:address</c>.
	/// </summary>
	/// <value>The additional host name mappings, each as <c>host:address</c>. The default is <see langword="null" />.</value>
	public IList<string>? ExtraHosts { get; set; }

	/// <summary>
	/// Gets or sets the host bindings of the container ports, keyed like <c>80/tcp</c>.
	/// </summary>
	/// <value>The host bindings of the container ports, keyed like <c>80/tcp</c>. The default is <see langword="null" />.</value>
	public IDictionary<string, IList<PortBinding>>? PortBindings { get; set; }

	/// <summary>
	/// Gets or sets the mounts of the container.
	/// </summary>
	/// <value>The mounts of the container. The default is <see langword="null" />.</value>
	public IList<Mount>? Mounts { get; set; }

	/// <summary>
	/// Gets or sets the Linux capabilities to add.
	/// </summary>
	/// <value>The Linux capabilities to add. The default is <see langword="null" />.</value>
	public IList<string>? CapAdd { get; set; }

	/// <summary>
	/// Gets or sets the cgroup namespace mode, for example <c>host</c>.
	/// </summary>
	/// <value>The cgroup namespace mode, for example <c>host</c>. The default is <see langword="null" />.</value>
	public string? CgroupnsMode { get; set; }
}
