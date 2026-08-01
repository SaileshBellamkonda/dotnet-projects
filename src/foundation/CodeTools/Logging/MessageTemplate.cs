// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// One <c>{Name,alignment:format}</c> placeholder of a message template.
/// </summary>
/// <param name="Prefix">The structured-logging prefix, <c>@</c> or <c>$</c>, or an empty string.</param>
/// <param name="Name">The placeholder name without its prefix.</param>
/// <param name="Alignment">The alignment, or <see langword="null"/> when there is none.</param>
/// <param name="Format">The format string, or <see langword="null"/> when there is none.</param>
internal sealed record TemplateHole(string Prefix, string Name, int? Alignment, string? Format);

/// <summary>
/// A run of text or a placeholder; exactly one of the two members is set.
/// </summary>
/// <param name="Literal">The text, with brace escapes already resolved.</param>
/// <param name="Hole">The placeholder.</param>
internal sealed record TemplateSegment(string? Literal, TemplateHole? Hole);

/// <summary>
/// A parsed message template: text with <c>{Name[,alignment][:format]}</c> placeholders and <c>{{</c> / <c>}}</c> escapes.
/// </summary>
internal sealed record MessageTemplate(EquatableArray<TemplateSegment> Segments)
{
	// Worked out on first use and then kept: the planner and the emitter ask for them inside loops, and a template never changes. Two
	// templates are equal when their segments are, whether or not either has worked these out yet.
	private TemplateHole[]? _holes;
	private int _literalLength = -1;

	/// <summary>
	/// Gets the placeholders in the order they appear, repeats included.
	/// </summary>
	public IReadOnlyList<TemplateHole> Holes => _holes ??= [.. Segments.Where(segment => segment.Hole is not null).Select(segment => segment.Hole!)];

	/// <summary>
	/// Gets the total length of the text segments, used to size the interpolated-string handler.
	/// </summary>
	public int LiteralLength
	{
		get
		{
			if (_literalLength < 0)
			{
				_literalLength = Segments.Sum(segment => segment.Literal?.Length ?? 0);
			}

			return _literalLength;
		}
	}

	/// <summary>
	/// Gets the number of placeholders, repeats included.
	/// </summary>
	public int HoleCount => Holes.Count;

	/// <inheritdoc />
	public bool Equals(MessageTemplate? other) => other is not null && Segments.Equals(other.Segments);

	/// <inheritdoc />
	public override int GetHashCode() => Segments.GetHashCode();

	/// <summary>
	/// Parses a template.
	/// </summary>
	/// <param name="text">The template text.</param>
	/// <param name="template">The parsed template when parsing succeeds.</param>
	/// <param name="error">What is wrong with <paramref name="text"/> when parsing fails.</param>
	/// <returns><see langword="true"/> when the template is well-formed.</returns>
	public static bool TryParse(string text, out MessageTemplate template, out string error)
	{
		List<TemplateSegment> segments = [];
		StringBuilder literal = new();
		int i = 0;

		while (i < text.Length)
		{
			char current = text[i];

			if (current == '{')
			{
				if (i + 1 < text.Length && text[i + 1] == '{')
				{
					literal.Append('{');
					i += 2;
					continue;
				}

				int close = FindClosingBrace(text, i + 1);

				if (close < 0)
				{
					return Fail($"the '{{' at position {i} is never closed", out template, out error);
				}

				if (!TryParseHole(text.Substring(i + 1, close - i - 1), out TemplateHole? hole, out string holeError))
				{
					return Fail(holeError, out template, out error);
				}

				if (literal.Length > 0)
				{
					segments.Add(new TemplateSegment(literal.ToString(), null));
					literal.Clear();
				}

				segments.Add(new TemplateSegment(null, hole));
				i = close + 1;
			}
			else if (current == '}')
			{
				if (i + 1 < text.Length && text[i + 1] == '}')
				{
					literal.Append('}');
					i += 2;
					continue;
				}

				return Fail($"the '}}' at position {i} has no matching '{{'", out template, out error);
			}
			else
			{
				literal.Append(current);
				i++;
			}
		}

		if (literal.Length > 0)
		{
			segments.Add(new TemplateSegment(literal.ToString(), null));
		}

		template = new MessageTemplate(new EquatableArray<TemplateSegment>(segments));
		error = string.Empty;

		return true;
	}

	/// <summary>
	/// Renders the template back to text, naming every placeholder with the spelling <paramref name="canonicalName"/> gives it.
	/// </summary>
	/// <param name="canonicalName">Maps a placeholder name to the spelling to write.</param>
	/// <returns>The template text, with braces escaped again.</returns>
	/// <remarks>
	/// This is the text stored as the <c>{OriginalFormat}</c> property. Serilog matches placeholders to property names
	/// case-sensitively, so a translation that spells <c>{devicetype}</c> must still name the property <c>DeviceType</c>.
	/// </remarks>
	public string ToOriginalFormat(Func<string, string> canonicalName)
	{
		StringBuilder builder = new();

		foreach (TemplateSegment segment in Segments)
		{
			if (segment.Literal is not null)
			{
				builder.Append(segment.Literal.Replace("{", "{{").Replace("}", "}}"));
				continue;
			}

			TemplateHole hole = segment.Hole!;

			builder.Append('{').Append(hole.Prefix).Append(canonicalName(hole.Name));

			if (hole.Alignment is int alignment)
			{
				builder.Append(',').Append(alignment.ToString(CultureInfo.InvariantCulture));
			}

			if (hole.Format is not null)
			{
				builder.Append(':').Append(hole.Format);
			}

			builder.Append('}');
		}

		return builder.ToString();
	}

	private static int FindClosingBrace(string text, int start)
	{
		for (int i = start; i < text.Length; i++)
		{
			if (text[i] == '}')
			{
				return i;
			}

			if (text[i] == '{')
			{
				return -1;
			}
		}

		return -1;
	}

	private static bool TryParseHole(string content, out TemplateHole? hole, out string error)
	{
		hole = null;
		error = string.Empty;

		string name = content;
		string? alignmentText = null;
		string? format = null;

		int colon = content.IndexOf(':');

		if (colon >= 0)
		{
			format = content.Substring(colon + 1);
			name = content.Substring(0, colon);
		}

		int comma = name.IndexOf(',');

		if (comma >= 0)
		{
			alignmentText = name.Substring(comma + 1).Trim();
			name = name.Substring(0, comma);
		}

		string prefix = string.Empty;

		if (name.Length > 0 && (name[0] == '@' || name[0] == '$'))
		{
			prefix = name.Substring(0, 1);
			name = name.Substring(1);
		}

		if (name.Length == 0)
		{
			error = "a placeholder has no name";
			return false;
		}

		if (name.Any(char.IsWhiteSpace))
		{
			error = $"the placeholder name '{name}' contains white space";
			return false;
		}

		int? alignment = null;

		if (alignmentText is not null)
		{
			if (!int.TryParse(alignmentText, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int parsed))
			{
				error = $"the alignment '{alignmentText}' of '{{{name}}}' is not an integer";
				return false;
			}

			alignment = parsed;
		}

		if (format is { Length: 0 })
		{
			format = null;
		}

		hole = new TemplateHole(prefix, name, alignment, format);

		return true;
	}

	private static bool Fail(string message, out MessageTemplate template, out string error)
	{
		template = new MessageTemplate(EquatableArray<TemplateSegment>.Empty);
		error = message;

		return false;
	}
}
