#nullable enable

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes an image in a list of images.
/// </summary>
[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "Parameter modifiers and the runtime driver assign the collections, as with the types these replace.")]
[PublicAPI]
public sealed class ImagesListResponse
{
	/// <summary>
	/// Gets or sets the image ID.
	/// </summary>
	/// <value>The image ID. The default is <see langword="null" />.</value>
	public string? ID { get; set; }

	/// <summary>
	/// Gets or sets the image references that point to the image.
	/// </summary>
	/// <value>The image references that point to the image. The default is <see langword="null" />.</value>
	public IList<string>? RepoTags { get; set; }
}
