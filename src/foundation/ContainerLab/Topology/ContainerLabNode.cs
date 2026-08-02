// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Topology;

/// <summary>
/// The configuration of a single node within a <see cref="ContainerLabTopology"/>.
/// </summary>
/// <remarks>
/// <para>
/// Maps to one entry under the <c>topology.nodes</c> block of a containerlab topology file; the node's name is the
/// key of the owning <see cref="ContainerLabTopology.Nodes"/> dictionary, not a property here. Every property is
/// optional: <see cref="ContainerLabTopologyDocumentWriter"/> omits a field from the rendered document entirely
/// when it is <see langword="null"/> or an empty collection, letting containerlab fall back to its own defaults
/// (for example, <see cref="Kind"/> defaults to <c>"linux"</c> when omitted).
/// </para>
/// <para>
/// <see cref="Ports"/> entries use containerlab's own port-publishing syntax. A bare port number (for example
/// <c>"2222"</c>) publishes that container port to a random host port, confirmed end-to-end against the real
/// <c>ghcr.io/srl-labs/clab</c> image; the assigned host port is read back after deployment rather than reserved up
/// front.
/// </para>
/// <para>
/// Every string value here, and every key and value of <see cref="Env"/> and <see cref="Labels"/>, passes through
/// containerlab's own template-injection and variable-expansion handling when the document is written; see
/// <see cref="ContainerLabTopologyValidator"/>.
/// </para>
/// </remarks>
public sealed record ContainerLabNode
{
	/// <summary>Gets the containerlab node kind.</summary>
	/// <value>
	/// A kind name recognized by containerlab (for example <c>"linux"</c>), or <see langword="null"/> to use
	/// containerlab's own default (<c>"linux"</c>).
	/// </value>
	public string? Kind { get; init; }

	/// <summary>Gets the container image to deploy for the node.</summary>
	/// <value>
	/// An image reference (for example <c>"alpine:3.20"</c>), or <see langword="null"/> when the node's
	/// <see cref="Kind"/> supplies its own built-in image.
	/// </value>
	public string? Image { get; init; }

	/// <summary>Gets the container ports to publish.</summary>
	/// <value>A list of containerlab port-publishing strings; empty when nothing is published.</value>
	/// <remarks>
	/// A deploy accepts only a bare port number (<c>"2222"</c>) or a <c>"host:container"</c> pair, so no protocol suffix such as <c>/udp</c> and no bind address.
	/// The assigned host port is read back for TCP only.
	/// </remarks>
	public IReadOnlyList<string> Ports { get; init; } = [];

	/// <summary>Gets the environment variables to set on the node's container.</summary>
	/// <value>A map of environment variable name to value; empty when none are set.</value>
	public IReadOnlyDictionary<string, string> Env { get; init; } = new Dictionary<string, string>();

	/// <summary>Gets the free-form labels to set on the node's container.</summary>
	/// <value>A map of label name to value; empty when none are set.</value>
	public IReadOnlyDictionary<string, string> Labels { get; init; } = new Dictionary<string, string>();

	/// <summary>Gets the command to run in the node's container in place of its image's default entrypoint command.</summary>
	/// <value>A shell command string, or <see langword="null"/> to use the image's own default.</value>
	public string? Cmd { get; init; }

	/// <summary>Gets the Linux capabilities to add to the node's container.</summary>
	/// <value>
	/// A list of capability names (for example <c>"NET_ADMIN"</c>, needed for a node to run <c>ip link set</c>
	/// against its own interfaces); empty when nothing beyond Docker's default capability set is needed.
	/// </value>
	public IReadOnlyList<string> CapAdd { get; init; } = [];
}
