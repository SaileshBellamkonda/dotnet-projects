#nullable enable

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes a mount of a container.
/// </summary>
[PublicAPI]
public sealed class Mount
{
	/// <summary>
	/// Gets or sets the mount type, for example <c>bind</c> or <c>volume</c>.
	/// </summary>
	/// <value>The mount type, for example <c>bind</c> or <c>volume</c>. The default is <see langword="null" />.</value>
	public string? Type { get; set; }

	/// <summary>
	/// Gets or sets the host path or volume name.
	/// </summary>
	/// <value>The host path or volume name. The default is <see langword="null" />.</value>
	public string? Source { get; set; }

	/// <summary>
	/// Gets or sets the path inside the container.
	/// </summary>
	/// <value>The path inside the container. The default is <see langword="null" />.</value>
	public string? Target { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the mount is read-only.
	/// </summary>
	/// <value>A value indicating whether the mount is read-only. The default is <see langword="null" />.</value>
	public bool? ReadOnly { get; set; }
}
