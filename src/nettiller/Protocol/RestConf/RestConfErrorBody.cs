// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Reads the <c>errors</c> body of an answer (RFC 8040 section 7.1). The status says what failed, so a body that cannot be read gives no error and never a failure of its own.
/// </summary>
internal static class RestConfErrorBody
{
	/// <summary>The most errors that are kept.</summary>
	internal const int MAX_ERRORS = 8;

	private const int MAX_TEXT = 512;

	private const int MAX_APP_TAG = 128;

	// A text of the device over this is dropped. The device is not trusted with the time that masking a text takes.
	internal const int MAX_DEVICE_TEXT = 64 * 1024;

	private const string ANY_ENCODING = "application/yang-data";

	// RFC 8040 section 7 and RFC 6241 appendix A: the tags are an enumeration, so no other text of the device is taken for one.
	private static readonly string[] _tags =
	[
		"access-denied", "bad-attribute", "bad-element", "data-exists", "data-missing", "in-use", "invalid-value", "lock-denied", "malformed-message", "missing-attribute",
		"missing-element", "operation-failed", "operation-not-supported", "partial-operation", "resource-denied", "rollback-failed", "too-big", "unknown-attribute",
		"unknown-element", "unknown-namespace",
	];

	/// <summary>Reads the errors of an answer.</summary>
	/// <param name="answer">The answer with an error status.</param>
	/// <param name="mask">What masks the secrets of the call in a text of the device; it returns <see langword="null"/> for a text that it cannot mask within bounds, which is then dropped.</param>
	/// <returns>At most <see cref="MAX_ERRORS"/> errors; empty for another content type or a body that is no <c>errors</c> document.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever is wrong with the body, or with the masking of it, the status of the answer stays the failure.")]
	internal static IReadOnlyList<RestConfError> Parse(RestConfMessage answer, Func<string, string?> mask)
	{
		try
		{
			if (EncodingOf(answer) is not { } encoding)
			{
				return [];
			}

			RestConfPayload payload = RestConfPayloadCodec.Decode(answer.Body, RestConfMediaTypes.For(encoding), RestConfOptions.MAX_RESPONSE_BYTES_CEILING);
			return encoding == RestConfEncoding.Xml ? FromXml(payload, mask) : FromJson(payload, mask);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return [];
		}
	}

	// RFC 8040 section 7: the body SHOULD name its encoding. One that does not is told by its first character.
	private static RestConfEncoding? EncodingOf(RestConfMessage answer)
	{
		if (answer.Body.IsEmpty || !answer.Headers.TryGetValue("Content-Type", out string? contentType))
		{
			return null;
		}

		if (!contentType.Split(';')[0].Trim().Equals(ANY_ENCODING, StringComparison.OrdinalIgnoreCase))
		{
			return RestConfMediaTypes.EncodingOf(contentType);
		}

		ReadOnlySpan<byte> body = answer.Body.Span;
		if (body.StartsWith(Encoding.UTF8.Preamble))
		{
			body = body[Encoding.UTF8.Preamble.Length..];
		}

		body = body.TrimStart(" \t\r\n"u8);
		return body.StartsWith("{"u8) ? RestConfEncoding.Json : body.StartsWith("<"u8) ? RestConfEncoding.Xml : null;
	}

	private static IReadOnlyList<RestConfError> FromJson(RestConfPayload payload, Func<string, string?> mask)
	{
		using JsonDocument document = RestConfPayloadCodec.ParseJson(payload);

		// RFC 7951 writes a list as an array; Clixon writes its one error without it.
		IEnumerable<JsonElement> list = Member(Member(document.RootElement, "ietf-restconf:errors"), "error") switch
		{
			{ ValueKind: JsonValueKind.Array } errors => errors.EnumerateArray(),
			{ ValueKind: JsonValueKind.Object } error => [error],
			_ => [],
		};

		return
		[
			.. list.Where(static error => error.ValueKind == JsonValueKind.Object).Take(MAX_ERRORS)
				.Select(error => Error(name => Member(error, name) is { ValueKind: JsonValueKind.String } text ? text.GetString() : null, mask)),
		];
	}

	private static IReadOnlyList<RestConfError> FromXml(RestConfPayload payload, Func<string, string?> mask)
	{
		XElement root = RestConfPayloadCodec.ParseXml(payload);
		return root.Name.LocalName != "errors"
			? []
			:
			[
				.. root.Elements().Where(static error => error.Name.LocalName == "error").Take(MAX_ERRORS)
					.Select(error => Error(name => error.Elements().FirstOrDefault(member => member.Name.LocalName == name)?.Value, mask)),
			];
	}

	private static JsonElement? Member(JsonElement? parent, string name) =>
		parent is { ValueKind: JsonValueKind.Object } value && value.TryGetProperty(name, out JsonElement member) ? member : null;

	private static RestConfError Error(Func<string, string?> member, Func<string, string?> mask) => new()
	{
		Type = member("error-type") is "transport" or "rpc" or "protocol" or "application" ? member("error-type") : null,
		Tag = member("error-tag") is { } tag && _tags.Contains(tag, StringComparer.Ordinal) ? tag : "unknown",
		AppTag = Kept(member("error-app-tag"), MAX_APP_TAG, mask),
		Path = Kept(member("error-path"), MAX_TEXT, mask),
		Message = Kept(member("error-message"), MAX_TEXT, mask),
	};

	// A text over the cap, or one that cannot be masked within bounds, is dropped. What is kept is masked whole before it is cut: a cut could leave the first part of a secret.
	private static string? Kept(string? text, int length, Func<string, string?> mask)
	{
		if (string.IsNullOrEmpty(text) || text.Length > MAX_DEVICE_TEXT || mask(text) is not { } masked)
		{
			return null;
		}

		int end = Math.Min(masked.Length, length);
		if (end < masked.Length && char.IsHighSurrogate(masked[end - 1]))
		{
			end--;
		}

		return string.Create(end, masked, static (kept, source) =>
		{
			for (int index = 0; index < kept.Length; index++)
			{
				kept[index] = char.IsControl(source[index]) ? ' ' : source[index];
			}
		});
	}
}
