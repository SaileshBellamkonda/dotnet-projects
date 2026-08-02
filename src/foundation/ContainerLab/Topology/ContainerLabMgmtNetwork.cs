// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Topology;

/// <summary>
/// The management network settings of a <see cref="ContainerLabTopology"/>.
/// </summary>
/// <remarks>
/// <para>
/// Maps to the <c>mgmt</c> block of a containerlab topology file. Every property is optional and independently
/// omitted from the rendered document by <see cref="ContainerLabTopologyDocumentWriter"/> when left
/// <see langword="null"/>, letting containerlab fall back to its own defaults for whichever ones are not set.
/// </para>
/// <para>
/// <see cref="Ipv4Subnet"/> and <see cref="Ipv6Subnet"/> each accept the literal string <c>"auto"</c> in addition to
/// a CIDR value, confirmed directly against containerlab's own topology JSON schema (the <c>mgmt.ipv4-subnet</c>/
/// <c>ipv6-subnet</c> pattern matches either a CIDR or the literal <c>auto</c>): containerlab allocates the subnet
/// itself rather than requiring the caller to pick one, which matters when several labs may deploy concurrently on
/// the same host.
/// </para>
/// </remarks>
public sealed record ContainerLabMgmtNetwork
{
	/// <summary>Gets the name of the management network.</summary>
	/// <value>The network name, or <see langword="null"/> to let containerlab generate one.</value>
	public string? Network { get; init; }

	/// <summary>Gets the IPv4 subnet of the management network.</summary>
	/// <value>
	/// A CIDR value (for example <c>"172.20.20.0/24"</c>), the literal <c>"auto"</c>, or <see langword="null"/> to
	/// let containerlab decide.
	/// </value>
	public string? Ipv4Subnet { get; init; }

	/// <summary>Gets the IPv6 subnet of the management network.</summary>
	/// <value>A CIDR value, the literal <c>"auto"</c>, or <see langword="null"/> to let containerlab decide.</value>
	public string? Ipv6Subnet { get; init; }
}
