// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Http.Internal;

/// <summary>Turns a response into the result of a connection step, without the secrets of the connection.</summary>
internal static class HttpResultReader
{
	// Deeper JSON is kept as text: the result wraps it, and the serializer of the history stops at 64.
	private const int MAX_JSON_DEPTH = 60;

	// Headers that carry credentials or cookies, which the history would keep.
	private static readonly HashSet<string> DROPPED_HEADERS = new(StringComparer.OrdinalIgnoreCase)
	{
		"Set-Cookie", "Set-Cookie2", "Cookie", "Authorization", "Proxy-Authorization", "Authentication-Info", "Proxy-Authentication-Info",
	};

	/// <summary>Reads a response.</summary>
	/// <param name="response">The response.</param>
	/// <param name="body">Its body.</param>
	/// <param name="connection">The connection it came through.</param>
	/// <param name="redaction">Takes the secrets of the connection out of each name and value.</param>
	/// <returns>The result.</returns>
	public static HttpResultV1 Read(HttpResponseMessage response, byte[] body, ConnectionDefinition connection, IConnectionRedaction redaction)
	{
		MediaTypeHeaderValue? type = response.Content.Headers.ContentType;
		JsonNode? json = null;
		bool isJson = body.Length > 0 && IsJson(type?.MediaType) && TryReadJson(body, redaction, out json);
		return new HttpResultV1(
			(int)response.StatusCode,
			Headers(response, connection, redaction),
			isJson || body.Length == 0 ? null : redaction.Redact(Decode(body, type?.CharSet)),
			json,
			type is null ? null : redaction.Redact(type.ToString()));
	}

	/// <summary>Reads the headers of a response that a result may keep.</summary>
	/// <param name="response">The response.</param>
	/// <param name="connection">The connection it came through.</param>
	/// <param name="redaction">Takes the secrets of the connection out of each name and value.</param>
	/// <returns>The headers.</returns>
	public static Dictionary<string, string> Headers(HttpResponseMessage response, ConnectionDefinition connection, IConnectionRedaction redaction)
	{
		string? keyHeader = connection.Settings.GetValueOrDefault("Auth:Header");
		Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);
		foreach (KeyValuePair<string, HeaderStringValues> header in response.Headers.NonValidated.Concat(response.Content.Headers.NonValidated))
		{
			if (!DROPPED_HEADERS.Contains(header.Key) && !string.Equals(header.Key, keyHeader, StringComparison.OrdinalIgnoreCase))
			{
				headers[redaction.Redact(header.Key)] = redaction.Redact(string.Join(", ", header.Value));
			}
		}

		return headers;
	}

	private static bool IsJson(string? mediaType)
		=> mediaType is not null
			&& (mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
				|| mediaType.Equals("text/json", StringComparison.OrdinalIgnoreCase)
				|| mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase));

	// Redacted name by name and value by value, so that an escaped form of a secret is found too.
	private static bool TryReadJson(byte[] body, IConnectionRedaction redaction, out JsonNode? json)
	{
		try
		{
			using JsonDocument document = JsonDocument.Parse(WithoutPreamble(body), new JsonDocumentOptions { MaxDepth = MAX_JSON_DEPTH });
			json = Redact(document.RootElement, redaction);
			return true;
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			// Not JSON after all, or a string that is no text: the body is kept as text.
			json = null;
			return false;
		}
	}

	/// <summary>Copies a JSON value with the secrets taken out of each name and value.</summary>
	/// <param name="element">The value.</param>
	/// <param name="redaction">The redaction.</param>
	/// <returns>The copy, or <see langword="null"/> for a JSON null.</returns>
	public static JsonNode? Redact(JsonElement element, IConnectionRedaction redaction)
	{
		switch (element.ValueKind)
		{
			case JsonValueKind.Object:
				JsonObject members = [];
				foreach (JsonProperty property in element.EnumerateObject())
				{
					members[redaction.Redact(property.Name)] = Redact(property.Value, redaction);
				}

				return members;
			case JsonValueKind.Array:
				return new JsonArray([.. element.EnumerateArray().Select(item => Redact(item, redaction))]);
			case JsonValueKind.String:
				return JsonValue.Create(redaction.Redact(element.GetString()!));
			case JsonValueKind.Null:
				return null;
			default:
				// A service can echo a secret without quotes: a number or a Boolean that holds one becomes redacted text.
				string written = element.GetRawText();
				string redacted = redaction.Redact(written);
				return string.Equals(redacted, written, StringComparison.Ordinal) ? JsonValue.Create(element.Clone()) : JsonValue.Create(redacted);
		}
	}

	/// <summary>Skips the UTF-8 byte order mark, which the JSON reader does not take.</summary>
	/// <param name="body">The body.</param>
	/// <returns>The body after the mark.</returns>
	public static ReadOnlyMemory<byte> WithoutPreamble(byte[] body)
		=> body.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? body.AsMemory(Encoding.UTF8.Preamble.Length) : body;

	/// <summary>Reads a body as text in its charset, or as UTF-8 when the charset is missing or unknown.</summary>
	/// <param name="body">The body.</param>
	/// <param name="charset">The charset of the content type, if any.</param>
	/// <returns>The text, without a byte order mark.</returns>
	public static string Decode(byte[] body, string? charset)
	{
		Encoding encoding = Encoding.UTF8;
		if (!string.IsNullOrWhiteSpace(charset))
		{
			try
			{
				encoding = Encoding.GetEncoding(charset.Trim('"'));
			}
			catch (ArgumentException)
			{
				// A name the runtime does not know: read as UTF-8.
			}
		}

		ReadOnlySpan<byte> content = body;
		return encoding.GetString(content.StartsWith(encoding.Preamble) ? content[encoding.Preamble.Length..] : content);
	}
}
