// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>What the signed schemes share: reading one header, judging a time and comparing an HMAC in fixed time.</summary>
internal static class WebhookSignatures
{
	/// <summary>
	/// The fewest bytes of an HMAC key: above the 112 bits that NIST SP 800-131A asks for at least, and below the secrets
	/// that Slack, Stripe and Standard Webhooks senders hand out.
	/// </summary>
	private const int MIN_KEY_BYTES = 16;

	/// <summary>Checks whether a secret used as its UTF-8 text is long enough for a key.</summary>
	/// <param name="secret">The secret.</param>
	/// <returns><see langword="true"/> from 16 bytes on.</returns>
	public static bool IsLongEnough(string secret) => Encoding.UTF8.GetByteCount(secret) >= MIN_KEY_BYTES;

	/// <summary>Checks whether a base64 key, with or without the <c>whsec_</c> prefix, is long enough.</summary>
	/// <param name="secret">The secret.</param>
	/// <returns><see langword="true"/> when it decodes to 16 bytes or more.</returns>
	public static bool IsLongEnoughInBase64(string secret)
	{
		string encoded = secret.StartsWith("whsec_", StringComparison.Ordinal) ? secret["whsec_".Length..] : secret;
		return Convert.TryFromBase64String(encoded, new byte[encoded.Length], out int length) && length >= MIN_KEY_BYTES;
	}

	/// <summary>
	/// Names a delivery by the identifier inside its signed body, so that a retry signed at another time is the same delivery.
	/// </summary>
	/// <param name="body">The verified body.</param>
	/// <param name="member">The member of the body that holds the identifier.</param>
	/// <returns>The identifier under its name, or the body where there is none.</returns>
	public static ReadOnlyMemory<byte> IdentifyByMember(ReadOnlyMemory<byte> body, string member)
	{
		try
		{
			using JsonDocument document = JsonDocument.Parse(body);
			if (document.RootElement.ValueKind == JsonValueKind.Object
				&& document.RootElement.TryGetProperty(member, out JsonElement value)
				&& value.ValueKind == JsonValueKind.String
				&& value.GetString() is { Length: > 0 } identifier)
			{
				// No JSON text starts like this, so an identifier never reads as a body.
				return Encoding.UTF8.GetBytes($"{member}:{identifier}");
			}
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			// Not JSON, which the receiver refuses, or a lone surrogate, where the body names the delivery: two identifiers
			// that differ only in it would read the same.
		}

		return body;
	}

	/// <summary>Reads a header that must be sent exactly once, with a value.</summary>
	/// <param name="headers">The headers.</param>
	/// <param name="name">The header name.</param>
	/// <param name="value">The value.</param>
	/// <returns><see langword="false"/> when the header is missing, empty or repeated: which value was signed would not be known.</returns>
	public static bool TryGetSingle(IHeaderDictionary headers, string name, [NotNullWhen(true)] out string? value)
	{
		StringValues values = headers[name];
		value = values.Count == 1 ? values[0] : null;
		return !string.IsNullOrEmpty(value);
	}

	/// <summary>Reads the <c>type</c> member of a JSON object, which several senders name their events by.</summary>
	/// <param name="body">The body, or part of it.</param>
	/// <returns>The text of <c>type</c>, or <see langword="null"/> when there is none.</returns>
	public static string? ReadType(JsonNode? body)
		=> body is JsonObject message && message["type"] is JsonValue type && type.TryGetValue(out string? text) ? text : null;

	/// <summary>Judges a time of sending in Unix seconds against the tolerance of a hook.</summary>
	/// <param name="timestamp">The text of the time, digits only.</param>
	/// <param name="request">The delivery, for the time of the server and the tolerance.</param>
	/// <returns><see langword="true"/> when the time is a number no further from now than the tolerance, either way.</returns>
	public static bool IsFresh(string timestamp, WorkflowWebhookRequest request)
		=> long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out long seconds)
			&& Math.Abs((double)(request.ReceivedAt.ToUnixTimeSeconds() - seconds)) <= request.Hook.Tolerance.TotalSeconds;

	/// <summary>Puts literal text before and after the body, which is what a sender signs.</summary>
	/// <param name="before">The text before the body.</param>
	/// <param name="body">The body.</param>
	/// <param name="after">The text after the body.</param>
	/// <returns>The signed content.</returns>
	public static byte[] Compose(string before, ReadOnlyMemory<byte> body, string after = "")
	{
		byte[] content = new byte[Encoding.UTF8.GetByteCount(before) + body.Length + Encoding.UTF8.GetByteCount(after)];
		int written = Encoding.UTF8.GetBytes(before, content);
		body.Span.CopyTo(content.AsSpan(written));
		_ = Encoding.UTF8.GetBytes(after, content.AsSpan(written + body.Length));
		return content;
	}

	/// <summary>Checks whether one of the signatures of a delivery is the HMAC of the content under one of the secrets.</summary>
	/// <param name="secrets">The secrets, each used as its UTF-8 text; one under 16 bytes matches nothing.</param>
	/// <param name="content">The signed content.</param>
	/// <param name="signatures">The candidate signatures, without any prefix.</param>
	/// <param name="algorithm">The hash function.</param>
	/// <param name="encoding">How a signature is written.</param>
	/// <returns><see langword="true"/> when one matches, compared in fixed time.</returns>
	public static bool Matches(
		IReadOnlyList<string> secrets,
		ReadOnlySpan<byte> content,
		IEnumerable<string> signatures,
		WorkflowWebhookHmacAlgorithm algorithm = WorkflowWebhookHmacAlgorithm.Sha256,
		WorkflowWebhookHmacEncoding encoding = WorkflowWebhookHmacEncoding.Hex)
	{
		List<byte[]> candidates = [.. signatures.Select(signature => Decode(signature, encoding)).OfType<byte[]>()];
		bool matched = false;
		foreach (string secret in secrets)
		{
			if (!IsLongEnough(secret))
			{
				continue;
			}

			byte[] key = Encoding.UTF8.GetBytes(secret);
			byte[] expected = algorithm switch
			{
				WorkflowWebhookHmacAlgorithm.Sha384 => HMACSHA384.HashData(key, content),
				WorkflowWebhookHmacAlgorithm.Sha512 => HMACSHA512.HashData(key, content),
				_ => HMACSHA256.HashData(key, content),
			};

			foreach (byte[] candidate in candidates)
			{
				matched |= CryptographicOperations.FixedTimeEquals(candidate, expected);
			}
		}

		return matched;
	}

	private static byte[]? Decode(string signature, WorkflowWebhookHmacEncoding encoding)
	{
		// The longest signature is a SHA-512, so anything longer is refused before it is decoded.
		if (signature.Length is 0 or > 2 * HMACSHA512.HashSizeInBytes)
		{
			return null;
		}

		if (encoding == WorkflowWebhookHmacEncoding.Base64)
		{
			Span<byte> decoded = stackalloc byte[2 * HMACSHA512.HashSizeInBytes];
			return Convert.TryFromBase64String(signature, decoded, out int length) ? decoded[..length].ToArray() : null;
		}

		byte[] bytes = new byte[signature.Length / 2];
		return Convert.FromHexString(signature, bytes, out _, out int written) == OperationStatus.Done && written == bytes.Length && signature.Length % 2 == 0
			? bytes
			: null;
	}
}
