// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow.Steps;

/// <summary>
/// The XML that a step reads: the fragments of a request, checked before the device is contacted, and the data of a reply that says whether a change is already there.
/// </summary>
internal static class NetConfStepData
{
	private static readonly XNamespace _base = "urn:ietf:params:xml:ns:netconf:base:1.0";

	private static readonly XName _operation = _base + "operation";

	/// <summary>Parses a text of elements, such as a subtree filter or the content of a <c>config</c> element.</summary>
	/// <param name="xml">The text.</param>
	/// <param name="maxLength">The largest number of characters that are accepted.</param>
	/// <returns>The elements, or <see langword="null"/> when the text is not one or more well-formed elements within the limit, without a document type or other text.</returns>
	internal static IReadOnlyList<XElement>? Parse(string? xml, int maxLength)
	{
		if (xml is null || xml.Length > maxLength)
		{
			return null;
		}

		try
		{
			// The wrapper has one root, so a text that closes it early is not well-formed.
			using StringReader text = new($"<w>{xml}</w>");
			using XmlReader reader = XmlReader.Create(text, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
			XElement wrapper = XElement.Load(reader);
			return !wrapper.HasElements || wrapper.Nodes().OfType<XText>().Any(static node => !string.IsNullOrWhiteSpace(node.Value)) ? null : [.. wrapper.Elements()];
		}
		catch (XmlException)
		{
			return null;
		}
	}

	/// <summary>Gets the elements of a configuration, without the <c>config</c> element that may wrap them.</summary>
	/// <param name="elements">The parsed elements.</param>
	/// <returns>The top-level elements of the data.</returns>
	internal static IReadOnlyList<XElement> Unwrap(IReadOnlyList<XElement> elements) =>
		elements is [{ Name.LocalName: "config" } only] && (only.Name.Namespace == XNamespace.None || only.Name.Namespace == _base) ? [.. only.Elements()] : elements;

	/// <summary>Determines whether an element of the configuration carries <c>operation="create"</c>.</summary>
	/// <param name="elements">The top-level elements.</param>
	/// <returns><see langword="true"/> when one does.</returns>
	internal static bool Creates(IReadOnlyList<XElement> elements) => Operations(elements).Any(static value => value == "create");

	/// <summary>Determines whether a read of the data can prove that the configuration is applied: it cannot when something is deleted, removed or replaced.</summary>
	/// <param name="elements">The top-level elements.</param>
	/// <returns><see langword="true"/> when a comparison can prove it.</returns>
	internal static bool CanBeProven(IReadOnlyList<XElement> elements) =>
		Operations(elements).All(static value => value is "create" or "merge") && elements.All(static element => element.Name.Namespace != XNamespace.None);

	/// <summary>Builds the subtree filter that selects the top-level elements of the configuration.</summary>
	/// <param name="elements">The top-level elements.</param>
	/// <returns>The content of the filter.</returns>
	internal static string FilterOf(IReadOnlyList<XElement> elements) =>
		string.Concat(elements.Select(static element => element.Name).Distinct().Select(static name => new XElement(name).ToString(SaveOptions.DisableFormatting)));

	/// <summary>Determines whether the data of a reply holds the configuration.</summary>
	/// <param name="reply">The <c>data</c> element of a reply, or <see langword="null"/>.</param>
	/// <param name="elements">The top-level elements of the configuration.</param>
	/// <returns><see langword="true"/> when every element is there: a created one equal to what the device holds, another one contained in it.</returns>
	internal static bool Holds(string? reply, IReadOnlyList<XElement> elements)
	{
		if (reply is null)
		{
			return false;
		}

		XElement data = XElement.Parse(reply);
		return elements.All(wanted => data.Elements(wanted.Name).Any(held => Matches(held, wanted)));
	}

	private static IEnumerable<string> Operations(IReadOnlyList<XElement> elements) =>
		elements.SelectMany(static element => element.DescendantsAndSelf()).Select(static element => element.Attribute(_operation)?.Value).OfType<string>();

	private static bool Matches(XElement held, XElement wanted)
	{
		if (wanted.Attribute(_operation)?.Value == "create")
		{
			return XNode.DeepEquals(Canonical(held), Canonical(wanted));
		}

		return wanted.HasElements
			? wanted.Elements().All(child => held.Elements(child.Name).Any(found => Matches(found, child)))
			: !held.HasElements && held.Value == wanted.Value;
	}

	// The names and the values, with the children in one order and without attributes, so that two ways of writing the same data compare equal.
	private static XElement Canonical(XElement element) => element.HasElements
		? new XElement(element.Name, element.Elements().Select(Canonical).OrderBy(static child => child.ToString(SaveOptions.DisableFormatting), StringComparer.Ordinal))
		: new XElement(element.Name, element.Value);
}
