// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// Turns a configuration text into a tree of lines and blocks.
/// </summary>
/// <remarks>
/// <para>
/// A block is made by indentation: a line stands below the nearest line before it that has less. It is also made by braces: the lines between a line that ends with
/// <c>{</c> and the <c>}</c> that pairs with it stand below that line, whatever their indentation. The closing line is not part of the tree, and a brace without a
/// partner is text. Words such as <c>end</c> and <c>next</c> are lines like any other, and flat <c>set</c> formats give every line at the top.
/// </para>
/// <para>
/// A <c>set</c> line with a quote that a later line closes holds one value over several lines, such as a certificate or a message template. Those lines stand below it,
/// and neither their indentation nor their braces shape a block.
/// </para>
/// <para>
/// The text of a banner is no configuration (see <see cref="ConfigBanners"/>): its lines stand below the command of the banner, marked to be ignored, and the
/// command ends where the text begins. What a device does not run is marked as well (see <see cref="ConfigInactive"/>).
/// </para>
/// <para>
/// Blank lines are left out. A text past one of the caps is refused rather than cut, because a check of a part of a configuration could pass falsely.
/// </para>
/// </remarks>
internal static class ConfigBlockParser
{
	/// <summary>The deepest a line may stand; a line at the top is at depth 1.</summary>
	public const int MAX_DEPTH = 64;

	/// <summary>The longest a line may be, indentation included.</summary>
	public const int MAX_LINE_LENGTH = 8192;

	private static readonly string[] _lineBreaks = ["\r\n", "\n", "\r"];

	/// <summary>Parses a text.</summary>
	/// <param name="text">The configuration text.</param>
	/// <param name="deviceType">The device type, which says how banners are written; with <see langword="null"/> or a type that is not known, no banner is looked for.</param>
	/// <returns>The lines at the top, each with the lines below it, in the order of the text.</returns>
	/// <exception cref="InvalidDataException">
	/// Thrown when a line is longer than <see cref="MAX_LINE_LENGTH"/> or stands deeper than <see cref="MAX_DEPTH"/>, or when a banner has no certain end. The message
	/// names the line by its number.
	/// </exception>
	public static IReadOnlyList<ConfigBlockNode> Parse(string text, string? deviceType = null)
	{
		ArgumentNullException.ThrowIfNull(text);

		string[] lines = text.Split(_lineBreaks, StringSplitOptions.None);
		for (int index = 0; index < lines.Length; index++)
		{
			if (lines[index].Length > MAX_LINE_LENGTH)
			{
				throw Refused(index, "is longer than the parser takes");
			}
		}

		(int[] textEnds, Dictionary<int, string> banners) = TextEnds(lines, ConfigPlatforms.BannerStyleOf(deviceType));
		(HashSet<int> openers, HashSet<int> closers) = Braces(lines, textEnds, banners);

		List<ConfigBlockNode> top = [];
		Stack<(ConfigBlockNode Node, int Indent, bool Brace)> open = new();
		for (int index = 0; index < lines.Length; index++)
		{
			string line = lines[index].Trim();
			if (line.Length == 0)
			{
				continue;
			}

			if (closers.Contains(index))
			{
				// Ends the block of its brace and every block that indentation opened inside it.
				while (!open.Pop().Brace)
				{
				}

				continue;
			}

			// A brace block holds its lines whatever their indentation, so the search for the parent stops there.
			int indent = lines[index].Length - lines[index].TrimStart().Length;
			while (open.TryPeek(out (ConfigBlockNode Node, int Indent, bool Brace) above) && !above.Brace && above.Indent >= indent)
			{
				_ = open.Pop();
			}

			// The body of a triggered macro ends at its brace; without one there is no telling where it ends.
			if (!openers.Contains(index) && line.StartsWith(ConfigInactive.TRIGGERED_MACRO, StringComparison.Ordinal) && line.EndsWith('{')
				&& ConfigPlatforms.BannerStyleOf(deviceType) == ConfigBannerStyle.Delimited)
			{
				throw Refused(index, "opens a macro that nothing closes");
			}

			bool isBanner = banners.TryGetValue(index, out string? command);
			ConfigBlockNode node = Add(index, command ?? line, open.Count + 1);
			(open.TryPeek(out (ConfigBlockNode Node, int Indent, bool Brace) parent) ? parent.Node.Children : top).Add(node);
			open.Push((node, indent, openers.Contains(index)));

			for (int end = textEnds[index]; index < end;)
			{
				index++;
				if (lines[index].Trim() is { Length: > 0 } value)
				{
					node.Children.Add(Add(index, value, open.Count + 1, isBanner));
				}
			}
		}

		ConfigInactive.Mark(top, deviceType);
		return top;
	}

	private static ConfigBlockNode Add(int index, string line, int depth, bool isText = false) =>
		depth > MAX_DEPTH ? throw Refused(index, "stands in more blocks than the parser takes") : new ConfigBlockNode(index + 1, line, isText);

	private static InvalidDataException Refused(int index, string reason) =>
		new(string.Create(CultureInfo.InvariantCulture, $"Line {index + 1} of the configuration {reason}."));

	// For each line that starts a banner or a quoted value over several lines, the index of the line that ends it; otherwise the index of the line itself. Also the
	// command of each line that starts a banner.
	private static (int[] Ends, Dictionary<int, string> Banners) TextEnds(string[] lines, ConfigBannerStyle style)
	{
		int[] ends = [.. Enumerable.Range(0, lines.Length)];
		Dictionary<int, string> banners = [];
		for (int index = 0; index < lines.Length; index++)
		{
			if (ConfigBanners.Find(lines, index, style) is { } banner)
			{
				banners[index] = banner.Command;
				ends[index] = banner.End;
				index = banner.End;
				continue;
			}

			if (!lines[index].AsSpan().TrimStart().StartsWith("set ", StringComparison.Ordinal) || !ConfigBanners.LeavesAQuoteOpen(lines[index], '"'))
			{
				continue;
			}

			// Without a closing line no later line holds a single quote either, so this search runs to the end once at most.
			for (int end = index + 1; end < lines.Length; end++)
			{
				if (ConfigBanners.LeavesAQuoteOpen(lines[end], '"'))
				{
					ends[index] = end;
					index = end;
					break;
				}
			}
		}

		return (ends, banners);
	}

	// The lines that open and close a block with a brace. Only braces that pair count, so that a brace in the text cannot take the configuration after it.
	private static (HashSet<int> Openers, HashSet<int> Closers) Braces(string[] lines, int[] textEnds, Dictionary<int, string> banners)
	{
		HashSet<int> openers = [];
		HashSet<int> closers = [];
		Stack<int> unpaired = new();
		for (int index = 0; index < lines.Length; index++)
		{
			ReadOnlySpan<char> line = lines[index].AsSpan().Trim();
			if (line is "}" or "};")
			{
				if (unpaired.TryPop(out int opener))
				{
					_ = openers.Add(opener);
					_ = closers.Add(index);
				}
			}
			else if (line.EndsWith('{') && !banners.ContainsKey(index))
			{
				unpaired.Push(index);
			}

			index = textEnds[index];
		}

		return (openers, closers);
	}
}
