// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;
using System.Xml;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// The intent text that policy judges: <c>netconf &lt;verb&gt; &lt;datastore&gt; &lt;target&gt;</c>. The target names at most 8 elements by their local names; no prefix, namespace, attribute or value of the request is in it.
/// A target that is not certain is <c>*</c>, everything.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static partial class NetConfIntentText
{
	private const int MAX_NAMES = 8;

	private const int MAX_NAME_LENGTH = 64;

	private const string ALL = "*";

	/// <summary>Makes the text of a read.</summary>
	/// <param name="verb">The verb, lower case.</param>
	/// <param name="datastore">The datastore.</param>
	/// <param name="filter">The filter, which is checked before, or <see langword="null"/>.</param>
	/// <returns>The text.</returns>
	internal static string Read(string verb, NetConfDatastore datastore, NetConfFilter? filter) =>
		$"netconf {verb} {datastore.ElementName()} {Target(filter)}";

	private static string Target(NetConfFilter? filter)
	{
		if (filter?.XPath is { } expression)
		{
			// Only a path of plain child steps from one named element says where it starts; a union, a function, an axis or a way back up may reach anything.
			Match match = Path().Match(expression);
			return match.Success ? Cut(match.Groups["name"].Value) : ALL;
		}

		if (string.IsNullOrEmpty(filter?.Subtree))
		{
			return ALL;
		}

		List<string> names = [];
		using XmlReader reader = NetConfXml.OpenPayload($"<filter>{filter.Subtree}</filter>", int.MaxValue);
		while (reader.Read())
		{
			if (reader.NodeType == XmlNodeType.Element && reader.Depth == 1 && !names.Contains(Cut(reader.LocalName), StringComparer.Ordinal))
			{
				if (names.Count == MAX_NAMES)
				{
					names.Add(ALL);
					break;
				}

				names.Add(Cut(reader.LocalName));
			}
		}

		return names.Count == 0 ? ALL : string.Join(',', names);
	}

	private static string Cut(string name) => name.Length > MAX_NAME_LENGTH ? name[..MAX_NAME_LENGTH] : name;

	// A step is a name with an optional prefix, then predicates; a predicate holds no bracket of its own, and a quoted text may hold anything.
	[GeneratedRegex("""^/(?:[\w.\-]+:)?(?<name>[\w\-][\w.\-]*)(?:\[(?:[^\[\]'"/|.]|'[^']*'|"[^"]*")*\])*(?:/(?:[\w.\-]+:)?[\w\-][\w.\-]*(?:\[(?:[^\[\]'"/|.]|'[^']*'|"[^"]*")*\])*)*\z""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex Path();
}
