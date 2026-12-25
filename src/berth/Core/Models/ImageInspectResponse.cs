#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes an inspected image.
/// </summary>
[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "Parameter modifiers and the runtime driver assign the collections, as with the types these replace.")]
[PublicAPI]
public sealed class ImageInspectResponse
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

	/// <summary>
	/// Gets or sets the creation time.
	/// </summary>
	/// <value>The creation time. The default is <see langword="null" />.</value>
	public DateTime? Created { get; set; }

	/// <summary>
	/// Gets or sets the operating system.
	/// </summary>
	/// <value>The operating system. The default is <see langword="null" />.</value>
	public string? Os { get; set; }

	/// <summary>
	/// Gets or sets the CPU architecture.
	/// </summary>
	/// <value>The CPU architecture. The default is <see langword="null" />.</value>
	public string? Architecture { get; set; }

	/// <summary>
	/// Gets or sets the image configuration.
	/// </summary>
	/// <value>The image configuration. The default is <see langword="null" />.</value>
	public DockerOCIImageConfig? Config { get; set; }
}
