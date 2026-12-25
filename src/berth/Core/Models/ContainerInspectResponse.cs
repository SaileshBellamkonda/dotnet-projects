#nullable enable

using System;
using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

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
}
