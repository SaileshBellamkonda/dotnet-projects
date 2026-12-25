#nullable enable

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes the network settings of an inspected container.
/// </summary>
[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "Parameter modifiers and the runtime driver assign the collections, as with the types these replace.")]
[PublicAPI]
public sealed class NetworkSettings
{
	/// <summary>
	/// Gets or sets the published ports, keyed like <c>80/tcp</c>.
	/// </summary>
	/// <value>The published ports, keyed like <c>80/tcp</c>. The default is <see langword="null" />.</value>
	public IDictionary<string, IList<PortBinding>>? Ports { get; set; }

	/// <summary>
	/// Gets or sets the endpoints, keyed by network name.
	/// </summary>
	/// <value>The endpoints, keyed by network name. The default is <see langword="null" />.</value>
	public IDictionary<string, EndpointSettings>? Networks { get; set; }
}
