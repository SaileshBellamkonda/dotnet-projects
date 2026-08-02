// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Topology;

/// <summary>
/// Renders a <see cref="ContainerLabTopology"/> into the YAML document containerlab reads.
/// </summary>
/// <remarks>
/// <para>
/// A hand-rolled emitter for the fixed, known-in-advance subset of containerlab's topology schema this library
/// uses (scalars, block mappings, and block sequences only; no anchors, no multiline block scalars), deliberately
/// not a general-purpose YAML library: the schema emitted here is fully under this library's control, and avoiding
/// a third-party dependency avoids its own AOT-compatibility risk. The shape produced was proven end-to-end against
/// the real <c>ghcr.io/srl-labs/clab</c> image (<c>containerlab validate</c> and <c>deploy</c> both accepted it).
/// </para>
/// <para>
/// Every value written is quoted as a YAML double-quoted scalar, including map keys such as node names and
/// environment-variable names: this keeps a single quoting rule for the whole document rather than one rule for
/// values deemed "safe" to leave bare and another for values that need quoting, and it is what makes the backslash/
/// quote/control-character escaping in <see cref="Quote(string)"/> sufficient on its own. Before quoting, every
/// value passes through <see cref="ContainerLabTopologyValidator"/>, which rejects Go template syntax and escapes
/// containerlab's own <c>${var}</c> expansion syntax; see that type's remarks for why the two are handled
/// differently.
/// </para>
/// <para>
/// Indentation is two spaces per nesting level, applied consistently from the top-level <c>topology:</c> key down
/// to a node's own fields and their list items, matching the nesting containerlab's topology schema itself defines
/// (<c>topology.nodes.&lt;name&gt;.ports[]</c>, <c>topology.links[].endpoints[]</c>).
/// </para>
/// </remarks>
internal static class ContainerLabTopologyDocumentWriter
{
	/// <summary>Renders a topology into its containerlab YAML document.</summary>
	/// <param name="topology">The topology to render.</param>
	/// <returns>The complete YAML document, ending with a trailing newline.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="topology"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when a <see cref="ContainerLabLink"/> in <paramref name="topology"/> does not have exactly two
	/// <see cref="ContainerLabLink.Endpoints"/>.
	/// </exception>
	/// <exception cref="Exceptions.ContainerLabException">
	/// Thrown, coded <see cref="Exceptions.ContainerLabErrorCodes.INVALID_TOPOLOGY"/>, when a string value in
	/// <paramref name="topology"/> contains a literal <c>{{</c> or <c>}}</c>; see
	/// <see cref="ContainerLabTopologyValidator"/>.
	/// </exception>
	internal static string Write(ContainerLabTopology topology)
	{
		ArgumentNullException.ThrowIfNull(topology);

		StringBuilder document = new();
		AppendScalarField(document, 0, "name", topology.Name, "name");

		if (topology.Prefix is not null)
		{
			AppendScalarField(document, 0, "prefix", topology.Prefix, "prefix");
		}

		AppendMgmt(document, topology.Mgmt);

		document.Append("topology:\n");
		AppendNodes(document, topology.Nodes);
		AppendLinks(document, topology.Links);

		return document.ToString();
	}

	private static void AppendMgmt(StringBuilder document, ContainerLabMgmtNetwork? mgmt)
	{
		if (mgmt is null || (mgmt.Network is null && mgmt.Ipv4Subnet is null && mgmt.Ipv6Subnet is null))
		{
			return;
		}

		document.Append("mgmt:\n");

		if (mgmt.Network is not null)
		{
			AppendScalarField(document, 1, "network", mgmt.Network, "mgmt.network");
		}

		if (mgmt.Ipv4Subnet is not null)
		{
			AppendScalarField(document, 1, "ipv4-subnet", mgmt.Ipv4Subnet, "mgmt.ipv4-subnet");
		}

		if (mgmt.Ipv6Subnet is not null)
		{
			AppendScalarField(document, 1, "ipv6-subnet", mgmt.Ipv6Subnet, "mgmt.ipv6-subnet");
		}
	}

	private static void AppendNodes(StringBuilder document, IReadOnlyDictionary<string, ContainerLabNode> nodes)
	{
		if (nodes.Count == 0)
		{
			document.Append(Indent(1)).Append("nodes: {}\n");
			return;
		}

		document.Append(Indent(1)).Append("nodes:\n");
		foreach (KeyValuePair<string, ContainerLabNode> entry in nodes)
		{
			string name = ContainerLabTopologyValidator.ValidateAndEscape(entry.Key, "node name");
			document.Append(Indent(2)).Append(Quote(name)).Append(":\n");
			AppendNodeBody(document, entry.Value);
		}
	}

	private static void AppendNodeBody(StringBuilder document, ContainerLabNode node)
	{
		if (node.Kind is not null)
		{
			AppendScalarField(document, 3, "kind", node.Kind, "kind");
		}

		if (node.Image is not null)
		{
			AppendScalarField(document, 3, "image", node.Image, "image");
		}

		if (node.Ports.Count > 0)
		{
			document.Append(Indent(3)).Append("ports:\n");
			foreach (string port in node.Ports)
			{
				string escaped = ContainerLabTopologyValidator.ValidateAndEscape(port, "ports");
				document.Append(Indent(4)).Append("- ").Append(Quote(escaped)).Append('\n');
			}
		}

		AppendStringMap(document, "env", node.Env);
		AppendStringMap(document, "labels", node.Labels);

		if (node.Cmd is not null)
		{
			AppendScalarField(document, 3, "cmd", node.Cmd, "cmd");
		}

		if (node.CapAdd.Count > 0)
		{
			document.Append(Indent(3)).Append("cap-add:\n");
			foreach (string capability in node.CapAdd)
			{
				string escaped = ContainerLabTopologyValidator.ValidateAndEscape(capability, "cap-add");
				document.Append(Indent(4)).Append("- ").Append(Quote(escaped)).Append('\n');
			}
		}
	}

	private static void AppendStringMap(StringBuilder document, string key, IReadOnlyDictionary<string, string> map)
	{
		if (map.Count == 0)
		{
			return;
		}

		document.Append(Indent(3)).Append(key).Append(":\n");
		foreach (KeyValuePair<string, string> entry in map)
		{
			string entryKey = ContainerLabTopologyValidator.ValidateAndEscape(entry.Key, key);
			string entryValue = ContainerLabTopologyValidator.ValidateAndEscape(entry.Value, key);
			document.Append(Indent(4)).Append(Quote(entryKey)).Append(": ").Append(Quote(entryValue)).Append('\n');
		}
	}

	private static void AppendLinks(StringBuilder document, IReadOnlyList<ContainerLabLink> links)
	{
		if (links.Count == 0)
		{
			document.Append(Indent(1)).Append("links: []\n");
			return;
		}

		document.Append(Indent(1)).Append("links:\n");
		foreach (ContainerLabLink link in links)
		{
			if (link.Endpoints.Count != 2)
			{
				throw new ArgumentException($"A link must have exactly two endpoints; found {link.Endpoints.Count}.", nameof(links));
			}

			string first = Quote(ContainerLabTopologyValidator.ValidateAndEscape(link.Endpoints[0], "link endpoint"));
			string second = Quote(ContainerLabTopologyValidator.ValidateAndEscape(link.Endpoints[1], "link endpoint"));
			document.Append(Indent(2)).Append("- endpoints: [").Append(first).Append(", ").Append(second).Append("]\n");
		}
	}

	private static void AppendScalarField(StringBuilder document, int level, string key, string value, string fieldName)
	{
		string escaped = ContainerLabTopologyValidator.ValidateAndEscape(value, fieldName);
		document.Append(Indent(level)).Append(key).Append(": ").Append(Quote(escaped)).Append('\n');
	}

	private static string Indent(int level) => new(' ', level * 2);

	private static string Quote(string value)
	{
		StringBuilder quoted = new(value.Length + 2);
		quoted.Append('"');
		foreach (char character in value)
		{
			switch (character)
			{
				case '\\':
					quoted.Append("\\\\");
					break;
				case '"':
					quoted.Append("\\\"");
					break;
				case '\n':
					quoted.Append("\\n");
					break;
				case '\r':
					quoted.Append("\\r");
					break;
				case '\t':
					quoted.Append("\\t");
					break;
				default:
					if (character < ' ')
					{
						quoted.Append("\\x").Append(((int)character).ToString("X2", CultureInfo.InvariantCulture));
					}
					else
					{
						quoted.Append(character);
					}

					break;
			}
		}

		quoted.Append('"');
		return quoted.ToString();
	}
}
