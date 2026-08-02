// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Topology;

/// <summary>
/// A fluent builder that assembles an immutable <see cref="ContainerLabTopology"/> one node and link at a time.
/// </summary>
/// <remarks>
/// <para>
/// Usage starts with <see cref="Create(string)"/> and ends with <see cref="Build"/>:
/// <code>
/// ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab-name")
///     .AddNode("n1", kind: "linux", image: "alpine:3.20")
///     .AddNode("n2", kind: "linux", image: "alpine:3.20")
///     .AddLink("n1:eth1", "n2:eth1")
///     .Build();
/// </code>
/// </para>
/// <para>
/// Every collection passed to <see cref="AddNode"/> is copied at the time of the call, and <see cref="Build"/>
/// copies the accumulated nodes and links into the returned <see cref="ContainerLabTopology"/>: later changes to a
/// collection the caller passed in, or further calls on this builder, never affect a <see cref="ContainerLabTopology"/>
/// already returned by <see cref="Build"/>.
/// </para>
/// <para>
/// No validation beyond non-empty strings and unique node names happens here. containerlab's own template-injection
/// and variable-expansion handling (see <see cref="ContainerLabTopologyValidator"/>) runs later, when
/// <see cref="ContainerLabTopologyDocumentWriter"/> renders the topology, not while it is being built.
/// </para>
/// </remarks>
public sealed class ContainerLabTopologyBuilder
{
	private readonly string _name;
	private readonly Dictionary<string, ContainerLabNode> _nodes = [];
	private readonly List<ContainerLabLink> _links = [];
	private string? _prefix;
	private ContainerLabMgmtNetwork? _mgmt;

	private ContainerLabTopologyBuilder(string name)
	{
		_name = name;
	}

	/// <summary>Creates a new builder for a topology with the given lab name.</summary>
	/// <param name="name">The lab name. See <see cref="ContainerLabTopology.Name"/>.</param>
	/// <returns>A new builder with no nodes or links yet.</returns>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="name"/> is <see langword="null"/>, empty, or consists only of white space.
	/// </exception>
	public static ContainerLabTopologyBuilder Create(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return new ContainerLabTopologyBuilder(name);
	}

	/// <summary>Sets the container-name prefix of the topology.</summary>
	/// <param name="prefix">The prefix. See <see cref="ContainerLabTopology.Prefix"/>.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="prefix"/> is <see langword="null"/>, empty, or consists only of white space.
	/// </exception>
	public ContainerLabTopologyBuilder WithPrefix(string prefix)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(prefix);

		_prefix = prefix;
		return this;
	}

	/// <summary>Sets the management network settings of the topology.</summary>
	/// <param name="mgmt">The management network settings. See <see cref="ContainerLabTopology.Mgmt"/>.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="mgmt"/> is <see langword="null"/>.</exception>
	public ContainerLabTopologyBuilder WithMgmt(ContainerLabMgmtNetwork mgmt)
	{
		ArgumentNullException.ThrowIfNull(mgmt);

		_mgmt = mgmt;
		return this;
	}

	/// <summary>Adds a node to the topology.</summary>
	/// <param name="name">The node name; becomes its key in <see cref="ContainerLabTopology.Nodes"/>.</param>
	/// <param name="kind">The containerlab node kind. See <see cref="ContainerLabNode.Kind"/>.</param>
	/// <param name="image">The container image. See <see cref="ContainerLabNode.Image"/>.</param>
	/// <param name="ports">The ports to publish. See <see cref="ContainerLabNode.Ports"/>. Copied at the time of this call.</param>
	/// <param name="env">The environment variables to set. See <see cref="ContainerLabNode.Env"/>. Copied at the time of this call.</param>
	/// <param name="labels">The labels to set. See <see cref="ContainerLabNode.Labels"/>. Copied at the time of this call.</param>
	/// <param name="cmd">The command to run. See <see cref="ContainerLabNode.Cmd"/>.</param>
	/// <param name="capAdd">The Linux capabilities to add. See <see cref="ContainerLabNode.CapAdd"/>. Copied at the time of this call.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="name"/> is <see langword="null"/>, empty, or consists only of white space, or
	/// when a node named <paramref name="name"/> has already been added to this topology.
	/// </exception>
	public ContainerLabTopologyBuilder AddNode(
		string name,
		string? kind = null,
		string? image = null,
		IReadOnlyList<string>? ports = null,
		IReadOnlyDictionary<string, string>? env = null,
		IReadOnlyDictionary<string, string>? labels = null,
		string? cmd = null,
		IReadOnlyList<string>? capAdd = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		if (_nodes.ContainsKey(name))
		{
			throw new ArgumentException($"A node named '{name}' has already been added to this topology.", nameof(name));
		}

		_nodes.Add(name, new ContainerLabNode
		{
			Kind = kind,
			Image = image,
			Ports = [.. ports ?? []],
			Env = CopyOrEmpty(env),
			Labels = CopyOrEmpty(labels),
			Cmd = cmd,
			CapAdd = [.. capAdd ?? []],
		});
		return this;
	}

	/// <summary>Adds a link between two node interfaces.</summary>
	/// <param name="endpointA">The first endpoint, in <c>"&lt;node&gt;:&lt;interface&gt;"</c> form.</param>
	/// <param name="endpointB">The second endpoint, in <c>"&lt;node&gt;:&lt;interface&gt;"</c> form.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="endpointA"/> or <paramref name="endpointB"/> is <see langword="null"/>, empty, or
	/// consists only of white space.
	/// </exception>
	public ContainerLabTopologyBuilder AddLink(string endpointA, string endpointB)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(endpointA);
		ArgumentException.ThrowIfNullOrWhiteSpace(endpointB);

		_links.Add(new ContainerLabLink { Endpoints = [endpointA, endpointB] });
		return this;
	}

	/// <summary>Builds the immutable topology from the nodes and links added so far.</summary>
	/// <returns>A new <see cref="ContainerLabTopology"/> that is independent of this builder's later calls.</returns>
	public ContainerLabTopology Build() =>
		new()
		{
			Name = _name,
			Prefix = _prefix,
			Mgmt = _mgmt,
			Nodes = new Dictionary<string, ContainerLabNode>(_nodes),
			Links = [.. _links],
		};

	private static Dictionary<string, string> CopyOrEmpty(IReadOnlyDictionary<string, string>? source) =>
		source is null ? [] : new Dictionary<string, string>(source);
}
