// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Writing;

/// <summary>
/// Makes the pretty text of one value in a buffer, within the limits.
/// </summary>
/// <param name="limits">The limits of the text.</param>
/// <remarks>
/// <para>
/// The open maps and lists are in a list, not on the call stack, so a value is checked as it is written and the work is
/// bounded by the limits whatever the shape of the model.
/// </para>
/// </remarks>
internal sealed partial class PrettyText(LodeLimits limits)
{
	private readonly ArrayBufferWriter<byte> _buffer = new();
	private readonly Stack<Level> _open = new();
	private LodeDiagnostic? _failure;
	private int _nodes;

	/// <summary>Gets the text.</summary>
	/// <value>The UTF-8 bytes; complete only when <see cref="Render"/> returned <see langword="null"/>.</value>
	public ReadOnlySpan<byte> Written => _buffer.WrittenSpan;

	/// <summary>Writes a document.</summary>
	/// <param name="document">The root value.</param>
	/// <returns>The reason why it has no text, or <see langword="null"/>.</returns>
	public LodeDiagnostic? Render(LodeNode document)
	{
		if (document is LodeMap { Entries.Count: > 0 } map)
		{
			// The entries of the root stand without braces.
			if (CountNode())
			{
				_open.Push(new Level(map, 1, -1, 0));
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
			if (level.Indent >= 0 && Indent(level.Indent))
			{
				Append(level.Container is LodeMap ? "}" : "]");
				EndLine(level.Parentheses);
			}

			return;
		}

		int index = level.Next++;
		if (!Indent(level.Indent + 1))
		{
			return;
		}

		if (level.Container is LodeMap map)
		{
			(string key, LodeNode value) = map.Entries[index];
			if (Key(key))
			{
				Append(": ");
				Value(value, level.Depth + 1, level.Indent + 1);
			}
		}
		else
		{
			Value(((LodeList)level.Container).Items[index], level.Depth + 1, level.Indent + 1);
		}
	}

	// Writes a value from the current place of a line; a map or list with content is opened for Step.
	private void Value(LodeNode node, int depth, int indent)
	{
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
			case LodeMap { Entries.Count: > 0 }:
				Append("{\n");
				_open.Push(new Level(node, depth, indent, parentheses));
				return;
			case LodeList { Items.Count: > 0 }:
				Append("[\n");
				_open.Push(new Level(node, depth, indent, parentheses));
				return;
			default:
				if (Scalar(node, depth))
				{
					EndLine(parentheses);
				}

				return;
		}
	}

	private void EndLine(int parentheses)
	{
		_buffer.GetSpan(parentheses)[..parentheses].Fill((byte)')');
		_buffer.Advance(parentheses);
		Append("\n");
	}

	// Checked before the buffer grows, as a deep model asks for long indents.
	private bool Indent(int levels)
	{
		long spaces = 2L * levels;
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

	// A map or list whose entries or elements are being written; an indent below zero marks the root map.
	private sealed class Level(LodeNode container, int depth, int indent, int parentheses)
	{
		public LodeNode Container { get; } = container;

		public int Depth { get; } = depth;

		public int Indent { get; } = indent;

		public int Parentheses { get; } = parentheses;

		public int Count { get; } = container is LodeMap map ? map.Entries.Count : ((LodeList)container).Items.Count;

		public int Next { get; set; }
	}
}
