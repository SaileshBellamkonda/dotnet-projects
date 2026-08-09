// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text.Encodings.Web;

namespace GoldBull.Ui.Components;

/// <summary>
/// Reads and writes JSON text for the components that show or edit it, without a serializer that needs reflection.
/// </summary>
internal static class JsonText
{
	private const int MAXIMUM_DEPTH = 256;

	private static readonly JsonDocumentOptions _readOptions = new() { MaxDepth = MAXIMUM_DEPTH };

	// The text is shown and copied, never put into markup as it is, so non-ASCII characters stay readable.
	private static readonly JsonWriterOptions _writeOptions = new()
	{
		Indented = true,
		MaxDepth = MAXIMUM_DEPTH,
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
	};

	/// <summary>
	/// Parses a text that is expected to hold one JSON value.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="root">The value, usable after the call returns.</param>
	/// <param name="error">What is wrong with a text that is not blank and not JSON.</param>
	/// <returns><see langword="true"/> when the text holds one JSON value.</returns>
	public static bool TryParse(string? text, out JsonElement root, out JsonException? error)
	{
		root = default;
		error = null;

		if (string.IsNullOrWhiteSpace(text))
		{
			return false;
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(text, _readOptions);
			root = document.RootElement.Clone();
			return true;
		}
		catch (JsonException exception)
		{
			error = exception;
			return false;
		}
	}

	/// <summary>
	/// Parses what a component that shows a document is given: a JSON value, which, when it is a string that itself holds an
	/// object or an array, is the object or the array.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="root">The value to show, usable after the call returns.</param>
	/// <param name="decodedFromText">Whether the value was taken out of a JSON string.</param>
	/// <returns><see langword="true"/> when the text holds one JSON value.</returns>
	public static bool TryParseDocument(string? text, out JsonElement root, out bool decodedFromText)
	{
		decodedFromText = false;

		if (!TryParse(text, out root, out _))
		{
			return false;
		}

		if (root.ValueKind == JsonValueKind.String
			&& root.GetString() is { } inner
			&& inner.TrimStart() is ['{' or '[', ..]
			&& TryParse(inner, out JsonElement decoded, out _))
		{
			root = decoded;
			decodedFromText = true;
		}

		return true;
	}

	/// <summary>
	/// Writes a value as indented JSON.
	/// </summary>
	/// <param name="element">The value.</param>
	/// <returns>The indented text; numbers keep the way they were written.</returns>
	public static string Format(JsonElement element)
	{
		ArrayBufferWriter<byte> buffer = new();

		using (Utf8JsonWriter writer = new(buffer, _writeOptions))
		{
			element.WriteTo(writer);
		}

		return Encoding.UTF8.GetString(buffer.WrittenSpan);
	}
}
