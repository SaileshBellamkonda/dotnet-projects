// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>A node of a document in the Atlassian Document Format that the steps write.</summary>
/// <param name="Type">The type of the node, such as <c>paragraph</c> or <c>text</c>.</param>
/// <param name="Version">The version of the format, on the root node only.</param>
/// <param name="Text">The text of a <c>text</c> node.</param>
/// <param name="Content">The nodes below this one.</param>
internal sealed record JiraNode(string Type, int? Version = null, string? Text = null, IReadOnlyList<JiraNode>? Content = null);

/// <summary>Turns plain text into the Atlassian Document Format of the platform API, and a document back into plain text.</summary>
internal static class JiraDocument
{
	/// <summary>Writes a plain text as a document.</summary>
	/// <param name="text">The text.</param>
	/// <returns>A document of one paragraph, or of none for an empty text.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Each line becomes one <c>text</c> node and each line break one <c>hardBreak</c>. No mark, link, mention or other node is made from the text,
	/// so that Jira shows it as it is written.
	/// </remarks>
	public static JiraNode FromPlainText(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		List<JiraNode> inline = [];
		string[] lines = text.ReplaceLineEndings("\n").Split('\n');
		for (int index = 0; index < lines.Length; index++)
		{
			if (index > 0)
			{
				inline.Add(new JiraNode("hardBreak"));
			}

			// A text node is not empty
			if (lines[index].Length > 0)
			{
				inline.Add(new JiraNode("text", Text: lines[index]));
			}
		}

		return new JiraNode("doc", Version: 1, Content: inline.Count == 0 ? [] : [new JiraNode("paragraph", Content: inline)]);
	}

	/// <summary>Reads the text of a document that Jira sent.</summary>
	/// <param name="document">The document.</param>
	/// <returns>
	/// The text, with one line for each block and each line break, or <see langword="null"/> when there is no document or it holds no text.
	/// </returns>
	/// <remarks>
	/// A mention, an emoji and a status give the text they show, and a card gives its address. Formatting is left out. The result is not yet fit for
	/// a result of a step: it is neither redacted nor cut.
	/// </remarks>
	public static string? ToPlainText(JsonElement document)
	{
		Reader reader = new();
		reader.Read(document);
		return reader.Result;
	}

	private sealed class Reader
	{
		private readonly StringBuilder _text = new();

		// Set at the edge of a block, and written only when more text follows
		private bool _blockEnded;

		public string? Result => _text.Length == 0 ? null : _text.ToString();

		// The parser of the answer limits how deep a document can be
		public void Read(JsonElement node)
		{
			if (node.ValueKind != JsonValueKind.Object || String(node, "type") is not { } type)
			{
				return;
			}

			switch (type)
			{
				case "text":
					Append(String(node, "text"));
					break;
				case "hardBreak":
					Append("\n");
					break;
				case "mention" or "emoji" or "status":
					Append(Attribute(node, "text") ?? Attribute(node, "shortName"));
					break;
				case "inlineCard":
					Append(Attribute(node, "url"));
					break;
				default:
					_blockEnded = true;
					Append(Attribute(node, "url"));
					if (node.TryGetProperty("content", out JsonElement content) && content.ValueKind == JsonValueKind.Array)
					{
						foreach (JsonElement child in content.EnumerateArray())
						{
							Read(child);
						}
					}

					_blockEnded = true;
					break;
			}
		}

		private void Append(string? value)
		{
			if (string.IsNullOrEmpty(value))
			{
				return;
			}

			if (_blockEnded && _text.Length > 0)
			{
				_ = _text.Append('\n');
			}

			_blockEnded = false;
			_ = _text.Append(value);
		}

		private static string? String(JsonElement node, string name)
			=> node.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

		private static string? Attribute(JsonElement node, string name)
			=> node.TryGetProperty("attrs", out JsonElement attributes) && attributes.ValueKind == JsonValueKind.Object ? String(attributes, name) : null;
	}
}
