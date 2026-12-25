#nullable enable

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes the progress of a transfer.
/// </summary>
[PublicAPI]
public sealed class JSONProgress
{
	/// <summary>
	/// Gets or sets the amount done.
	/// </summary>
	/// <value>The amount done. The default is <see langword="null" />.</value>
	public long? Current { get; set; }

	/// <summary>
	/// Gets or sets the total amount.
	/// </summary>
	/// <value>The total amount. The default is <see langword="null" />.</value>
	public long? Total { get; set; }
}
