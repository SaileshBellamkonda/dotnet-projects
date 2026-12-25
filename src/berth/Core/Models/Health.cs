#nullable enable

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes the health of a container.
/// </summary>
[PublicAPI]
public sealed class Health
{
	/// <summary>
	/// Gets or sets the health status, for example <c>healthy</c>.
	/// </summary>
	/// <value>The health status, for example <c>healthy</c>. The default is <see langword="null" />.</value>
	public string? Status { get; set; }

	/// <summary>
	/// Gets or sets the number of consecutive failed checks.
	/// </summary>
	/// <value>The number of consecutive failed checks. The default is zero.</value>
	public long FailingStreak { get; set; }
}
