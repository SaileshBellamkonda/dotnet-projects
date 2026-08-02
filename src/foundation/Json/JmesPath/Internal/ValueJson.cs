// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;

namespace GoldBull.Json.JmesPath.Internal;

/// <summary>
/// Values as JSON: written compact with non-ASCII text unescaped, and read from nodes.
/// </summary>
internal static class ValueJson
{
	/// <summary>
	/// Writes a value as JSON text.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <param name="evaluator">The evaluation that built the value.</param>
	/// <returns>The text.</returns>
	/// <exception cref="JmesPathException">Thrown when the value exceeds a limit.</exception>
	public static string ToText(Value value, Evaluator evaluator)
		=> Encoding.UTF8.GetString(Write(value, evaluator).WrittenSpan);

	/// <summary>
	/// Makes a node of a value.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <param name="evaluator">The evaluation that built the value.</param>
	/// <returns>A node without a parent, or <see langword="null"/> for <c>null</c>.</returns>
	/// <exception cref="JmesPathException">Thrown when the value exceeds a limit.</exception>
	public static JsonNode? ToNode(Value value, Evaluator evaluator)
		=> value.IsNull
			? null
			: JsonNode.Parse(
				Write(value, evaluator).WrittenSpan,
				documentOptions: new JsonDocumentOptions { MaxDepth = evaluator.MaxValueDepth });

	/// <summary>
	/// Reads a node into an element of its own.
	/// </summary>
	/// <param name="node">The node.</param>
	/// <param name="maxDepth">The deepest nesting accepted.</param>
	/// <returns>The element.</returns>
	/// <exception cref="JmesPathException">Thrown when the node is nested too deeply or holds no JSON value.</exception>
	public static JsonElement Read(JsonNode node, int maxDepth)
	{
		ArrayBufferWriter<byte> buffer = new();
		using Utf8JsonWriter writer = new(buffer, new JsonWriterOptions { MaxDepth = maxDepth });
		try
		{
			// The writer refuses to go deeper than its limit, which also ends the recursion of the node.
			node.WriteTo(writer);
			writer.Flush();
			return JsonElement.Parse(buffer.WrittenSpan, new JsonDocumentOptions { MaxDepth = maxDepth });
		}
		catch (InvalidOperationException exception) when (exception is not ObjectDisposedException && writer.CurrentDepth >= maxDepth)
		{
			throw JmesPathErrors.Limit("The document is nested too deeply.", exception);
		}
		catch (Exception exception) when (exception is not (JmesPathException or OperationCanceledException))
		{
			// For example a number that is not finite, or a value the serializer of the node cannot write.
			throw JmesPathErrors.InvalidValue("The node holds a value that is no JSON value.", exception);
		}
	}

	private static ArrayBufferWriter<byte> Write(Value value, Evaluator evaluator)
	{
		ArrayBufferWriter<byte> buffer = new();
		JsonWriterOptions options = new()
		{
			Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
			MaxDepth = evaluator.MaxValueDepth,
		};
		using (Utf8JsonWriter writer = new(buffer, options))
		{
			Write(writer, value, evaluator, 0);
		}

		return buffer;
	}

	/// <summary>
	/// Writes one value and counts it: a value that is used many times is written, and counted, as often.
	/// </summary>
	private static void Write(Utf8JsonWriter writer, Value value, Evaluator evaluator, int depth)
	{
		evaluator.Charge(1);
		switch (value.Kind)
		{
			case ValueKind.Null:
				writer.WriteNullValue();
				break;
			case ValueKind.False:
			case ValueKind.True:
				writer.WriteBooleanValue(value.Kind is ValueKind.True);
				break;
			case ValueKind.Number:
				string number = evaluator.Text(value);

				// A number of ordinary length is one unit; a very long one is as heavy as its characters.
				evaluator.Charge(Math.Max(0, number.Length - 32));
				writer.WriteRawValue(number, skipInputValidation: true);
				break;
			case ValueKind.String:
				string text = evaluator.Text(value);
				evaluator.Charge(text.Length);
				writer.WriteStringValue(text);
				break;
			case ValueKind.Array:
				evaluator.Descend(depth);
				writer.WriteStartArray();
				if (value.Computed is Value[] items)
				{
					foreach (Value item in items)
					{
						Write(writer, item, evaluator, depth + 1);
					}
				}
				else
				{
					foreach (JsonElement item in value.Element.EnumerateArray())
					{
						Write(writer, Value.From(item), evaluator, depth + 1);
					}
				}

				writer.WriteEndArray();
				break;
			default:
				evaluator.Descend(depth);
				writer.WriteStartObject();
				foreach (KeyValuePair<string, Value> entry in evaluator.Entries(value))
				{
					evaluator.Charge(entry.Key.Length);
					writer.WritePropertyName(entry.Key);
					Write(writer, entry.Value, evaluator, depth + 1);
				}

				writer.WriteEndObject();
				break;
		}
	}
}
