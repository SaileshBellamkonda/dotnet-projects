#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes the volume to create.
/// </summary>
[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "Parameter modifiers and the runtime driver assign the collections, as with the types these replace.")]
[PublicAPI]
public sealed class VolumesCreateParameters
{
	/// <summary>
	/// Gets or sets the volume name.
	/// </summary>
	/// <value>The volume name. The default is <see langword="null" />.</value>
	public string? Name { get; set; }

	/// <summary>
	/// Gets or sets the volume labels.
	/// </summary>
	/// <value>The volume labels. The default is an empty dictionary.</value>
	public IDictionary<string, string> Labels { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);
}
