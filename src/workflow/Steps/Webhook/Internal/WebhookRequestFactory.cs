// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

using GoldBull.Utils.Webhooks;

namespace GoldBull.Workflow.Steps.Webhook.Internal;

/// <summary>Builds and signs the request of <c>Webhook/Send</c>, and refuses what may not be sent.</summary>
/// <remarks>No message of this class quotes a value of the input or a secret, since a failure is kept in the history.</remarks>
internal static class WebhookRequestFactory
{
	// The common names of credential headers, and what the connection or the client sets.
	private static readonly HashSet<string> FORBIDDEN_HEADERS = new(StringComparer.OrdinalIgnoreCase)
	{
		"Authorization", "Proxy-Authorization", "Authentication", "Cookie", "Cookie2", "X-Api-Key", "Api-Key", "ApiKey", "X-Api-Token", "X-Auth-Token",
		"X-Access-Token", "Private-Token", "X-Gitlab-Token", "X-Vault-Token", "X-Amz-Security-Token", "X-Goog-Api-Key", "Ocp-Apim-Subscription-Key",
		"Host", "Transfer-Encoding", "Connection", "Proxy-Connection", "Keep-Alive", "Upgrade", "TE", "Trailer", "Expect",
		// What the step sets itself
		"Webhook-Id", "Webhook-Timestamp", "Webhook-Signature", "X-Hub-Signature", "X-Hub-Signature-256", "X-GitHub-Event", "X-GitHub-Delivery",
	};

	// The characters of a header name, as RFC 9110 section 5.6.2 lists them.
	private static readonly SearchValues<char> TOKEN_CHARACTERS =
		SearchValues.Create("!#$%&'*+-.^_`|~0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

	/// <summary>Checks the message identifier and the event type, and writes the bytes of the body.</summary>
	/// <param name="request">The input of the step.</param>
	/// <returns>The bytes that are signed and sent.</returns>
	/// <exception cref="ArgumentException">The identifier, the event type, the body or the signing form cannot be used.</exception>
	public static byte[] Body(WebhookSendRequestV1 request)
	{
		if (!Enum.IsDefined(request.Signing))
		{
			throw new ArgumentException("Signing is not a known signing form.", nameof(request));
		}

		// Visible ASCII: a receiver trims blanks at the ends of a header, which would change what was signed.
		if (string.IsNullOrEmpty(request.MessageId) || request.MessageId.AsSpan().ContainsAnyExceptInRange('!', '~'))
		{
			throw new ArgumentException("MessageId is required and holds visible ASCII characters only.", nameof(request));
		}

		if (request.Signing == WebhookSigning.StandardWebhooks && request.MessageId.Contains('.', StringComparison.Ordinal))
		{
			throw new ArgumentException("MessageId must not hold a full stop with StandardWebhooks signing.", nameof(request));
		}

		if (request.EventType is { } type && (string.IsNullOrWhiteSpace(type) || !IsHeaderText(type)))
		{
			throw new ArgumentException("EventType must not be blank and holds printable ASCII characters only.", nameof(request));
		}

		JsonNode body = request.Body ?? throw new ArgumentException("Body is required.", nameof(request));
		if (request.EventType is not null && request.Signing != WebhookSigning.GitHub)
		{
			body = WithType(body, request.EventType);
		}

		return Encoding.UTF8.GetBytes(body.ToJsonString());
	}

	/// <summary>Builds the message of a request, with its headers and its body, not yet signed.</summary>
	/// <param name="address">The address, built by <see cref="ConnectionRequestUri"/>.</param>
	/// <param name="request">The input of the step.</param>
	/// <param name="body">The bytes of <see cref="Body"/>.</param>
	/// <returns>The message, which owns the content.</returns>
	/// <exception cref="ArgumentException">A header cannot be used.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The message disposes its content.")]
	public static HttpRequestMessage Create(Uri address, WebhookSendRequestV1 request, byte[] body)
	{
		HttpRequestMessage message = new(HttpMethod.Post, address) { Content = new ByteArrayContent(body) };
		try
		{
			message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
			foreach ((string name, string value) in request.Headers ?? new Dictionary<string, string>())
			{
				AddHeader(message.Headers, name, value);
			}

			return message;
		}
		catch
		{
			message.Dispose();
			throw;
		}
	}

	/// <summary>Adds the headers that name the message and sign its body.</summary>
	/// <param name="message">The message of <see cref="Create"/>.</param>
	/// <param name="request">The input of the step.</param>
	/// <param name="body">The bytes that the message sends.</param>
	/// <param name="secret">The signing secret, or <see langword="null"/> with <see cref="WebhookSigning.None"/>.</param>
	/// <exception cref="InvalidOperationException">The secret is not a key of the Standard Webhooks specification.</exception>
	public static void Sign(HttpRequestMessage message, WebhookSendRequestV1 request, byte[] body, string? secret)
	{
		HttpRequestHeaders headers = message.Headers;
		if (request.Signing == WebhookSigning.GitHub)
		{
			headers.Add("X-GitHub-Delivery", request.MessageId);
			if (request.EventType is not null)
			{
				headers.Add("X-GitHub-Event", request.EventType);
			}

			byte[] key = Encoding.UTF8.GetBytes(secret!);
			headers.Add("X-Hub-Signature-256", "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(key, body)));
			CryptographicOperations.ZeroMemory(key);
			return;
		}

		headers.TryAddWithoutValidation("webhook-id", request.MessageId);
		if (request.Signing == WebhookSigning.None)
		{
			return;
		}

		long timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		string signature;
		try
		{
			signature = StandardWebhookSignature.Sign(secret!, request.MessageId, timestamp, body);
		}
		catch (FormatException)
		{
			throw new InvalidOperationException("The SigningSecret of the connection is not a Base64 key, as StandardWebhooks signing needs.");
		}

		headers.Add("webhook-timestamp", timestamp.ToString(CultureInfo.InvariantCulture));
		headers.Add("webhook-signature", signature);
	}

	// Standard Webhooks names the event in the "type" member of the body, and no header carries it.
	private static JsonObject WithType(JsonNode body, string type)
	{
		if (body.DeepClone() is not JsonObject members)
		{
			throw new ArgumentException("EventType needs a Body that is a JSON object, unless the signing form is GitHub.", nameof(body));
		}

		if (!members.TryGetPropertyValue("type", out JsonNode? present))
		{
			members["type"] = type;
		}
		else if (!JsonNode.DeepEquals(present, JsonValue.Create(type)))
		{
			throw new ArgumentException("The 'type' member of Body differs from EventType.", nameof(type));
		}

		return members;
	}

	private static void AddHeader(HttpRequestHeaders headers, string name, string value)
	{
		if (name.Length == 0 || name.AsSpan().ContainsAnyExcept(TOKEN_CHARACTERS))
		{
			throw new ArgumentException("A header name is not valid.", nameof(name));
		}

		// Some servers read an underscore as a dash.
		string dashed = name.Replace('_', '-');
		if (FORBIDDEN_HEADERS.Contains(dashed) || dashed.StartsWith("Content-", StringComparison.OrdinalIgnoreCase))
		{
			throw new ArgumentException("A header that carries a credential or a signature, or that the connection or the body sets, cannot be given.", nameof(name));
		}

		if (value is null || !IsHeaderText(value) || !headers.TryAddWithoutValidation(name, value))
		{
			throw new ArgumentException("A header value is not valid.", nameof(value));
		}
	}

	private static bool IsHeaderText(string text) => text.All(static character => character is '\t' or (>= ' ' and <= '~'));
}
