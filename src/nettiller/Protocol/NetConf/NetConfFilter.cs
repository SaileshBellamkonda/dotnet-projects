// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Which part of the data a read returns: a subtree filter or an XPath filter. A request names one of the two.
/// </summary>
/// <remarks>Specification: RFC 6241 sections 6 and 8.9.</remarks>
/// <example>
/// <code>
/// NetConfFilter filter = new()
/// {
///     XPath = "/if:interfaces/if:interface",
///     Namespaces = new Dictionary&lt;string, string&gt; { ["if"] = "urn:ietf:params:xml:ns:yang:ietf-interfaces" },
/// };
/// </code>
/// </example>
public sealed record NetConfFilter
{
	/// <summary>Gets the XML of a subtree filter: the elements that go inside the <c>filter</c> element.</summary>
	/// <value><see langword="null"/> (the default) for an XPath filter.</value>
	public string? Subtree { get; init; }

	/// <summary>Gets the expression of an XPath filter, which a device with the <c>:xpath</c> capability takes.</summary>
	/// <value><see langword="null"/> (the default) for a subtree filter.</value>
	public string? XPath { get; init; }

	/// <summary>Gets the namespaces of the prefixes that <see cref="XPath"/> uses.</summary>
	/// <value>Namespace names by prefix; empty by default.</value>
	public IReadOnlyDictionary<string, string> Namespaces { get; init; } = ReadOnlyDictionary<string, string>.Empty;

	/// <inheritdoc/>
	public override string ToString() => $"NetConfFilter {{ XPath = {XPath is not null}, Namespaces = {Namespaces.Count} }}";
}
