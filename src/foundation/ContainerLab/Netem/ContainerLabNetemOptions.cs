// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Netem;

/// <summary>
/// The link-impairment settings applied to a node interface by <see cref="DeployedContainerLab.SetNetemAsync"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every property is optional and maps directly onto one <c>containerlab tools netem set</c> flag via
/// <see cref="Runner.ContainerLabArgumentBuilder.BuildNetemSet"/>: a <see langword="null"/> property omits that
/// flag entirely instead of sending an empty or zero value, so a caller that only wants to impair, say, latency
/// does not also implicitly zero out loss or corruption. <see cref="Delay"/>, <see cref="Jitter"/>, and
/// <see cref="Rate"/> are passed through verbatim in whatever unit/format containerlab's own CLI expects (for
/// example <c>"100ms"</c> or <c>"1000kbit"</c>) — this type does not validate or convert them, matching
/// <see cref="Runner.ContainerLabArgumentBuilder.BuildNetemSet"/>'s own documented behavior, since the exact
/// unit/format containerlab's CLI expects was not exercised by this library's early Docker spike.
/// </para>
/// <para>
/// Supplying every property as <see langword="null"/> sends <c>tools netem set</c> with no impairment flags at
/// all; callers that want to clear impairments entirely should prefer <see cref="DeployedContainerLab.ResetNetemAsync"/>
/// instead, which maps onto the dedicated <c>tools netem reset</c> subcommand.
/// </para>
/// </remarks>
/// <seealso cref="DeployedContainerLab"/>
/// <seealso cref="Runner.ContainerLabArgumentBuilder"/>
public sealed record ContainerLabNetemOptions
{
	/// <summary>Gets the egress delay to apply to the interface.</summary>
	/// <value>A containerlab-formatted duration string (for example <c>"100ms"</c>), or <see langword="null"/> to omit <c>--delay</c>.</value>
	public string? Delay { get; init; }

	/// <summary>Gets the egress delay jitter to apply to the interface.</summary>
	/// <value>A containerlab-formatted duration string (for example <c>"10ms"</c>), or <see langword="null"/> to omit <c>--jitter</c>.</value>
	public string? Jitter { get; init; }

	/// <summary>Gets the packet loss percentage to apply to the interface.</summary>
	/// <value>A percentage, or <see langword="null"/> to omit <c>--loss</c>.</value>
	public double? Loss { get; init; }

	/// <summary>Gets the egress rate limit to apply to the interface.</summary>
	/// <value>A containerlab-formatted rate string (for example <c>"1000kbit"</c>), or <see langword="null"/> to omit <c>--rate</c>.</value>
	public string? Rate { get; init; }

	/// <summary>Gets the packet corruption percentage to apply to the interface.</summary>
	/// <value>A percentage, or <see langword="null"/> to omit <c>--corruption</c>.</value>
	public double? Corruption { get; init; }
}
