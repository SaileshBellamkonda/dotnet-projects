namespace GoldBull.ContainerRuntimes.Models;

/// <summary>
/// Describes an inspected container.
/// </summary>
[PublicAPI]
public sealed class ContainerInspectResponse
{
	/// <summary>
	/// Gets or sets the container ID.
	/// </summary>
	/// <value>The container ID. The default is <see langword="null" />.</value>
	public string? ID { get; set; }

	/// <summary>
	/// Gets or sets the container name.
	/// </summary>
	/// <value>The container name. The default is <see langword="null" />.</value>
	public string? Name { get; set; }

	/// <summary>
	/// Gets or sets the creation time.
	/// </summary>
	/// <value>The creation time. The default is <see cref="DateTime.MinValue" />.</value>
	public DateTime Created { get; set; }

	/// <summary>
	/// Gets or sets the runtime state.
	/// </summary>
	/// <value>The runtime state. The default is <see langword="null" />.</value>
	public State? State { get; set; }

	/// <summary>
	/// Gets or sets the network settings.
	/// </summary>
	/// <value>The network settings. The default is <see langword="null" />.</value>
	public NetworkSettings? NetworkSettings { get; set; }

	/// <summary>
	/// Gets or sets the host settings of the container. The docker runtime fills <see cref="Models.HostConfig.AutoRemove"/> only.
	/// </summary>
	/// <value>The host settings, or <see langword="null"/> when the engine sent none.</value>
	public HostConfig? HostConfig { get; set; }

	/// <summary>
	/// Gets or sets what the container was created with. The docker and nerdctl runtimes fill it.
	/// </summary>
	/// <value>The configuration. The default is <see langword="null" />.</value>
	public ContainerConfig? Config { get; set; }
}
