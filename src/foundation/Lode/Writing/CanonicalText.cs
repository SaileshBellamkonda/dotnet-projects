// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Lode.Canonical;
using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Writing;

/// <summary>
/// Makes the text of one value in a buffer, within the limits.
/// </summary>
/// <param name="limits">The limits of the text.</param>
/// <param name="format">The text to make.</param>
/// <param name="sorted">Whether the entries of every map are written in the order of the code points of their keys.</param>
/// <remarks>
/// <para>
/// The open maps and lists are in a list, not on the call stack, so a value is checked as it is written and the work is
/// bounded by the limits whatever the shape of the model.
/// </para>
/// </remarks>
internal sealed partial class CanonicalText(LodeLimits limits, CanonicalFormat format, bool sorted)
{
	private readonly ArrayBufferWriter<byte> _buffer = new();
	private readonly Stack<Level> _open = new();
	private LodeDiagnostic? _failure;
	private int _nodes;

	/// <summary>Gets the text.</summary>
	/// <value>The UTF-8 bytes; complete only when <see cref="Render"/> returned <see langword="null"/>.</value>
	public ReadOnlySpan<byte> Written => _buffer.WrittenSpan;

	/// <summary>Gets the tagged value that JSON has no form for.</summary>
	/// <value>The value after <see cref="Render"/> failed with <see cref="DiagnosticCodes.GBLD0308"/>, else <see langword="null"/>.</value>
	public LodeTagged? Refused { get; private set; }

	/// <summary>Writes a document.</summary>
	/// <param name="document">The root value.</param>
	/// <returns>The reason why it has no text, or <see langword="null"/>.</returns>
	public LodeDiagnostic? Render(LodeNode document)
	{
		if (document is LodeMap { Entries.Count: > 0 } map && format != CanonicalFormat.Json)
		{
			// The entries of a Lode root stand without braces.
			if (CountNode())
			{
				Open(map, 1, -1, 0);
			}
		}
		else
		{
			Value(document, 1, 0);
		}

		while (_failure is null && _open.TryPeek(out Level? level))
		{
			Step(level);
			Fits(0);
		}

		Fits(0);
		return _failure;
	}

	// Writes the next entry or element of the innermost open map or list, or closes it.
	private void Step(Level level)
	{
		if (level.Next == level.Count)
		{
			_open.Pop();
			if (level.Indent >= 0 && NewLine(level.Indent))
			{
				Append(level.Entries is null ? "]" : "}");
				End(level.Parentheses);
			}

			return;
		}

		int index = level.Next++;
		if (!NewLine(level.Indent + 1))
		{
			return;
		}

		if (index > 0 && format != CanonicalFormat.Pretty)
		{
			Append(level.Entries is not null && format == CanonicalFormat.Compact ? ";" : ",");
		}

		if (level.Entries is not null)
		{
			(string key, LodeNode value) = level.Entries[index];
			if (Key(key))
			{
				Append(format == CanonicalFormat.Pretty ? ": " : ":");
				Value(value, level.Depth + 1, level.Indent + 1);
			}
		}
		else if (level.Items is not null)
		{
			Value(level.Items[index], level.Depth + 1, level.Indent + 1);
		}
	}

	// Writes a value from the current place; a map or list with content is opened for Step.
	private void Value(LodeNode node, int depth, int indent)
	{
		if (node is LodeTagged refused && format == CanonicalFormat.Json)
		{
			Refused = refused;
			Fail(DiagnosticCodes.GBLD0308, "JSON");
			return;
		}

		int parentheses = 0;
		while (node is LodeTagged { Payload: not null } tagged)
		{
			if (!CountNode() || !CheckDepth(depth + 1) || !TagName(tagged.Name))
			{
				return;
			}

			Append("(");
			parentheses++;
			depth++;
			node = tagged.Payload;
		}

		if (!CountNode())
		{
			return;
		}

		switch (node)
		{
			case LodeMap or LodeList when !CheckDepth(depth):
				return;
			case LodeMap { Entries.Count: > 0 } map:
				Append(format == CanonicalFormat.Pretty ? "{\n" : "{");
				Open(map, depth, indent, parentheses);
				return;
			case LodeList { Items.Count: > 0 } list:
				Append(format == CanonicalFormat.Pretty ? "[\n" : "[");
				_open.Push(new Level(null, list.Items, depth, indent, parentheses));
				return;
			default:
				if (Scalar(node, depth))
				{
					End(parentheses);
				}

				return;
		}
	}

	// The size is checked before the entries are copied to be sorted.
	private void Open(LodeMap map, int depth, int indent, int parentheses)
	{
		if (map.Entries.Count > limits.MaxNodes - _nodes)
		{
			Fail(DiagnosticCodes.GBLD0012, DiagnosticFactory.Text(limits.MaxNodes));
			return;
		}

		_open.Push(new Level(sorted ? SortedForm.Order(map) : map.Entries, null, depth, indent, parentheses));
	}

	// Closes the parentheses of the tags around a value and, in the pretty form, its line.
	private void End(int parentheses)
	{
		if (parentheses > 0)
		{
			_buffer.GetSpan(parentheses)[..parentheses].Fill((byte)')');
			_buffer.Advance(parentheses);
		}

		if (format == CanonicalFormat.Pretty)
		{
			Append("\n");
		}
	}

	// Indents a line of the pretty form; checked before the buffer grows, as a deep model asks for long indents.
	private bool NewLine(int levels)
	{
		long spaces = format == CanonicalFormat.Pretty ? 2L * levels : 0;
		if (!Fits(spaces))
		{
			return false;
		}

		if (spaces > 0)
		{
			_buffer.GetSpan((int)spaces)[..(int)spaces].Fill((byte)' ');
			_buffer.Advance((int)spaces);
		}

		return true;
	}

	// Whether that many more bytes stay within a document.
	private bool Fits(long bytes)
		=> _buffer.WrittenCount + bytes <= limits.MaxDocumentBytes
			|| Fail(DiagnosticCodes.GBLD0010, DiagnosticFactory.Text(limits.MaxDocumentBytes));

	private void Append(ReadOnlySpan<char> text)
		=> Encoding.UTF8.GetBytes(text, _buffer);

	private bool CountNode()
		=> ++_nodes <= limits.MaxNodes || Fail(DiagnosticCodes.GBLD0012, DiagnosticFactory.Text(limits.MaxNodes));

	private bool CheckDepth(int depth)
		=> depth <= limits.MaxDepth || Fail(DiagnosticCodes.GBLD0011, DiagnosticFactory.Text(limits.MaxDepth));

	// Keeps the first reason; a diagnostic of the writer has no position.
	private bool Fail(string code, string value)
	{
		_failure ??= DiagnosticFactory.Create(code, 0, 0, -1, string.Empty, null, value);
		return false;
	}

	// A map or list being written, with its entries or its items; an indent below zero marks the root map of Lode text.
	private sealed class Level(
		IReadOnlyList<KeyValuePair<string, LodeNode>>? entries,
		IReadOnlyList<LodeNode>? items,
		int depth,
		int indent,
		int parentheses)
	{
		public IReadOnlyList<KeyValuePair<string, LodeNode>>? Entries { get; } = entries;

		public IReadOnlyList<LodeNode>? Items { get; } = items;

		public int Depth { get; } = depth;

		public int Indent { get; } = indent;

		public int Parentheses { get; } = parentheses;

		public int Count { get; } = entries?.Count ?? items?.Count ?? 0;

		public int Next { get; set; }
	}
}
