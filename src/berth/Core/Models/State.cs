#nullable enable

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes the runtime state of a container.
/// </summary>
[PublicAPI]
public sealed class State
{
	/// <summary>
	/// Gets or sets the status, for example <c>running</c>.
	/// </summary>
	/// <value>The status, for example <c>running</c>. The default is <see langword="null" />.</value>
	public string? Status { get; set; }

	/// <summary>
	/// Gets or sets the start time as the runtime reports it.
	/// </summary>
	/// <value>The start time as the runtime reports it. The default is <see langword="null" />.</value>
	public string? StartedAt { get; set; }

	/// <summary>
	/// Gets or sets the finish time as the runtime reports it.
	/// </summary>
	/// <value>The finish time as the runtime reports it. The default is <see langword="null" />.</value>
	public string? FinishedAt { get; set; }

	/// <summary>
	/// Gets or sets the health, present only for a container with a health check.
	/// </summary>
	/// <value>The health, present only for a container with a health check. The default is <see langword="null" />.</value>
	public Health? Health { get; set; }
}
