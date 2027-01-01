// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Lode.Sample.LowLevel;

/// <summary>
/// Walks, edits and writes documents. The nodes of a document are immutable, so an edit makes new ones.
/// </summary>
internal static class Documents
{
	/// <summary>Prints every value of a document with its path.</summary>
	/// <param name="node">The value to print.</param>
	/// <param name="path">The path of the value.</param>
	public static void Walk(LodeNode node, string path)
	{
		switch (node)
		{
			case LodeMap map:
				foreach ((string key, LodeNode value) in map.Entries)
				{
					Walk(value, path.Length == 0 ? key : path + "." + key);
				}

				break;
			case LodeList list:
				for (int index = 0; index < list.Items.Count; index++)
				{
					Walk(list.Items[index], string.Create(CultureInfo.InvariantCulture, $"{path}[{index}]"));
				}

				break;
			case LodeTagged { Payload: { } payload } tagged:
				Walk(payload, path + "@" + tagged.Name);
				break;
			default:
				Console.WriteLine($"  {path} ({node.Kind}) = {Compact(node)}");
				break;
		}
	}

	/// <summary>Makes a map that has an entry set, in place of the one with the same key or at the end.</summary>
	/// <param name="map">The map to start from.</param>
	/// <param name="key">The key of the entry.</param>
	/// <param name="value">The value of the entry.</param>
	/// <returns>The new map.</returns>
	public static LodeMap With(this LodeMap map, string key, LodeNode value)
	{
		List<KeyValuePair<string, LodeNode>> entries = [.. map.Entries];
		int index = entries.FindIndex(entry => entry.Key == key);
		if (index < 0)
		{
			entries.Add(new(key, value));
		}
		else
		{
			entries[index] = new(key, value);
		}

		return new LodeMap(entries);
	}

	/// <summary>Makes a map without one entry.</summary>
	/// <param name="map">The map to start from.</param>
	/// <param name="key">The key of the entry to leave out.</param>
	/// <returns>The new map.</returns>
	public static LodeMap Without(this LodeMap map, string key)
		=> new([.. map.Entries.Where(entry => entry.Key != key)]);

	/// <summary>Writes a value in the compact form, on one line.</summary>
	/// <param name="node">The value.</param>
	/// <returns>The text.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the value cannot be written.</exception>
	public static string Compact(LodeNode node)
	{
		ArrayBufferWriter<byte> output = new();
		return new CompactWriter(output).TryWrite(node, out LodeDiagnostic? diagnostic)
			? Encoding.UTF8.GetString(output.WrittenSpan)
			: throw new InvalidOperationException(diagnostic?.Message);
	}

	/// <summary>Writes a document in the pretty form, over several lines.</summary>
	/// <param name="document">The document.</param>
	/// <returns>The text.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the document cannot be written.</exception>
	public static string Pretty(LodeNode document)
	{
		ArrayBufferWriter<byte> output = new();
		return new LodeWriter(output).TryWrite(document, out LodeDiagnostic? diagnostic)
			? Encoding.UTF8.GetString(output.WrittenSpan)
			: throw new InvalidOperationException(diagnostic?.Message);
	}
}
