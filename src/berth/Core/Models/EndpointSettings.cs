#nullable enable

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes the endpoint of a container in a network.
/// </summary>
[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "Parameter modifiers and the runtime driver assign the collections, as with the types these replace.")]
[PublicAPI]
public sealed class EndpointSettings
{
	/// <summary>
	/// Gets or sets the names under which other containers reach this one.
	/// </summary>
	/// <value>The names under which other containers reach this one. The default is <see langword="null" />.</value>
	public IList<string>? Aliases { get; set; }

	/// <summary>
	/// Gets or sets the MAC address.
	/// </summary>
	/// <value>The MAC address. The default is <see langword="null" />.</value>
	public string? MacAddress { get; set; }

	/// <summary>
	/// Gets or sets the IPv4 address.
	/// </summary>
	/// <value>The IPv4 address. The default is <see langword="null" />.</value>
	public string? IPAddress { get; set; }

	/// <summary>
	/// Gets or sets the gateway address.
	/// </summary>
	/// <value>The gateway address. The default is <see langword="null" />.</value>
	public string? Gateway { get; set; }
}
