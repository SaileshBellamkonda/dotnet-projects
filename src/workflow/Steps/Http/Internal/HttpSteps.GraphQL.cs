// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Http.Internal;

/// <summary>The step that posts a GraphQL operation and reads its answer.</summary>
internal sealed partial class HttpSteps
{
	// Deeper than this and the history could not write the result, which wraps the answer
	private const int MAX_GRAPHQL_DEPTH = 60;

	// Each error is an object with three members in the history, so an answer of many tiny ones would be many times its size there
	private const int MAX_GRAPHQL_ERRORS = 1_000;

	/// <inheritdoc />
	public Task<HttpGraphQLResultV1> GraphQLV1Async(HttpGraphQLRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Http/GraphQL", "http_graphql", () => GraphQLAsync(request, context?.StepName, cancellationToken), cancellationToken);
	}

	private async Task<HttpGraphQLResultV1> GraphQLAsync(HttpGraphQLRequestV1 request, string? stepName, CancellationToken cancellationToken)
	{
		HttpRequestFactory.CheckLimits(request.Timeout, request.MaxResponseBytes, request.IdempotencyKey);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Query);

		(ConnectionDefinition connection, HttpClient client, Uri address) =
			await ConnectAsync(request.Connection, HttpRequestFactory.PathAndQuery(request.Path, query: null), stepName, cancellationToken).ConfigureAwait(false);

		using HttpRequestMessage message = HttpRequestFactory.Create(HttpMethod.Post, address, request.Headers);
		HttpRequestFactory.SetOptions(message, request.IdempotencyKey, request.Timeout, request.MaxResponseBytes);
		if (!message.Headers.NonValidated.Contains("Accept"))
		{
			message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/graphql-response+json"));
			message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
		}

		message.Content = HttpRequestFactory.Text(Operation(request), "application/json; charset=utf-8");

		// Errors can come with any status, so the answer is read before the status is judged
		return await AnswerAsync(
			"Http/GraphQL", client, connection, message, failOnError: true, readErrorBody: true,
			(response, body, redaction) => ReadGraphQL(request, connection, response, body, redaction), cancellationToken).ConfigureAwait(false);
	}

	private static string Operation(HttpGraphQLRequestV1 request)
	{
		JsonObject operation = new() { ["query"] = request.Query };
		if (request.Variables is not null)
		{
			operation["variables"] = request.Variables.DeepClone();
		}

		if (request.OperationName is not null)
		{
			operation["operationName"] = request.OperationName;
		}

		return operation.ToJsonString();
	}

	private static HttpGraphQLResultV1 ReadGraphQL(
		HttpGraphQLRequestV1 request, ConnectionDefinition connection, HttpResponseMessage response, byte[] body, IConnectionRedaction redaction)
	{
		HttpGraphQLResultV1? result = TryReadGraphQL(connection, response, body, redaction);
		if (!response.IsSuccessStatusCode && result is not { Errors.Count: > 0 })
		{
			throw ErrorAnswer(connection, response);
		}

		if (result is null)
		{
			throw Refused($"Http/GraphQL: the answer of the connection '{connection.Name}' is no GraphQL answer (status {(int)response.StatusCode}).");
		}

		if (result.Errors.Count > 0 && !request.AllowErrors)
		{
			// Redacted as it was read, so the cut cannot keep half of a secret
			throw Refused(
				$"Http/GraphQL: the service of the connection '{connection.Name}' answered with {result.Errors.Count} error(s) "
				+ $"(status {result.StatusCode}): {Cut(result.Errors[0].Message)}");
		}

		return result.Errors.Count > MAX_GRAPHQL_ERRORS
			? throw new ConnectionException(connection.Name, ConnectionFailureReason.ResponseTooLarge) { StatusCode = result.StatusCode }
			: result;
	}

	// The structure is read from the answer as it came, and each part is redacted, so that a redaction cannot hide the errors
	private static HttpGraphQLResultV1? TryReadGraphQL(
		ConnectionDefinition connection, HttpResponseMessage response, byte[] body, IConnectionRedaction redaction)
	{
		try
		{
			using JsonDocument document = JsonDocument.Parse(HttpResultReader.WithoutPreamble(body), new JsonDocumentOptions { MaxDepth = MAX_GRAPHQL_DEPTH });
			JsonElement root = document.RootElement;
			if (root.ValueKind != JsonValueKind.Object)
			{
				return null;
			}

			bool hasData = root.TryGetProperty("data", out JsonElement data);
			List<HttpGraphQLErrorV1> errors = [];
			if (root.TryGetProperty("errors", out JsonElement list) && list.ValueKind != JsonValueKind.Null)
			{
				if (list.ValueKind != JsonValueKind.Array)
				{
					return null;
				}

				errors.AddRange(list.EnumerateArray().Select(error => Error(error, redaction)));
			}

			return !hasData && errors.Count == 0
				? null
				: new HttpGraphQLResultV1(
					(int)response.StatusCode,
					HttpResultReader.Headers(response, connection, redaction),
					hasData ? HttpResultReader.Redact(data, redaction) : null,
					errors);
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			// Not JSON, or a string that is no text
			return null;
		}
	}

	private static HttpGraphQLErrorV1 Error(JsonElement error, IConnectionRedaction redaction)
	{
		if (error.ValueKind != JsonValueKind.Object)
		{
			return new HttpGraphQLErrorV1(string.Empty);
		}

		string message = error.TryGetProperty("message", out JsonElement text) && text.ValueKind == JsonValueKind.String
			? redaction.Redact(text.GetString()!)
			: string.Empty;
		return new HttpGraphQLErrorV1(
			message,
			error.TryGetProperty("path", out JsonElement path) ? HttpResultReader.Redact(path, redaction) : null,
			error.TryGetProperty("extensions", out JsonElement extensions) ? HttpResultReader.Redact(extensions, redaction) : null);
	}
}
