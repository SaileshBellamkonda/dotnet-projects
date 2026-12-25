#nullable enable

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes a network.
/// </summary>
[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "Parameter modifiers and the runtime driver assign the collections, as with the types these replace.")]
[PublicAPI]
public sealed class NetworkResponse
{
	/// <summary>
	/// Gets or sets the network ID.
	/// </summary>
	/// <value>The network ID. The default is <see langword="null" />.</value>
	public string? ID { get; set; }

	/// <summary>
	/// Gets or sets the network name.
	/// </summary>
	/// <value>The network name. The default is <see langword="null" />.</value>
	public string? Name { get; set; }

	/// <summary>
	/// Gets or sets the driver options.
	/// </summary>
	/// <value>The driver options. The default is <see langword="null" />.</value>
	public IDictionary<string, string>? Options { get; set; }

	/// <summary>
	/// Gets or sets the network labels.
	/// </summary>
	/// <value>The network labels. The default is <see langword="null" />.</value>
	public IDictionary<string, string>? Labels { get; set; }
}
