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
/// A quote that stands at the start of a word and is closed on a later line holds one value over several lines, such as a certificate or a message template. This
/// is read on a <c>set</c> line, and on any line of a platform that writes values in quotes. The later lines stand below the first one, marked to be ignored, and
/// neither their indentation nor their braces shape a block. A value whose end cannot be told refuses the text.
/// </para>
/// <para>
/// A line that starts with <c>!</c> or <c>#</c>, and the lines from <c>/*</c> to <c>*/</c>, are comments. A comment keeps its place in the tree and is marked, so
/// that the lines indented below it are still read.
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

	/// <summary>The most lines a text may have, blank lines included.</summary>
	public const int MAX_LINES = 200_000;

	private static readonly string[] _lineBreaks = ["\r\n", "\n", "\r"];

	/// <summary>Parses a text.</summary>
	/// <param name="text">The configuration text.</param>
	/// <param name="deviceType">The device type, which says how banners are written; with <see langword="null"/> or a type that is not known, no banner is looked for.</param>
	/// <returns>The lines at the top, each with the lines below it, in the order of the text.</returns>
	/// <exception cref="InvalidDataException">
	/// Thrown when the text has more than <see cref="MAX_LINES"/> lines, when a line is longer than <see cref="MAX_LINE_LENGTH"/> or stands deeper than
	/// <see cref="MAX_DEPTH"/>, or when a banner, a comment or a quoted value has no certain end. The message names the line by its number.
	/// </exception>
	public static IReadOnlyList<ConfigBlockNode> Parse(string text, string? deviceType = null)
	{
		ArgumentNullException.ThrowIfNull(text);

		string[] lines = text.Split(_lineBreaks, StringSplitOptions.None);
		if (lines.Length > MAX_LINES)
		{
			throw new InvalidDataException("The configuration has more lines than the parser takes.");
		}

		for (int index = 0; index < lines.Length; index++)
		{
			if (lines[index].Length > MAX_LINE_LENGTH)
			{
				throw Refused(index, "is longer than the parser takes");
			}
		}

		(int[] textEnds, Dictionary<int, string> banners, HashSet<int> comments) = TextEnds(lines, ConfigPlatforms.BannerStyleOf(deviceType));
		(HashSet<int> openers, HashSet<int> closers) = Braces(lines, textEnds, banners, comments);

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

			ConfigBlockNode node = Add(index, banners.TryGetValue(index, out string? command) ? command : line, open.Count + 1);
			node.IsComment = comments.Contains(index);
			(open.TryPeek(out (ConfigBlockNode Node, int Indent, bool Brace) parent) ? parent.Node.Children : top).Add(node);
			open.Push((node, indent, openers.Contains(index)));

			// The rest of a banner, of a comment or of a quoted value.
			for (int end = textEnds[index]; index < end;)
			{
				index++;
				if (lines[index].Trim() is { Length: > 0 } value)
				{
					node.Children.Add(Add(index, value, open.Count + 1, isText: true));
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

	// For each line that starts a banner, a comment or a quoted value over several lines, the index of the line that ends it; otherwise the index of the line
	// itself. Also the command of each line that starts a banner, and the lines that start a comment. Each search for an end moves on to that end or refuses the
	// text, so the lines are read once.
	private static (int[] Ends, Dictionary<int, string> Banners, HashSet<int> Comments) TextEnds(string[] lines, ConfigBannerStyle style)
	{
		int[] ends = [.. Enumerable.Range(0, lines.Length)];
		Dictionary<int, string> banners = [];
		HashSet<int> comments = [];
		for (int index = 0; index < lines.Length; index++)
		{
			ReadOnlySpan<char> line = lines[index].AsSpan().Trim();
			if (line is ['!' or '#', ..] || line.StartsWith("/*", StringComparison.Ordinal))
			{
				_ = comments.Add(index);
				if (line is ['/', ..])
				{
					index = ends[index] = CommentEnd(lines, index);
				}
			}
			else if (ConfigBanners.Find(lines, index, style) is { } banner)
			{
				banners[index] = banner.Command;
				index = ends[index] = banner.End;
			}
			else if ((style == ConfigBannerStyle.Quoted || line.StartsWith("set ", StringComparison.Ordinal)) && OpenQuote(lines[index]) is { } quote)
			{
				index = ends[index] = ValueEnd(lines, index, quote);
			}
		}

		return (ends, banners, comments);
	}

	// The line that closes a comment. A device closes a comment at the end of a line; anything after it would be read as part of the comment.
	private static int CommentEnd(string[] lines, int index)
	{
		for (int end = index; end < lines.Length; end++)
		{
			string text = lines[end].Trim();
			int closing = text.IndexOf("*/", end == index ? "/*".Length : 0, StringComparison.Ordinal);
			if (closing >= 0)
			{
				return closing + "*/".Length == text.Length ? end : throw Refused(index, "opens a comment whose end cannot be told");
			}
		}

		throw Refused(index, "opens a comment whose end cannot be told");
	}

	// The quote that a line leaves open. A quote opens a value only at the start of a word, so that an inch mark or an apostrophe opens none.
	private static char? OpenQuote(string line)
	{
		char? open = null;
		for (int index = 0; index < line.Length; index++)
		{
			char character = line[index];
			if (character == '\\')
			{
				index++;
			}
			else if (open is null)
			{
				if (character is '"' or '\'' && (index == 0 || char.IsWhiteSpace(line[index - 1]) || line[index - 1] is '(' or '[' or '='))
				{
					open = character;
				}
			}
			else if (character == open)
			{
				open = null;
			}
		}

		return open;
	}

	// The line that closes a quoted value: the next one with an odd number of the quote. The quote has to end it, but for a semicolon and an annotation, and it
	// must not be a command, because then the closing quote of the value is missing and this one belongs to a later value.
	private static int ValueEnd(string[] lines, int index, char quote)
	{
		for (int end = index + 1; end < lines.Length; end++)
		{
			if (!ConfigBanners.LeavesAQuoteOpen(lines[end], quote))
			{
				continue;
			}

			string closing = lines[end].Trim();
			ReadOnlySpan<char> after = closing.AsSpan(closing.LastIndexOf(quote) + 1).TrimStart("; \t");
			return (after.IsEmpty || after is ['#', '#', ..]) && !closing.StartsWith("set ", StringComparison.Ordinal)
				? end
				: throw Refused(index, "opens a quoted value whose end cannot be told");
		}

		throw Refused(index, "opens a quoted value whose end cannot be told");
	}

	// The lines that open and close a block with a brace. Only braces that pair count, so that a brace in the text cannot take the configuration after it.
	private static (HashSet<int> Openers, HashSet<int> Closers) Braces(string[] lines, int[] textEnds, Dictionary<int, string> banners, HashSet<int> comments)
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
			else if (line.EndsWith('{') && !banners.ContainsKey(index) && !comments.Contains(index))
			{
				unpaired.Push(index);
			}

			index = textEnds[index];
		}

		return (openers, closers);
	}
}
