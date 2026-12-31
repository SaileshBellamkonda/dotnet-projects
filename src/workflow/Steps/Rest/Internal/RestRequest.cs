// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using GoldBull.Connections;

namespace GoldBull.Workflow.Steps.Rest.Internal;

/// <summary>What one call of an operation sends, built from the definition and the arguments.</summary>
/// <remarks>The arguments are untrusted: each value stays in the place its placeholder gives it, and no message repeats one.</remarks>
internal sealed partial record RestRequest
{
	/// <summary>Gets the path and query below the base address.</summary>
	public required string PathAndQuery { get; init; }

	/// <summary>Gets the headers; names compare without case.</summary>
	public required IReadOnlyDictionary<string, string> Headers { get; init; }

	/// <summary>Gets the JSON body, if the call has one.</summary>
	public byte[]? Body { get; init; }

	/// <summary>Gets what the pipeline may repeat.</summary>
	public required ConnectionRetryMode RetryMode { get; init; }

	/// <summary>Gets the key of a repeatable write, if one is sent.</summary>
	public string? IdempotencyKey { get; init; }

	/// <summary>Gets a value indicating whether repeating the request is harmless by its method.</summary>
	public static bool IsRead(string method) => method is "GET" or "HEAD" or "OPTIONS";

	/// <summary>Builds a request.</summary>
	/// <exception cref="ArgumentException">An argument or the key cannot be sent. The message holds no value.</exception>
	public static RestRequest Build(RestOperationDefinition operation, JsonElement arguments, string? idempotencyKey)
	{
		HashSet<string> used = new(StringComparer.Ordinal);
		string path = Path(operation.Path, arguments, used);
		string query = Query(operation.Query, arguments, used);
		Dictionary<string, string> headers = HeaderValues(operation.Headers, arguments, used);

		if (idempotencyKey is not null)
		{
			// A key the service never sees would let the pipeline repeat a write that nothing recognises.
			if (operation.IdempotencyHeader is null)
			{
				throw new ArgumentException("The operation takes no idempotency key.", nameof(idempotencyKey));
			}

			if (string.IsNullOrWhiteSpace(idempotencyKey) || !IsPlainText(idempotencyKey))
			{
				throw new ArgumentException("The idempotency key is blank or holds more than printable ASCII.", nameof(idempotencyKey));
			}

			headers[operation.IdempotencyHeader] = idempotencyKey;
		}

		return new RestRequest
		{
			PathAndQuery = query.Length == 0 ? path : $"{path}?{query}",
			Headers = headers,
			Body = BodyOf(operation, arguments, used),
			RetryMode = idempotencyKey is null && !IsRead(operation.Method) ? ConnectionRetryMode.Never : ConnectionRetryMode.Default,
			IdempotencyKey = idempotencyKey,
		};
	}

	/// <summary>Creates the message for an address that <see cref="ConnectionRequestUri"/> built from <see cref="PathAndQuery"/>.</summary>
	/// <exception cref="ArgumentException">A header cannot be set.</exception>
	public HttpRequestMessage CreateMessage(HttpMethod method, Uri address)
	{
		HttpRequestMessage message = new(method, address);
		if (Body is not null)
		{
			message.Content = new ByteArrayContent(Body);
			message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
		}

		foreach ((string name, string value) in Headers)
		{
			if (message.Headers.TryAddWithoutValidation(name, value) || message.Content is null)
			{
				// A header of a body, such as Content-Type, means nothing to a request without one.
				continue;
			}

			_ = message.Content.Headers.Remove(name);
			_ = message.Content.Headers.TryAddWithoutValidation(name, value);
		}

		message.Options.Set(ConnectionRequestOptions.RetryMode, RetryMode);
		if (IdempotencyKey is not null)
		{
			message.Options.Set(ConnectionRequestOptions.IdempotencyKey, IdempotencyKey);
		}

		return message;
	}

	private static string Path(string template, JsonElement arguments, HashSet<string> used)
		=> Placeholder().Replace(template, match =>
		{
			string name = match.Groups[1].Value;
			_ = used.Add(name);
			string value = Scalar(arguments, name) ?? throw new ArgumentException($"The path needs the argument '{name}'.", nameof(arguments));

			// A service or a proxy in front of it may decode an encoded slash, so a '..' between slashes is refused too.
			if (value.Length == 0 || value == "." || value.Split('/', '\\').Contains(".."))
			{
				throw new ArgumentException($"The argument '{name}' cannot be a segment of the path.", nameof(arguments));
			}

			return Uri.EscapeDataString(value);
		});

	private static string Query(IReadOnlyDictionary<string, string>? query, JsonElement arguments, HashSet<string> used)
	{
		if (query is null)
		{
			return string.Empty;
		}

		// The filter drops the pairs without a value.
		IEnumerable<string> pairs = query
			.Select(pair => (pair.Key, Value: Resolve(pair.Value, arguments, used)))
			.Where(pair => pair.Value is not null)
			.Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value!)}");
		return string.Join('&', pairs.ToList());
	}

	private static Dictionary<string, string> HeaderValues(IReadOnlyDictionary<string, string>? headers, JsonElement arguments, HashSet<string> used)
	{
		Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);
		foreach ((string name, string template) in headers ?? new Dictionary<string, string>())
		{
			if (Resolve(template, arguments, used) is not { } value)
			{
				continue;
			}

			// Fixed text was checked when the definition was loaded; an argument was not.
			if (!string.Equals(value, template, StringComparison.Ordinal) && !IsPlainText(value))
			{
				throw new ArgumentException($"The header '{name}' takes printable ASCII only.", nameof(arguments));
			}

			values[name] = value;
		}

		return values;
	}

	// The value of a query parameter or header: fixed text, or the argument the whole text names, or nothing.
	private static string? Resolve(string template, JsonElement arguments, HashSet<string> used)
	{
		Match placeholder = Placeholder().Match(template);
		if (!placeholder.Success || placeholder.Length != template.Length)
		{
			return template;
		}

		string name = placeholder.Groups[1].Value;
		_ = used.Add(name);
		return Scalar(arguments, name);
	}

	private static string? Scalar(JsonElement arguments, string name)
	{
		if (!arguments.TryGetProperty(name, out JsonElement value))
		{
			return null;
		}

		return value.ValueKind switch
		{
			JsonValueKind.String => value.GetString(),
			JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => value.GetRawText(),
			JsonValueKind.Null => null,
			_ => throw new ArgumentException($"The argument '{name}' is a list or an object where one value belongs.", nameof(arguments)),
		};
	}

	private static byte[]? BodyOf(RestOperationDefinition operation, JsonElement arguments, HashSet<string> used)
	{
		if (operation.Body is { } expression)
		{
			return RestExpressions.Engine.Parse(expression).Evaluate(arguments) is { } selected ? Utf8(selected) : null;
		}

		// Without an expression only the methods that carry a body send what the path, query and headers did not take.
		if (operation.Method is not ("POST" or "PUT" or "PATCH"))
		{
			return null;
		}

		ArrayBufferWriter<byte> buffer = new();
		using Utf8JsonWriter writer = new(buffer);
		writer.WriteStartObject();
		bool any = false;
		foreach (JsonProperty property in arguments.EnumerateObject().Where(property => !used.Contains(property.Name)))
		{
			property.WriteTo(writer);
			any = true;
		}

		writer.WriteEndObject();
		writer.Flush();
		return any ? buffer.WrittenSpan.ToArray() : null;
	}

	private static byte[] Utf8(JsonNode node) => Encoding.UTF8.GetBytes(node.ToJsonString());

	private static bool IsPlainText(string value) => value.AsSpan().IndexOfAnyExceptInRange(' ', '~') < 0;

	/// <summary>Gets the syntax of a placeholder; JSON text such as {"a":1} is not one, so a quote, colon, comma and space are not part of a name.</summary>
	[GeneratedRegex("""\{([^{}"':,\s/]+)\}""", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
	internal static partial Regex Placeholder();
}
