#nullable enable

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes a command that ran in a container.
/// </summary>
[PublicAPI]
public sealed class ContainerExecInspectResponse
{
	/// <summary>
	/// Gets or sets the exit code.
	/// </summary>
	/// <value>The exit code. The default is <see langword="null" />.</value>
	public long? ExitCode { get; set; }
}
