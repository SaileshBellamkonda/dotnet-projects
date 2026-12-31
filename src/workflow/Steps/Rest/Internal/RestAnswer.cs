// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.Connections;
using GoldBull.Json.JmesPath;

namespace GoldBull.Workflow.Steps.Rest.Internal;

/// <summary>Reads what a service answered, without the secrets of the connection.</summary>
internal static class RestAnswer
{
	// Deeper JSON is kept as text: the result wraps it, and the serializer of the history stops at 64.
	private const int MAX_JSON_DEPTH = 60;
	private const int MAX_SERVICE_MESSAGE = 500;

	// Other headers can carry cookies, credentials or addresses, which the history would keep.
	private static readonly string[] _keptHeaders = ["content-type", "content-length", "etag", "last-modified", "retry-after"];

	private static readonly JsonSerializerOptions _resultOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

	/// <summary>Reads the body: redacted JSON, redacted text, or nothing.</summary>
	public static JsonNode? Body(byte[] body, MediaTypeHeaderValue? type, IConnectionRedaction redaction)
	{
		if (body.Length == 0)
		{
			return null;
		}

		if (IsJson(type?.MediaType))
		{
			try
			{
				ReadOnlyMemory<byte> text = body.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? body.AsMemory(Encoding.UTF8.Preamble.Length) : body;
				using JsonDocument document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = MAX_JSON_DEPTH });
				return Redact(document.RootElement, redaction);
			}
			catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
			{
				// Not JSON after all, or a string that is no text: the body is kept as text.
			}
		}

		return JsonValue.Create(redaction.Redact(Decode(body, type?.CharSet)));
	}

	/// <summary>Copies a JSON value with the secrets taken out of each name and value.</summary>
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
				// A JSON string always has a value.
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

	/// <summary>Reads the headers that a result may see, with lower case names.</summary>
	public static JsonObject Headers(HttpResponseMessage response, IConnectionRedaction redaction)
	{
		JsonObject headers = [];
		foreach (KeyValuePair<string, HeaderStringValues> header in response.Headers.NonValidated.Concat(response.Content.Headers.NonValidated))
		{
			string? name = Array.Find(_keptHeaders, kept => kept.Equals(header.Key, StringComparison.OrdinalIgnoreCase));
			if (name is not null)
			{
				headers[name] = redaction.Redact(string.Join(", ", header.Value));
			}
		}

		return headers;
	}

	/// <summary>Gets the text an <c>errors</c> mapping selects from a redacted body, cut short.</summary>
	public static string? ServiceMessage(string? expression, JsonNode? body)
	{
		if (expression is null)
		{
			return null;
		}

		JsonNode? selected;
		try
		{
			selected = RestExpressions.Engine.Parse(expression).Evaluate(body);
		}
		catch (JmesPathException)
		{
			// The status still decides whether the call is retried; only the text of the service is lost.
			return null;
		}

		if (selected is null)
		{
			return null;
		}

		string text = selected.GetValueKind() == JsonValueKind.String ? selected.GetValue<string>() : selected.ToJsonString(_resultOptions);
		if (text.Length <= MAX_SERVICE_MESSAGE)
		{
			return text;
		}

		int length = char.IsHighSurrogate(text[MAX_SERVICE_MESSAGE - 1]) ? MAX_SERVICE_MESSAGE - 1 : MAX_SERVICE_MESSAGE;
		return text[..length];
	}

	/// <summary>Writes a result of a step.</summary>
	public static string Result(int status, JsonNode? body, int pages, bool truncated)
		=> new JsonObject { ["status"] = status, ["body"] = body, ["pages"] = pages, ["truncated"] = truncated }.ToJsonString(_resultOptions);

	private static bool IsJson(string? mediaType)
		=> mediaType is not null
			&& (mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
				|| mediaType.Equals("text/json", StringComparison.OrdinalIgnoreCase)
				|| mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase));

	private static string Decode(byte[] body, string? charset)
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
