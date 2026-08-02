// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Inspect;

/// <summary>
/// The per-node fields reported by <c>containerlab inspect --format json</c> for one deployed node.
/// </summary>
/// <remarks>
/// <para>
/// SHAPE CONFIRMED FOR THE DICT-KEYED FORM, from a real sample captured against the pinned <c>ghcr.io/srl-labs/clab:0.79.0</c>
/// image during this library's own Docker-gated testing (a two-node <c>linux</c>/alpine lab): every field here was
/// present except <see cref="Owner"/>, which the sample omitted entirely (hence it stays nullable). The flat-array candidate
/// shape (see <see cref="ContainerLabInspectResult"/>/<see cref="ContainerLabJsonContext"/>) remains unverified/hypothetical —
/// only the dict-keyed-by-lab-name form was ever observed — and is kept only as a defensive fallback.
/// </para>
/// <para>
/// <see cref="Name"/> and <see cref="LabName"/> are marked <see langword="required"/> because every documented example shows them present on every node; the
/// remaining fields are nullable because their presence across node states (starting, running, stopped) is not confirmed.
/// </para>
/// <para>
/// No <c>ports</c> field: plain <c>inspect</c> does not report published ports. <c>inspect --details</c>, or a direct Docker.DotNet container inspect by the
/// <c>clab-&lt;lab&gt;-&lt;node&gt;</c> container name, is needed for that (see the "Reaching deployed nodes" section of docs/guide/containerlab/index.md) — a concern of
/// <c>ContainerLabEnvironment</c>/<c>DeployedContainerLab</c>, not this type.
/// </para>
/// </remarks>
/// <seealso cref="ContainerLabInspectResult"/>
/// <seealso cref="ContainerLabJsonContext"/>
public sealed record ContainerLabNodeStatus
{
	/// <summary>Gets the name of the lab the node belongs to.</summary>
	/// <value>The resolved (possibly suffixed) lab name, as containerlab itself reports it.</value>
	[JsonPropertyName("lab_name")]
	public required string LabName { get; init; }

	/// <summary>Gets the topology file path as containerlab was invoked with it.</summary>
	/// <value>A relative or absolute path, or <see langword="null"/> if not reported.</value>
	[JsonPropertyName("labPath")]
	public string? LabPath { get; init; }

	/// <summary>Gets the absolute topology file path.</summary>
	/// <value>An absolute path, or <see langword="null"/> if not reported.</value>
	[JsonPropertyName("absLabPath")]
	public string? AbsLabPath { get; init; }

	/// <summary>Gets the node's full container name.</summary>
	/// <value>
	/// The full <c>&lt;prefix&gt;-&lt;lab&gt;-&lt;node&gt;</c> container name (<c>prefix</c> defaulting to
	/// <c>"clab"</c>), as in a real captured sample — <b>not</b> the bare topology node name. A caller matching against
	/// a bare node name must reconstruct the same prefix-lab-node form, as
	/// <c>ContainerLabEnvironment.ConfirmNodesReportedAsync</c> does.
	/// </value>
	[JsonPropertyName("name")]
	public required string Name { get; init; }

	/// <summary>Gets the node's Docker container identifier.</summary>
	/// <value>A container ID, or <see langword="null"/> if not reported.</value>
	[JsonPropertyName("container_id")]
	public string? ContainerId { get; init; }

	/// <summary>Gets the node's container image.</summary>
	/// <value>An image reference, or <see langword="null"/> if not reported.</value>
	[JsonPropertyName("image")]
	public string? Image { get; init; }

	/// <summary>Gets the node's containerlab kind.</summary>
	/// <value>A kind name (for example <c>linux</c> or <c>srl</c>), or <see langword="null"/> if not reported.</value>
	[JsonPropertyName("kind")]
	public string? Kind { get; init; }

	/// <summary>Gets the node's container state.</summary>
	/// <value>A Docker container state (for example <c>running</c>), or <see langword="null"/> if not reported. Not the same signal as "the node finished booting" — see the "Wait strategies" section of docs/guide/containerlab/index.md.</value>
	[JsonPropertyName("state")]
	public string? State { get; init; }

	/// <summary>Gets the node's container status detail.</summary>
	/// <value>A free-form status string, or <see langword="null"/> if not reported.</value>
	[JsonPropertyName("status")]
	public string? Status { get; init; }

	/// <summary>Gets the node's management-network IPv4 address.</summary>
	/// <value>An IPv4 address, or <see langword="null"/> if not reported or not assigned.</value>
	[JsonPropertyName("ipv4_address")]
	public string? Ipv4Address { get; init; }

	/// <summary>Gets the node's management-network IPv6 address.</summary>
	/// <value>An IPv6 address, or <see langword="null"/> if not reported or not assigned.</value>
	[JsonPropertyName("ipv6_address")]
	public string? Ipv6Address { get; init; }

	/// <summary>Gets the owner recorded for the node.</summary>
	/// <value>An owner identifier (typically the user that ran <c>deploy</c>), or <see langword="null"/> if not reported.</value>
	[JsonPropertyName("owner")]
	public string? Owner { get; init; }
}
