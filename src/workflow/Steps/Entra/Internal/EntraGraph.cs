// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.Entra.Internal;

/// <summary>An answer of Microsoft Graph, with what takes the secrets out of its text.</summary>
internal sealed record EntraAnswer(HttpStatusCode Status, byte[] Body, IConnectionRedaction Redaction, string? RequestId, TimeSpan? RetryAfter)
{
	public bool Succeeded => (int)Status is >= 200 and < 300;
}

/// <summary>The calls of one step through its connection.</summary>
internal sealed class EntraGraph(string step, ConnectionDefinition connection, HttpClient client, IConnectionRedactor redactor)
{
	private const long MAX_RESPONSE_BYTES = 4 * 1024 * 1024;
	private const int MAX_TEXT_LENGTH = 200;

	/// <summary>Gets the address of the connection, with a slash at its end.</summary>
	public string Base { get; } = client.BaseAddress!.AbsoluteUri.EndsWith('/') ? client.BaseAddress.AbsoluteUri : client.BaseAddress.AbsoluteUri + "/";

	public async Task<EntraAnswer> SendAsync(HttpMethod method, string path, byte[]? body, CancellationToken cancellationToken)
	{
		using HttpRequestMessage request = new(method, ConnectionRequestUri.Create(connection.Name, client.BaseAddress!, path));
		if (body is not null)
		{
			request.Content = new ByteArrayContent(body);
			request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json", "utf-8");
		}

		request.Options.Set(ConnectionRequestOptions.MaxResponseBytes, MAX_RESPONSE_BYTES);
		if (method != HttpMethod.Get)
		{
			// A write is sent again only when the service refused it for its rate
			request.Options.Set(ConnectionRequestOptions.RetryMode, ConnectionRetryMode.RateLimitOnly);
		}

		try
		{
			using HttpResponseMessage response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
			byte[] content = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
			IConnectionRedaction redaction = await redactor.CreateAsync(connection, request, cancellationToken).ConfigureAwait(false);
			string? requestId = response.Headers.TryGetValues("request-id", out IEnumerable<string>? values) ? values.FirstOrDefault() : null;
			return new EntraAnswer(response.StatusCode, content, redaction, requestId, response.Headers.RetryAfter?.Delta);
		}
		catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException
			|| (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			// The exception of the client is not kept: its message can quote the service
			throw new ConnectionException(
				connection.Name, exception is OperationCanceledException ? ConnectionFailureReason.Timeout : ConnectionFailureReason.Unreachable);
		}
	}

	/// <summary>Makes the failure of an answer. The text of the service is redacted before it is cut.</summary>
	/// <param name="answer">The answer.</param>
	/// <param name="also">A value this step sent that must not come back, or <see langword="null"/>.</param>
	/// <returns>The failure.</returns>
	public StepFailureException Failure(EntraAnswer answer, string? also = null)
	{
		string Clean(string text)
		{
			string redacted = answer.Redaction.Redact(also is null ? text : text.Replace(also, "[redacted]", StringComparison.Ordinal));
			return redacted.Length <= MAX_TEXT_LENGTH
				? redacted
				: redacted[..(char.IsHighSurrogate(redacted[MAX_TEXT_LENGTH - 1]) ? MAX_TEXT_LENGTH - 1 : MAX_TEXT_LENGTH)];
		}

		string message = string.Create(
			CultureInfo.InvariantCulture, $"{step} through the connection '{connection.Name}' was refused with status {(int)answer.Status}");
		if (Said(answer.Body) is { Length: > 0 } said)
		{
			message += ": " + Clean(said);
		}

		if (answer.RequestId is { Length: > 0 } id)
		{
			message += $" (request-id {Clean(id)})";
		}

		if (answer.Status is not (HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable) || answer.RetryAfter is not { } delay)
		{
			return new StepFailureException(message, (FailureDetails?)null);
		}

		string seconds = ((long)Math.Ceiling(delay.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
		return new StepFailureException(message, new FailureDetails(
			typeof(StepFailureException).FullName!,
			message,
			properties: new Dictionary<string, string>(StringComparer.Ordinal) { [WorkflowFailureProperties.RETRY_AFTER_SECONDS] = seconds },
			category: FailureCategory.Transient));
	}

	/// <summary>Reads the object of an answer that succeeded.</summary>
	public JsonElement Object(EntraAnswer answer)
	{
		try
		{
			using JsonDocument document = JsonDocument.Parse(answer.Body);
			if (document.RootElement.ValueKind == JsonValueKind.Object)
			{
				return document.RootElement.Clone();
			}
		}
		catch (JsonException)
		{
			// Refused below, without the text
		}

		throw new StepFailureException($"{step} through the connection '{connection.Name}' got an answer without its result.", (FailureDetails?)null);
	}

	/// <summary>Turns the link to a next page into a path below the address; a link to anywhere else is refused.</summary>
	public string NextPath(string link)
		=> link.StartsWith(Base, StringComparison.OrdinalIgnoreCase)
			? link[Base.Length..]
			: throw new StepFailureException($"{step}: the link to the next page leads away from the address of the connection.", (FailureDetails?)null);

	private static string? Said(byte[] body)
	{
		try
		{
			using JsonDocument document = JsonDocument.Parse(body);
			if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("error", out JsonElement error)
				|| error.ValueKind != JsonValueKind.Object)
			{
				return null;
			}

			string?[] parts = [Text(error, "code"), Text(error, "message")];
			return string.Join(": ", parts.Where(static part => !string.IsNullOrEmpty(part)));
		}
		catch (JsonException)
		{
			return null;
		}

		static string? Text(JsonElement element, string name)
			=> element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
	}
}
