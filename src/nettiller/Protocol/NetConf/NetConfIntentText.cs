// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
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

	/// <summary>Makes the text of an edit: the datastore and at most 8 names of its top elements.</summary>
	internal static string Edit(NetConfDatastore datastore, IReadOnlyList<string> names)
	{
		IEnumerable<string> shown = names.Take(MAX_NAMES).Select(Cut);
		return $"netconf edit-config {datastore.ElementName()} {string.Join(',', names.Count > MAX_NAMES ? shown.Append(ALL) : shown)}";
	}

	/// <summary>Makes the text of a commit: a confirmed one says its timeout, never its token.</summary>
	internal static string Commit(TimeSpan? confirmTimeout) =>
		confirmTimeout is { } timeout ? string.Create(CultureInfo.InvariantCulture, $"netconf commit confirmed timeout={(long)timeout.TotalSeconds}") : "netconf commit";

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
