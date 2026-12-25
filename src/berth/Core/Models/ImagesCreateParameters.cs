#nullable enable

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes the image to pull.
/// </summary>
[PublicAPI]
public sealed class ImagesCreateParameters
{
	/// <summary>
	/// Gets or sets the image reference.
	/// </summary>
	/// <value>The image reference. The default is <see langword="null" />.</value>
	public string? FromImage { get; set; }

	/// <summary>
	/// Gets or sets the platform to pull.
	/// </summary>
	/// <value>The platform to pull. The default is <see langword="null" />.</value>
	public string? Platform { get; set; }
}
