#nullable enable

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes the host side of a published container port.
/// </summary>
[PublicAPI]
public sealed class PortBinding
{
	/// <summary>
	/// Gets or sets the host address.
	/// </summary>
	/// <value>The host address. The default is <see langword="null" />.</value>
	public string? HostIP { get; set; }

	/// <summary>
	/// Gets or sets the host port.
	/// </summary>
	/// <value>The host port. The default is <see langword="null" />.</value>
	public string? HostPort { get; set; }
}
