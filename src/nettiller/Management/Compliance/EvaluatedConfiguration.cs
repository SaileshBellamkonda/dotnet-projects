// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>A masked part of a line.</summary>
/// <param name="Start">The first character of the mask.</param>
/// <param name="End">The character after the mask.</param>
internal readonly record struct ConfigMask(int Start, int End);

/// <summary>One line of a configuration as the checks see it.</summary>
/// <param name="number">The number of the line in the text, from 1.</param>
/// <param name="text">The line without its indentation and trailing white space.</param>
/// <param name="masks">The masked parts of <paramref name="text"/>, in order.</param>
internal sealed class EvaluatedLine(int number, string text, IReadOnlyList<ConfigMask> masks)
{
	/// <summary>Gets the number of the line in the text, from 1.</summary>
	public int Number { get; } = number;

	/// <summary>Gets the line without its indentation and trailing white space.</summary>
	public string Text { get; } = text;

	/// <summary>Gets the masked parts of the line, in order.</summary>
	public IReadOnlyList<ConfigMask> Masks { get; } = masks;

	/// <summary>Gets the index after the last line of the block that this line opens.</summary>
	public int BlockEnd { get; set; }

	/// <summary>Gets whether the line is the masked body of a private key, which no check reads.</summary>
	public bool IsKeyBody { get; set; }

	/// <summary>Gets whether the line may be deactivated.</summary>
	public bool MayBeInactive { get; init; }

	/// <summary>Gets whether the line is a mask and nothing else.</summary>
	public bool IsMaskOnly => Masks.Count == 1 && Masks[0].Start == 0 && Masks[0].End == Text.AsSpan().TrimEnd(';').TrimEnd().Length;
}

/// <summary>
/// The lines of one configuration in the order of the text, each followed by the lines of its block, without the comments and the lines that are no configuration.
/// </summary>
internal sealed class EvaluatedConfiguration
{
	// A shorter run of asterisks can be a value; redaction leaves a run of this length, which a device printed as its own mask.
	private const int MIN_DEVICE_MASK_LENGTH = 8;

	private readonly string[] _text;

	private EvaluatedConfiguration(string[] text, List<EvaluatedLine> lines)
	{
		_text = text;
		Lines = lines;
	}

	/// <summary>Gets the lines.</summary>
	public IReadOnlyList<EvaluatedLine> Lines { get; }

	/// <summary>Reads a configuration.</summary>
	/// <param name="text">The text of an archive entry. It is redacted again before it is read, so that no line that is shown holds a secret; redacting redacted text changes nothing.</param>
	/// <param name="deviceType">The device type.</param>
	/// <returns>The configuration, or <see langword="null"/> when nothing of it can be judged: the parser refuses it, or it has no line that says anything.</returns>
	internal static EvaluatedConfiguration? Read(string text, string deviceType)
	{
		// The redactor ends a line at a line feed only, and would read a text with other line ends as one line.
		text = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
		if (text.AsSpan().Count('\n') >= ConfigBlockParser.MAX_LINES)
		{
			return null;
		}

		string[] given = text.Split('\n');
		text = ConfigRedactor.Redact(text);
		IReadOnlyList<ConfigBlockNode> nodes;
		try
		{
			nodes = ConfigBlockParser.Parse(text, deviceType);
		}
		catch (InvalidDataException)
		{
			return null;
		}

		List<EvaluatedLine> lines = [];
		Flatten(nodes, lines);
		MarkKeyBodies(lines, given);

		// Closing braces and masks say nothing about the device.
		return lines.Exists(static line => !line.IsKeyBody && !line.IsMaskOnly && line.Text is not ['}', ..])
			? new EvaluatedConfiguration(text.Split('\n'), lines)
			: null;
	}

	/// <summary>Gets a line as the text holds it, with its indentation.</summary>
	/// <param name="line">The line.</param>
	/// <returns>The line without trailing white space.</returns>
	internal string AsWritten(EvaluatedLine line) => _text[line.Number - 1].TrimEnd();

	private static void Flatten(IReadOnlyList<ConfigBlockNode> nodes, List<EvaluatedLine> lines)
	{
		// The parser caps the depth, so the recursion is bounded.
		foreach (ConfigBlockNode node in nodes)
		{
			if (node.IsIgnored)
			{
				continue;
			}

			// A comment is no line to check; what is indented below it is.
			if (node.IsComment)
			{
				Flatten(node.Children, lines);
				continue;
			}

			EvaluatedLine line = new(node.LineNumber, node.Text, MasksOf(node.Text)) { MayBeInactive = node.MayBeInactive };
			lines.Add(line);
			Flatten(node.Children, lines);
			line.BlockEnd = lines.Count;
		}
	}

	private static List<ConfigMask> MasksOf(string text)
	{
		List<ConfigMask> masks = [];
		for (int index = 0; index < text.Length; index++)
		{
			if (text[index] == '<' && text.AsSpan(index).StartsWith(ConfigRedactor.MASK, StringComparison.Ordinal))
			{
				masks.Add(new ConfigMask(index, index + ConfigRedactor.MASK.Length));
				index += ConfigRedactor.MASK.Length - 1;
			}
			else if (text[index] == '*')
			{
				int end = index;
				while (end < text.Length && text[end] == '*')
				{
					end++;
				}

				if (end - index >= MIN_DEVICE_MASK_LENGTH && (index == 0 || text[index - 1] is ' ' or '\t' or '"' or '\'') && (end == text.Length || text[end] is ' ' or '\t' or '"' or '\'' or ';'))
				{
					masks.Add(new ConfigMask(index, end));
				}

				index = end - 1;
			}
		}

		return masks;
	}

	// The body of a complete private key block is masked by design, so it is not a configuration line that could hold anything else. A block is complete when
	// every line between its two markers is a mask and was one in the text as it was given: a line that only the second redaction took may be anything. A marker
	// inside a banner is not seen here.
	private static void MarkKeyBodies(List<EvaluatedLine> lines, string[] given)
	{
		int begin = -1;
		for (int index = 0; index < lines.Count; index++)
		{
			string text = lines[index].Text;
			int marker = text.IndexOf("-----BEGIN ", StringComparison.Ordinal);
			if (marker >= 0)
			{
				begin = text.AsSpan(marker).Contains("PRIVATE KEY", StringComparison.Ordinal) && !text.AsSpan(marker).Contains("-----END ", StringComparison.Ordinal) ? index : -1;
			}
			else if (begin >= 0 && text.Contains("-----END ", StringComparison.Ordinal))
			{
				bool complete = true;
				for (int body = begin + 1; body < index; body++)
				{
					string before = given[lines[body].Number - 1].Trim();
					complete &= lines[body].IsMaskOnly && new EvaluatedLine(lines[body].Number, before, MasksOf(before)).IsMaskOnly;
				}

				for (int body = begin + 1; complete && body < index; body++)
				{
					lines[body].IsKeyBody = true;
				}

				begin = -1;
			}
		}
	}
}
