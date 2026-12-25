#nullable enable

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes the configuration stored in an image.
/// </summary>
[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "Parameter modifiers and the runtime driver assign the collections, as with the types these replace.")]
[PublicAPI]
public sealed class DockerOCIImageConfig
{
	/// <summary>
	/// Gets or sets the image labels.
	/// </summary>
	/// <value>The image labels. The default is <see langword="null" />.</value>
	public IDictionary<string, string>? Labels { get; set; }
}
