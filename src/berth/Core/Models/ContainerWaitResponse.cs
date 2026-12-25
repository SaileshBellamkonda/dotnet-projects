#nullable enable

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes a container that stopped.
/// </summary>
[PublicAPI]
public sealed class ContainerWaitResponse
{
	/// <summary>
	/// Gets or sets the exit code.
	/// </summary>
	/// <value>The exit code. The default is zero.</value>
	public long StatusCode { get; set; }
}
