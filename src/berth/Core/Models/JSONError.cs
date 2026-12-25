#nullable enable

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes an error of an image pull or build.
/// </summary>
[PublicAPI]
public sealed class JSONError
{
	/// <summary>
	/// Gets or sets the error message.
	/// </summary>
	/// <value>The error message. The default is <see langword="null" />.</value>
	public string? Message { get; set; }
}
