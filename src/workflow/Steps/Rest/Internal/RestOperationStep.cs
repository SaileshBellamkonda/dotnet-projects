// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.Connections;
using GoldBull.Json.JmesPath;
using GoldBull.Json.Schema;

namespace GoldBull.Workflow.Steps.Rest.Internal;

/// <summary>The operation that a step runs.</summary>
internal sealed record RestStepTarget(string Connector, string ConnectionType, string Operation, RestOperationDefinition Definition);

/// <summary>The connection services a step needs.</summary>
internal sealed record RestStepServices(IConnectionSource Source, IConnectionHttpClientProvider Clients, IConnectionPager Pager, IConnectionRedactor Redactor);

/// <summary>Runs one operation through a named connection. Its input is the array <c>[connection, arguments, idempotencyKey]</c>, the last optional.</summary>
/// <param name="services">The connection services.</param>
/// <param name="resolve">Gives the operation to run.</param>
/// <param name="connect">Gives the connection a step may use, or <see langword="null"/> for the rule of the connection alone.</param>
internal sealed partial class RestOperationStep(
	RestStepServices services,
	Func<StepRunContext, ValueTask<RestStepTarget>> resolve,
	Func<string, RestStepTarget, StepRunContext, ValueTask<ConnectionDefinition>>? connect = null) : StepDefinition
{
	private const int DEFAULT_RESPONSE_BYTES = 1024 * 1024;
	private const string RESULT_TOO_LARGE = "the result is larger than the response size setting of the connection.";

	public override async Task<string?> Run(StepRunContext context, string? input)
	{
		ArgumentNullException.ThrowIfNull(context);
		RestStepTarget target = await resolve(context).ConfigureAwait(false);
		RestCall call = new(target);
		(string name, JsonElement arguments, string? key) = ReadInput(call, context, input);

		ConnectionDefinition connection = await ConnectAsync(call, target, name, context).ConfigureAwait(false);
		if (!string.Equals(connection.Type, target.ConnectionType, StringComparison.OrdinalIgnoreCase))
		{
			throw call.Final($"the connection '{connection.Name}' is not of the type '{target.ConnectionType}'.");
		}

		RestRequest request = BuildRequest(call, target.Definition, arguments, key);
		CheckApiKeyNames(call, connection, target.Definition, key);
		CheckDelivery(call, context, target.Definition, request);

		return target.Definition.Paging is { } paging
			? await PageAsync(call, connection, context, target.Definition, paging, request).ConfigureAwait(false)
			: await SendAsync(call, connection, context, target.Definition, request).ConfigureAwait(false);
	}

	private static (string Connection, JsonElement Arguments, string? Key) ReadInput(RestCall call, StepRunContext context, string? input)
	{
		try
		{
			if (!string.IsNullOrWhiteSpace(input) && JsonNode.Parse(input) is JsonArray { Count: >= 1 and <= 3 } values)
			{
				string? connection = (string?)Read(context, values[0], typeof(string));
				// The value is not null and JsonElement is a struct.
				JsonElement arguments = values.Count > 1 && values[1] is not null ? (JsonElement)Read(context, values[1], typeof(JsonElement))! : JsonElement.Parse("{}");
				string? key = values.Count > 2 ? (string?)Read(context, values[2], typeof(string)) : null;
				if (connection is not null && arguments.ValueKind == JsonValueKind.Object)
				{
					return (connection, arguments, key);
				}
			}
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
		{
			// The message of the parser can quote the input.
		}

		throw call.Final("the input is a connection name, an object of arguments and, optionally, an idempotency key.");
	}

	private static object? Read(StepRunContext context, JsonNode? value, Type type) => context.PayloadSerializer.Deserialize(value?.ToJsonString(), type);

	private async Task<ConnectionDefinition> ConnectAsync(RestCall call, RestStepTarget target, string name, StepRunContext context)
	{
		try
		{
			return connect is null
				? await services.Source.GetForStepAsync(name, context.StepName, context.CancellationToken).ConfigureAwait(false)
				: await connect(name, target, context).ConfigureAwait(false);
		}
		catch (ConnectionException exception)
		{
			throw call.Final(exception.Message);
		}
	}

	private static RestRequest BuildRequest(RestCall call, RestOperationDefinition operation, JsonElement arguments, string? key)
	{
		if (operation.Input is { } input)
		{
			if (!JsonSchema.TryParse(input, out JsonSchema? schema, out _))
			{
				throw call.Final("the input schema of the operation is not supported.");
			}

			if (!schema.TryValidate(arguments, out JsonSchemaViolation? violation))
			{
				throw call.Final($"the arguments are refused at '{violation.Path}': {violation.Rule}");
			}
		}

		try
		{
			return RestRequest.Build(operation, arguments, key);
		}
		catch (ArgumentException exception)
		{
			throw call.Final(exception.Message);
		}
		catch (JmesPathException)
		{
			// The message of the engine can quote an argument.
			throw call.Final("the body expression of the operation failed on the arguments.");
		}
	}

	// The key of the connection is added by its authenticator; a definition that names the same header or parameter would compete with it.
	private static void CheckApiKeyNames(RestCall call, ConnectionDefinition connection, RestOperationDefinition operation, string? key)
	{
		if (connection.GetOptional("Auth:Header") is { Length: > 0 } header)
		{
			IEnumerable<string> headers = operation.Headers?.Keys ?? [];
			if (key is not null && operation.IdempotencyHeader is { } idempotency)
			{
				headers = headers.Append(idempotency);
			}

			// A proxy may read an underscore as a dash, as the connection's own check does.
			if (headers.Any(name => name.Replace('_', '-').Equals(header.Replace('_', '-'), StringComparison.OrdinalIgnoreCase)))
			{
				throw call.Final("the operation sets the header that the connection uses for its API key.");
			}
		}

		if (connection.GetOptional("Auth:QueryParameter") is { Length: > 0 } parameter)
		{
			IEnumerable<string> parameters = operation.Query?.Keys ?? [];
			if (operation.Paging?.Parameter is { } paged)
			{
				parameters = parameters.Append(paged);
			}

			if (parameters.Contains(parameter, StringComparer.OrdinalIgnoreCase))
			{
				throw call.Final("the operation sets the query parameter that the connection uses for its API key.");
			}
		}
	}

	private static bool Repeatable(RestOperationDefinition operation, RestRequest request)
		=> RestRequest.IsRead(operation.Method) || operation.Idempotent || request.IdempotencyKey is not null;

	// Past the worker's limit an earlier delivery may have sent the request, for example before the worker crashed.
	private static void CheckDelivery(RestCall call, StepRunContext context, RestOperationDefinition operation, RestRequest request)
	{
		if (context.MaxDeliveryAttempts > 0 && context.DeliveryCount > context.MaxDeliveryAttempts && !Repeatable(operation, request))
		{
			throw call.Final(string.Create(
				CultureInfo.InvariantCulture,
				$"nothing is sent: this is delivery {context.DeliveryCount} of the step, over the worker's limit of {context.MaxDeliveryAttempts}, and the service cannot recognise a repeat of this write. An earlier delivery may have sent it."));
		}
	}

	private static bool IsSuccess(int status) => status is >= 200 and < 300;

	private static int ResponseBytes(ConnectionDefinition connection)
		=> int.TryParse(connection.GetOptional("MaxResponseBytes"), NumberStyles.None, CultureInfo.InvariantCulture, out int bytes) && bytes > 0
			? bytes
			: DEFAULT_RESPONSE_BYTES;

	// The narrowest entry that holds the status; entries never cross each other.
	private static RestErrorMapping? Mapping(RestOperationDefinition operation, int status)
	{
		RestErrorMapping? found = null;
		int width = int.MaxValue;
		foreach ((string range, RestErrorMapping mapping) in operation.Errors ?? new Dictionary<string, RestErrorMapping>())
		{
			string[] ends = range.Split('-');
			int from = int.Parse(ends[0], CultureInfo.InvariantCulture);
			int to = int.Parse(ends[^1], CultureInfo.InvariantCulture);
			if (status >= from && status <= to && to - from < width)
			{
				found = mapping;
				width = to - from;
			}
		}

		return found;
	}

	private static Exception Failed(RestCall call, int status, RestErrorMapping? mapping, string? message)
	{
		bool transient = mapping is null ? status is 408 or 429 or (>= 500 and < 600) : mapping.Outcome == RestErrorOutcome.Retry;
		string reason = message is null ? "the service refused the call." : $"the service refused the call: {message}";
		return transient ? call.Transient(reason, status) : call.Final(reason, status);
	}

	private static string Finish(RestCall call, int cap, int status, JsonNode? body, int pages, bool truncated)
	{
		string result = RestAnswer.Result(status, body, pages, truncated);

		// Failed whole, not cut: a cut document is no document.
		return Encoding.UTF8.GetByteCount(result) <= cap ? result : throw call.Final(RESULT_TOO_LARGE, status);
	}

	private static JsonNode? Select(RestOperationDefinition operation, int status, JsonObject headers, JsonNode? body)
	{
		if (operation.Output?.Select is not { } select)
		{
			return body;
		}

		JsonObject document = new() { ["status"] = status, ["headers"] = headers, ["body"] = body };
		return RestExpressions.Engine.Parse(select).Evaluate((JsonNode)document)?.DeepClone();
	}

	private async Task<string> SendAsync(
		RestCall call, ConnectionDefinition connection, StepRunContext context, RestOperationDefinition operation, RestRequest request)
	{
		CancellationToken cancellationToken = context.CancellationToken;
		HttpClient client;
		Uri address;
		try
		{
			client = await services.Clients.GetClientAsync(connection.Name, context.StepName, cancellationToken).ConfigureAwait(false);
			// The connection provider always sets the base address.
			address = ConnectionRequestUri.Create(connection.Name, client.BaseAddress!, request.PathAndQuery);
		}
		catch (ConnectionException exception)
		{
			throw call.Final(exception.Message);
		}

		using HttpRequestMessage message = request.CreateMessage(HttpMethod.Parse(operation.Method), address);
		bool repeatable = Repeatable(operation, request);
		int cap = ResponseBytes(connection);
		int? status = null;
		try
		{
			HttpResponseMessage response;
			try
			{
				response = await client.SendAsync(message, cancellationToken).ConfigureAwait(false);
			}
			catch (ConnectionException refused) when (refused.Reason == ConnectionFailureReason.ResponseTooLarge && refused.StatusCode is int code && !IsSuccess(code))
			{
				// The body of a failure that is over the limit is not read; the status still says what it means.
				status = code;
				RestErrorMapping? mapped = Mapping(operation, code);
				return mapped?.Outcome == RestErrorOutcome.Empty ? Finish(call, cap, code, null, 1, truncated: false) : throw Failed(call, code, mapped, message: null);
			}

			using (response)
			{
				int answered = (int)response.StatusCode;
				status = answered;
				RestErrorMapping? mapping = Mapping(operation, answered);
				if (mapping?.Outcome == RestErrorOutcome.Empty)
				{
					return Finish(call, cap, answered, null, 1, truncated: false);
				}

				byte[] bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
				if (bytes.Length > cap)
				{
					throw call.Final(RESULT_TOO_LARGE, answered);
				}

				IConnectionRedaction redaction = await services.Redactor.CreateAsync(connection, message, cancellationToken).ConfigureAwait(false);
				JsonNode? body = RestAnswer.Body(bytes, response.Content.Headers.ContentType, redaction);
				if (mapping is null && response.IsSuccessStatusCode)
				{
					return Finish(call, cap, answered, Select(operation, answered, RestAnswer.Headers(response, redaction), body), 1, truncated: false);
				}

				throw Failed(call, answered, mapping, RestAnswer.ServiceMessage(mapping?.Message, body));
			}
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			Exception failure = call.AfterSend(exception, status, repeatable, cancellationToken);
			if (ReferenceEquals(failure, exception))
			{
				throw;
			}

			throw failure;
		}
	}
}
