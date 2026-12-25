#nullable enable

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes one progress message of an image pull or build.
/// </summary>
[PublicAPI]
public sealed class JSONMessage
{
	/// <summary>
	/// Gets or sets the ID of the layer or step.
	/// </summary>
	/// <value>The ID of the layer or step. The default is <see langword="null" />.</value>
	public string? ID { get; set; }

	/// <summary>
	/// Gets or sets the output text.
	/// </summary>
	/// <value>The output text. The default is <see langword="null" />.</value>
	public string? Stream { get; set; }

	/// <summary>
	/// Gets or sets the status text.
	/// </summary>
	/// <value>The status text. The default is <see langword="null" />.</value>
	public string? Status { get; set; }

	/// <summary>
	/// Gets or sets the progress of a transfer.
	/// </summary>
	/// <value>The progress of a transfer. The default is <see langword="null" />.</value>
	public JSONProgress? Progress { get; set; }

	/// <summary>
	/// Gets or sets the error.
	/// </summary>
	/// <value>The error. The default is <see langword="null" />.</value>
	public JSONError? Error { get; set; }

	/// <summary>
	/// Gets or sets the auxiliary data.
	/// </summary>
	/// <value>The auxiliary data. The default is <see langword="null" />.</value>
	public ObjectExtensionData? Aux { get; set; }
}
