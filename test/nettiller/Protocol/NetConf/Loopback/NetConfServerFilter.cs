// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>Subtree filtering (RFC 6241 section 6) and XPath filtering (section 8.9) over the elements of a store.</summary>
internal static class NetConfServerFilter
{
	/// <summary>Selects from the children of <paramref name="root"/>; on a filter that the server does not take, the error tag instead.</summary>
	public static (XElement[]? Selected, string? Error) Apply(NetConfLoopbackServer server, XElement filter, XElement root)
	{
		string type = (string?)filter.Attribute("type") ?? "subtree";
		HashSet<XElement> kept = [];
		if (type == "subtree")
		{
			// Mixed content is not supported (section 6.2.5), and it is better to say so than to guess.
			if (filter.DescendantsAndSelf().Any(static element => element.HasElements && element.Nodes().OfType<XText>().Any(static text => text.Value.Trim().Length > 0)))
			{
				return (null, "operation-not-supported");
			}

			if (filter.HasElements)
			{
				_ = Mark(filter, root, kept);
			}
		}
		else if (type == "xpath" && server.Has("xpath:1.0"))
		{
			if (!Select(filter, root, kept))
			{
				return (null, "invalid-value");
			}
		}
		else
		{
			return (null, "operation-not-supported");
		}

		return ([.. root.Elements().Where(kept.Contains).Select(element => Prune(element, kept))], null);
	}

	// One sibling set of the filter against the children of one node of the data (sections 6.2 and 6.3).
	private static bool Mark(XElement filter, XElement data, HashSet<XElement> kept)
	{
		XElement[] matches = [.. filter.Elements().Where(static element => !element.HasElements && element.Value.Trim().Length > 0)];
		XElement[] others = [.. filter.Elements().Except(matches)];

		// Section 6.2.5: every content match node has to hold, or nothing of the sibling set is selected.
		if (matches.Any(match => !data.Elements().Any(child => Matches(match, child) && child.Value.Trim() == match.Value.Trim())))
		{
			return false;
		}

		if (others.Length == 0)
		{
			kept.UnionWith(data.DescendantsAndSelf());
			return true;
		}

		bool selected = false;
		foreach (XElement node in others)
		{
			foreach (XElement child in data.Elements().Where(child => Matches(node, child)))
			{
				if (node.HasElements)
				{
					selected |= Mark(node, child, kept);
				}
				else
				{
					kept.UnionWith(child.DescendantsAndSelf());
					selected = true;
				}
			}
		}

		if (!selected && matches.Length == 0)
		{
			return false;
		}

		foreach (XElement match in matches)
		{
			foreach (XElement child in data.Elements().Where(child => Matches(match, child)))
			{
				kept.UnionWith(child.DescendantsAndSelf());
			}
		}

		_ = kept.Add(data);
		return true;
	}

	// Sections 6.2.1 and 6.2.2: an element of the filter without a namespace of its own, which here is the one of the filter element, matches every namespace; its attributes all have to be there.
	private static bool Matches(XElement filter, XElement data) =>
		filter.Name.LocalName == data.Name.LocalName
		&& (filter.Name.Namespace == XNamespace.None || filter.Name.Namespace == NetConfServerElements.Base || filter.Name.Namespace == data.Name.Namespace)
		&& filter.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration).All(attribute => data.Attribute(attribute.Name)?.Value == attribute.Value);

	// Section 8.9: the prefixes are those in scope at the filter element, and the result has to be a node set.
	private static bool Select(XElement filter, XElement root, HashSet<XElement> kept)
	{
		XmlNamespaceManager namespaces = new(new NameTable());
		foreach (XAttribute declaration in filter.AncestorsAndSelf().Reverse().Attributes().Where(static attribute => attribute.IsNamespaceDeclaration && attribute.Name.LocalName != "xmlns"))
		{
			namespaces.AddNamespace(declaration.Name.LocalName, declaration.Value);
		}

		try
		{
			foreach (XElement top in root.Elements())
			{
				XDocument document = new(new XElement(top));
				if (document.XPathEvaluate((string?)filter.Attribute("select") ?? string.Empty, namespaces) is not IEnumerable<object> found)
				{
					return false;
				}

				Dictionary<XElement, XElement> original = document.Descendants().Zip(top.DescendantsAndSelf()).ToDictionary(static pair => pair.First, static pair => pair.Second);
				foreach (XElement element in found.OfType<XElement>())
				{
					kept.UnionWith(original[element].DescendantsAndSelf());
					kept.UnionWith(original[element].Ancestors());
				}
			}

			return true;
		}
		catch (XPathException)
		{
			return false;
		}
	}

	private static XElement Prune(XElement element, HashSet<XElement> kept) =>
		new(element.Name, element.Attributes(), element.HasElements ? element.Elements().Where(kept.Contains).Select(child => Prune(child, kept)) : element.Nodes());
}
