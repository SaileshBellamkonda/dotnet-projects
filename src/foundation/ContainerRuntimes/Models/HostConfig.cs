namespace GoldBull.ContainerRuntimes.Models;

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

	/// <summary>
	/// Gets or sets the PID namespace mode, for example <c>host</c>.
	/// </summary>
	/// <value>The PID namespace mode, for example <c>host</c>. The default is <see langword="null" />.</value>
	public string? PidMode { get; set; }

	/// <summary>
	/// Gets or sets the bind mounts in the <c>source:target[:options]</c> form of the engine.
	/// </summary>
	/// <value>The bind mounts. The default is <see langword="null" />.</value>
	/// <remarks>Unlike <see cref="Mounts" />, the engine creates a source that does not exist.</remarks>
	public IList<string>? Binds { get; set; }

	/// <summary>
	/// Gets or sets the Linux capabilities to drop, <c>ALL</c> for every one.
	/// </summary>
	/// <value>The capabilities to drop. The default is <see langword="null" />.</value>
	public IList<string>? CapDrop { get; set; }

	/// <summary>
	/// Gets or sets the security options, for example <c>no-new-privileges</c>.
	/// </summary>
	/// <value>The security options. The default is <see langword="null" />.</value>
	public IList<string>? SecurityOpt { get; set; }

	/// <summary>
	/// Gets or sets the memory limit in bytes.
	/// </summary>
	/// <value>The limit; zero, the default, sets none.</value>
	public long Memory { get; set; }

	/// <summary>
	/// Gets or sets the limit of memory and swap together in bytes.
	/// </summary>
	/// <value>The limit; zero, the default, leaves it to the engine.</value>
	public long MemorySwap { get; set; }

	/// <summary>
	/// Gets or sets the processor share in billionths of a processor.
	/// </summary>
	/// <value>The share; zero, the default, sets no limit.</value>
	public long NanoCPUs { get; set; }

	/// <summary>
	/// Gets or sets the number of processes the container may have.
	/// </summary>
	/// <value>The limit. The default is <see langword="null" />, which sets none.</value>
	public long? PidsLimit { get; set; }

	/// <summary>
	/// Gets or sets how the engine keeps the logs of the container.
	/// </summary>
	/// <value>The settings. The default is <see langword="null" />, which leaves them to the engine.</value>
	public LogConfig? LogConfig { get; set; }
}
