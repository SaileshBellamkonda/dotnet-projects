#nullable enable

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes the network endpoints of a container to create.
/// </summary>
[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "Parameter modifiers and the runtime driver assign the collections, as with the types these replace.")]
[PublicAPI]
public sealed class NetworkingConfig
{
	/// <summary>
	/// Gets or sets the endpoint settings, keyed by network name.
	/// </summary>
	/// <value>The endpoint settings, keyed by network name. The default is <see langword="null" />.</value>
	public IDictionary<string, EndpointSettings>? EndpointsConfig { get; set; }
}
