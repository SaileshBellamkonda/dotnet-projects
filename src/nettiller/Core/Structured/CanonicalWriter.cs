// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text.Encodings.Web;

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// Writes a document in the canonical form that snapshots hash and that the comparison uses to decide whether two lists, or two subtrees, are equal: the one definition of "the same document" under the options.
/// </summary>
/// <remarks>
/// <para>
/// Object members are written in ordinal order, numbers by value, strings with the default JSON encoder (every non-ASCII and HTML-sensitive character as an upper-case <c>\uXXXX</c> escape), without any insignificant white space.
/// A list is written in document order, or with its elements sorted by their own canonical text when the options make it unordered, or, when a key entry selects it, with the keyed rows sorted by key (rows with the same key keep
/// their document order) followed by the unkeyed rows in document order. The document must already be pruned.
/// </para>
/// </remarks>
internal sealed class CanonicalWriter : IDisposable
{
	/// <summary>The deepest nesting that the canonical form can hold and that <see cref="StructuredSnapshot.ToNode"/> reads back.</summary>
	public const int MAX_DEPTH = 1000;

	private static readonly JsonWriterOptions _writerOptions = new()
	{
		Indented = false,
		Encoder = JavaScriptEncoder.Default,
		MaxDepth = MAX_DEPTH,
	};

	private readonly ResolvedOptions _options;
	private readonly bool _track;
	private readonly Stack<Scratch> _free = new();
	private readonly List<Scratch> _all = [];
	private bool _disposed;

	/// <summary>Initializes a writer for one call.</summary>
	/// <param name="options">The resolved options.</param>
	public CanonicalWriter(ResolvedOptions options)
	{
		_options = options;
		_track = options.KeyEntries.Length > 0;
	}

	/// <summary>Writes a document or a subtree to text.</summary>
	/// <param name="node">The node.</param>
	/// <param name="path">The position of the node in its document, which key entries are matched against.</param>
	/// <returns>The canonical text.</returns>
	public string ToText(JsonNode? node, PathNode path)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		Scratch scratch = Rent();
		scratch.Buffer.Clear();
		scratch.Writer.Reset(scratch.Buffer);
		Write(scratch.Writer, node, path);
		scratch.Writer.Flush();
		string text = Encoding.UTF8.GetString(scratch.Buffer.WrittenSpan);
		scratch.Buffer.Clear();
		_free.Push(scratch);
		return text;
	}

	/// <summary>Reads the scalar at a position inside a row.</summary>
	/// <param name="row">The row.</param>
	/// <param name="entry">The key entry that selected the list.</param>
	/// <param name="tuple">The key of the row: the canonical texts of its components, joined by a NUL character, which a canonical text never contains.</param>
	/// <returns><see langword="false"/> when a component is missing, the JSON null, an object or a list.</returns>
	public static bool TryGetKey(JsonNode? row, KeyEntry entry, out string tuple)
	{
		if (entry.Tokens.Length == 1)
		{
			return TryGetComponent(row, entry.Tokens[0], out tuple);
		}

		string[] parts = new string[entry.Tokens.Length];
		for (int i = 0; i < parts.Length; i++)
		{
			if (!TryGetComponent(row, entry.Tokens[i], out parts[i]))
			{
				tuple = string.Empty;
				return false;
			}
		}

		tuple = string.Join('\0', parts);
		return true;
	}

	/// <summary>Describes the key of a row for a report.</summary>
	/// <param name="entry">The key entry that selected the list.</param>
	/// <param name="row">The row.</param>
	/// <returns>The <c>pointer=value</c> pairs separated by a comma and a space. The row must have a key (<see cref="TryGetKey"/> succeeded for it); a component that is missing is written as empty text.</returns>
	public static string DescribeKey(KeyEntry entry, JsonNode? row)
	{
		StringBuilder builder = new();
		for (int i = 0; i < entry.Tokens.Length; i++)
		{
			_ = TryGetComponent(row, entry.Tokens[i], out string text);
			if (i > 0)
			{
				builder.Append(", ");
			}

			builder.Append(entry.Pointers[i]).Append('=').Append(text);
		}

		return builder.ToString();
	}

	/// <summary>Releases the writers.</summary>
	public void Dispose()
	{
		_disposed = true;
		foreach (Scratch scratch in _all)
		{
			scratch.Writer.Dispose();
		}

		_all.Clear();
		_free.Clear();
	}

	private static bool TryGetComponent(JsonNode? row, string[] tokens, out string text)
	{
		JsonNode? node = row;
		foreach (string token in tokens)
		{
			switch (node)
			{
				case JsonObject obj when TryGetMember(obj, token, out JsonNode? member):
					node = member;
					break;
				case JsonArray array when TryParseIndex(token, out int index) && index < array.Count:
					node = array[index];
					break;
				default:
					text = string.Empty;
					return false;
			}
		}

		switch (JsonScalar.KindOf(node))
		{
			case NodeKind.String:
				text = QuoteForKey(JsonScalar.GetString(node!));
				return true;
			case NodeKind.Number:
				text = NumberCanonicalizer.ToCanonicalText(NumberCanonicalizer.Normalize(JsonScalar.GetNumberText(node!)));
				return true;
			case NodeKind.True:
				text = "true";
				return true;
			case NodeKind.False:
				text = "false";
				return true;
			default:
				text = string.Empty;
				return false;
		}
	}

	private static bool TryGetMember(JsonObject obj, string name, out JsonNode? member)
	{
		// The members are walked and compared ordinal on purpose: an object that was parsed case-insensitively would otherwise match "A" to "a".
		foreach (KeyValuePair<string, JsonNode?> pair in obj)
		{
			if (string.Equals(pair.Key, name, StringComparison.Ordinal))
			{
				member = pair.Value;
				return true;
			}
		}

		member = null;
		return false;
	}

	private static bool TryParseIndex(string token, out int index) =>
		int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out index) && (token.Length == 1 || token[0] != '0');

	private static string QuoteForKey(string value)
	{
		StringBuilder builder = new(value.Length + 2);
		builder.Append('"');
		foreach (char c in value)
		{
			switch (c)
			{
				case '"':
					builder.Append("\\\"");
					break;
				case '\\':
					builder.Append("\\\\");
					break;
				case < ' ':
					builder.Append("\\u00").Append(((int)c).ToString("X2", CultureInfo.InvariantCulture));
					break;
				default:
					builder.Append(c);
					break;
			}
		}

		return builder.Append('"').ToString();
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The writer is kept in the list of scratch writers, which Dispose releases.")]
	private Scratch Rent()
	{
		if (_free.Count > 0)
		{
			return _free.Pop();
		}

		ArrayBufferWriter<byte> buffer = new(256);
		Scratch scratch = new(buffer, new Utf8JsonWriter(buffer, _writerOptions));
		_all.Add(scratch);
		return scratch;
	}

	private void Write(Utf8JsonWriter writer, JsonNode? node, PathNode path)
	{
		RuntimeHelpers.EnsureSufficientExecutionStack();
		switch (JsonScalar.KindOf(node))
		{
			case NodeKind.Null:
				writer.WriteNullValue();
				break;
			case NodeKind.True:
				writer.WriteBooleanValue(true);
				break;
			case NodeKind.False:
				writer.WriteBooleanValue(false);
				break;
			case NodeKind.Number:
				writer.WriteRawValue(NumberCanonicalizer.ToCanonicalText(NumberCanonicalizer.Normalize(JsonScalar.GetNumberText(node!))), skipInputValidation: true);
				break;
			case NodeKind.String:
				writer.WriteStringValue(JsonScalar.GetString(node!));
				break;
			case NodeKind.Object:
				WriteObject(writer, node!.AsObject(), path);
				break;
			default:
				WriteList(writer, node!.AsArray(), path);
				break;
		}
	}

	private void WriteObject(Utf8JsonWriter writer, JsonObject obj, PathNode path)
	{
		List<KeyValuePair<string, JsonNode?>> members = [.. obj];
		members.Sort(static (left, right) => string.CompareOrdinal(left.Key, right.Key));
		writer.WriteStartObject();
		foreach (KeyValuePair<string, JsonNode?> member in members)
		{
			writer.WritePropertyName(member.Key);
			Write(writer, member.Value, _track ? path.Child(member.Key) : path);
		}

		writer.WriteEndObject();
	}

	private void WriteList(Utf8JsonWriter writer, JsonArray list, PathNode path)
	{
		KeyEntry? entry = _track ? _options.FindKeyEntry(path, null) : null;
		if (entry is not null)
		{
			WriteKeyedList(writer, list, path, entry);
			return;
		}

		if (_options.ListMode == StructuredListMode.Unordered)
		{
			string[] texts = new string[list.Count];
			for (int i = 0; i < texts.Length; i++)
			{
				texts[i] = ToText(list[i], _track ? path.Child(i) : path);
			}

			Array.Sort(texts, StringComparer.Ordinal);
			writer.WriteStartArray();
			foreach (string text in texts)
			{
				writer.WriteRawValue(text, skipInputValidation: true);
			}

			writer.WriteEndArray();
			return;
		}

		writer.WriteStartArray();
		for (int i = 0; i < list.Count; i++)
		{
			Write(writer, list[i], _track ? path.Child(i) : path);
		}

		writer.WriteEndArray();
	}

	private void WriteKeyedList(Utf8JsonWriter writer, JsonArray list, PathNode path, KeyEntry entry)
	{
		List<(string Key, int Index)> keyed = [];
		List<int> unkeyed = [];
		for (int i = 0; i < list.Count; i++)
		{
			if (TryGetKey(list[i], entry, out string key))
			{
				keyed.Add((key, i));
			}
			else
			{
				unkeyed.Add(i);
			}
		}

		keyed.Sort(static (left, right) =>
		{
			int byKey = string.CompareOrdinal(left.Key, right.Key);
			return byKey != 0 ? byKey : left.Index.CompareTo(right.Index);
		});

		writer.WriteStartArray();
		foreach ((string _, int index) in keyed)
		{
			Write(writer, list[index], path.Child(index));
		}

		foreach (int index in unkeyed)
		{
			Write(writer, list[index], path.Child(index));
		}

		writer.WriteEndArray();
	}

	private sealed record Scratch(ArrayBufferWriter<byte> Buffer, Utf8JsonWriter Writer);
}
