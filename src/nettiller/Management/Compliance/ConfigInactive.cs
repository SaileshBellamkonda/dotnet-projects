// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// Marks what a device holds in its configuration and does not run, so that a check does not pass on it.
/// </summary>
/// <remarks>
/// <para>
/// Junos writes <c>inactive:</c> before a statement or a block, and in the flat form a <c>deactivate</c> statement that names a path; the <c>set</c> statements of
/// that path and below are not in force. A path with a masked word names statements that cannot be told apart, so those are marked as in doubt. The body of an IOS
/// triggered macro is a script; the body of a named macro is found with the banners.
/// </para>
/// </remarks>
internal static class ConfigInactive
{
	/// <summary>How a macro that is run by a trigger starts.</summary>
	internal const string TRIGGERED_MACRO = "macro auto execute ";

	private const string SET = "set ";

	private const string DEACTIVATE = "deactivate ";

	private enum Coverage
	{
		None,
		Maybe,
		Certain,
	}

	/// <summary>Marks the lines of a tree.</summary>
	/// <param name="nodes">The lines at the top.</param>
	/// <param name="deviceType">The device type, or <see langword="null"/>.</param>
	internal static void Mark(IReadOnlyList<ConfigBlockNode> nodes, string? deviceType)
	{
		if (ConfigPlatforms.BannerStyleOf(deviceType) == ConfigBannerStyle.Delimited)
		{
			foreach (ConfigBlockNode node in All(nodes).Where(static node => node.Text.StartsWith(TRIGGERED_MACRO, StringComparison.Ordinal) && node.Text.EndsWith('{')))
			{
				node.Children.ForEach(static child => child.IsIgnored = true);
			}
		}
		else if (ConfigPlatforms.IsJunos(deviceType))
		{
			MarkJunos(nodes);
		}
	}

	private static void MarkJunos(IReadOnlyList<ConfigBlockNode> nodes)
	{
		PathNode deactivated = new();
		foreach (ConfigBlockNode node in All(nodes))
		{
			if (IsInactive(node.Text))
			{
				node.IsIgnored = true;
			}
			else if (node.Text.StartsWith(DEACTIVATE, StringComparison.Ordinal))
			{
				node.IsIgnored = true;
				deactivated.Add(Words(node.Text[DEACTIVATE.Length..]));
			}
		}

		foreach (ConfigBlockNode node in All(nodes).Where(static node => node.Text.StartsWith(SET, StringComparison.Ordinal)))
		{
			switch (deactivated.Covers(Words(node.Text[SET.Length..]), 0, certain: true))
			{
				case Coverage.Certain:
					node.IsIgnored = true;
					break;
				case Coverage.Maybe:
					node.MayBeInactive = true;
					break;
				default:
					break;
			}
		}
	}

	// "protect:" locks a statement and may stand before or after "inactive:".
	private static bool IsInactive(string text)
	{
		ReadOnlySpan<char> line = text;
		if (line.StartsWith("protect: ", StringComparison.Ordinal))
		{
			line = line["protect: ".Length..];
		}

		return line.StartsWith("inactive:", StringComparison.Ordinal);
	}

	private static string[] Words(string path) => path.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);

	// The parser caps the depth, so the recursion is bounded.
	private static IEnumerable<ConfigBlockNode> All(IReadOnlyList<ConfigBlockNode> nodes)
	{
		foreach (ConfigBlockNode node in nodes)
		{
			yield return node;

			foreach (ConfigBlockNode child in All(node.Children))
			{
				yield return child;
			}
		}
	}

	/// <summary>The deactivated paths, word by word, so that a statement is compared with all of them at once.</summary>
	private sealed class PathNode
	{
		private readonly Dictionary<string, PathNode> _next = new(StringComparer.Ordinal);

		private bool _ends;

		internal void Add(string[] words)
		{
			PathNode node = this;
			foreach (string word in words)
			{
				string key = word.Contains(ConfigRedactor.MASK, StringComparison.Ordinal) ? ConfigRedactor.MASK : word;
				if (!node._next.TryGetValue(key, out PathNode? next))
				{
					next = new PathNode();
					node._next[key] = next;
				}

				node = next;
			}

			node._ends = words.Length > 0 || node._ends;
		}

		/// <summary>Tests whether a path below this place is at the start of a statement.</summary>
		internal Coverage Covers(string[] words, int index, bool certain)
		{
			if (_ends)
			{
				return certain ? Coverage.Certain : Coverage.Maybe;
			}

			if (index == words.Length)
			{
				return Coverage.None;
			}

			// A masked word of the statement may be any word of a path.
			if (words[index].Contains(ConfigRedactor.MASK, StringComparison.Ordinal))
			{
				return _next.Count > 0 ? Coverage.Maybe : Coverage.None;
			}

			Coverage coverage = _next.TryGetValue(words[index], out PathNode? exact) ? exact.Covers(words, index + 1, certain) : Coverage.None;
			if (coverage != Coverage.Certain && _next.TryGetValue(ConfigRedactor.MASK, out PathNode? masked))
			{
				Coverage other = masked.Covers(words, index + 1, certain: false);
				coverage = other > coverage ? other : coverage;
			}

			return coverage;
		}
	}
}
