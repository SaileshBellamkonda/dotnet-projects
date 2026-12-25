#nullable enable

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes a container in a list of containers.
/// </summary>
[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "Parameter modifiers and the runtime driver assign the collections, as with the types these replace.")]
[PublicAPI]
public sealed class ContainerListResponse
{
	/// <summary>
	/// Gets or sets the container ID.
	/// </summary>
	/// <value>The container ID. The default is <see langword="null" />.</value>
	public string? ID { get; set; }

	/// <summary>
	/// Gets or sets the image reference.
	/// </summary>
	/// <value>The image reference. The default is <see langword="null" />.</value>
	public string? Image { get; set; }

	/// <summary>
	/// Gets or sets the container labels.
	/// </summary>
	/// <value>The container labels. The default is <see langword="null" />.</value>
	public IDictionary<string, string>? Labels { get; set; }

	/// <summary>
	/// Gets or sets the network settings.
	/// </summary>
	/// <value>The network settings. The default is <see langword="null" />.</value>
	public NetworkSettingsSummary? NetworkSettings { get; set; }

	/// <summary>
	/// Gets or sets the state of the container, for example <c>running</c> or <c>exited</c>.
	/// </summary>
	/// <value>The state, or <see langword="null"/> when the engine sent none.</value>
	public string? State { get; set; }
}
