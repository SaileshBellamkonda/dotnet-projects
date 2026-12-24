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
	/// <returns>The lines at the top, each with the lines below it, in the order of the text.</returns>
	/// <exception cref="InvalidDataException">
	/// Thrown when a line is longer than <see cref="MAX_LINE_LENGTH"/> or stands deeper than <see cref="MAX_DEPTH"/>. The message names the line by its number.
	/// </exception>
	public static IReadOnlyList<ConfigBlockNode> Parse(string text)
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

		int[] quoteEnds = QuoteEnds(lines);
		(HashSet<int> openers, HashSet<int> closers) = Braces(lines, quoteEnds);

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

			ConfigBlockNode node = Add(index, line, open.Count + 1);
			(open.TryPeek(out (ConfigBlockNode Node, int Indent, bool Brace) parent) ? parent.Node.Children : top).Add(node);
			open.Push((node, indent, openers.Contains(index)));

			for (int end = quoteEnds[index]; index < end;)
			{
				index++;
				if (lines[index].Trim() is { Length: > 0 } value)
				{
					node.Children.Add(Add(index, value, open.Count + 1));
				}
			}
		}

		return top;
	}

	private static ConfigBlockNode Add(int index, string line, int depth) =>
		depth > MAX_DEPTH ? throw Refused(index, "stands in more blocks than the parser takes") : new ConfigBlockNode(index + 1, line);

	private static InvalidDataException Refused(int index, string reason) =>
		new(string.Create(CultureInfo.InvariantCulture, $"Line {index + 1} of the configuration {reason}."));

	// For each line that starts a quoted value over several lines, the index of the line that closes it; otherwise the index of the line itself.
	private static int[] QuoteEnds(string[] lines)
	{
		int[] ends = [.. Enumerable.Range(0, lines.Length)];
		for (int index = 0; index < lines.Length; index++)
		{
			if (!lines[index].AsSpan().TrimStart().StartsWith("set ", StringComparison.Ordinal) || !LeavesAQuoteOpen(lines[index]))
			{
				continue;
			}

			// Without a closing line no later line holds a single quote either, so this search runs to the end once at most.
			for (int end = index + 1; end < lines.Length; end++)
			{
				if (LeavesAQuoteOpen(lines[end]))
				{
					ends[index] = end;
					index = end;
					break;
				}
			}
		}

		return ends;
	}

	// An odd number of quotes that no backslash escapes.
	private static bool LeavesAQuoteOpen(string line)
	{
		bool open = false;
		for (int index = 0; index < line.Length; index++)
		{
			if (line[index] == '\\')
			{
				index++;
			}
			else if (line[index] == '"')
			{
				open = !open;
			}
		}

		return open;
	}

	// The lines that open and close a block with a brace. Only braces that pair count, so that a brace in a banner cannot take the configuration after it.
	private static (HashSet<int> Openers, HashSet<int> Closers) Braces(string[] lines, int[] quoteEnds)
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
			else if (line.EndsWith('{'))
			{
				unpaired.Push(index);
			}

			index = quoteEnds[index];
		}

		return (openers, closers);
	}
}
