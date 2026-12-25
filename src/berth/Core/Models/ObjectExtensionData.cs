#nullable enable

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Holds data without a fixed shape.
/// </summary>
[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "Parameter modifiers and the runtime driver assign the collections, as with the types these replace.")]
[PublicAPI]
public sealed class ObjectExtensionData
{
	/// <summary>
	/// Gets or sets the data, keyed by name.
	/// </summary>
	/// <value>The data, keyed by name. The default is <see langword="null" />.</value>
	public IDictionary<string, object>? ExtensionData { get; set; }
}
