#nullable enable

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes the network settings of a container in a list of containers.
/// </summary>
[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "Parameter modifiers and the runtime driver assign the collections, as with the types these replace.")]
[PublicAPI]
public sealed class NetworkSettingsSummary
{
	/// <summary>
	/// Gets or sets the endpoints, keyed by network name.
	/// </summary>
	/// <value>The endpoints, keyed by network name. The default is <see langword="null" />.</value>
	public IDictionary<string, EndpointSettings>? Networks { get; set; }
}
