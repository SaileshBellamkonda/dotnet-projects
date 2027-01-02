// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Net;
using System.Text;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.Connections.Internal;

/// <summary>Runs the steps of <see cref="IAzureOperationSteps"/>.</summary>
/// <param name="source">Where the connections are looked up.</param>
/// <param name="clients">Gives the client of a connection.</param>
/// <param name="redactor">Takes the secrets of a connection out of what a service sent.</param>
/// <param name="clock">The time that an HTTP date of <c>Retry-After</c> is measured from.</param>
/// <param name="meterFactory">Creates the meter of the step, or none.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal sealed class AzureOperationSteps(
	IConnectionSource source, IConnectionHttpClientProvider clients, IConnectionRedactor redactor, TimeProvider clock,
	IMeterFactory? meterFactory = null) : IAzureOperationSteps
{
	public const string IN_PROGRESS = "InProgress";

	public const string SUCCEEDED = "Succeeded";

	public const string FAILED = "Failed";

	public const string CANCELED = "Canceled";

	private const string STEP = "Connections/GetAzureOperation";

	// The state is kept in the history
	private const int MAX_BODY_CHARS = 32 * 1024;

	private const int MAX_ERROR_CHARS = 500;

	private const string METER = "step.connections_get_azure_operation";

	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	private static readonly TimeSpan _longestRetryAfter = TimeSpan.FromHours(1);

	/// <inheritdoc />
	public async Task<AzureOperationState> GetAzureOperationV1Async(
		GetAzureOperationRequest request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return await GuardAsync(request, context?.StepName ?? STEP, cancellationToken).ConfigureAwait(false);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure becomes a StepFailureException that holds no secret.")]
	private async Task<AzureOperationState> GuardAsync(GetAzureOperationRequest request, string stepName, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		UpDownCounter<long> active = _meter.CreateUpDownCounter<long>(METER + ".active");
		_meter.CreateCounter<long>(METER + ".runs").Add(1);
		active.Add(1);
		try
		{
			return await GetAsync(request, stepName, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			_meter.CreateCounter<long>(METER + ".failures").Add(1);
			throw exception switch
			{
				StepFailureException refused => refused,
				// Its message names the connection and the reason only. A refusal of the connection stays the same on every attempt.
				ConnectionException connection when connection.Reason is ConnectionFailureReason.UnknownConnection or ConnectionFailureReason.StepNotAllowed
					or ConnectionFailureReason.RequestRefused or ConnectionFailureReason.AddressBlocked or ConnectionFailureReason.UnknownAuthentication
					=> Refused(connection.Message),
				ConnectionException connection => new StepFailureException(connection.Message, connection),
				// A setting of the connection that cannot be used; the message names the setting and never its value
				InvalidOperationException => Refused(exception.Message),
				// Its message can quote the service
				HttpRequestException or IOException or InvalidDataException =>
					new StepFailureException($"{STEP} could not reach the connection '{request.ConnectionName}'.", (FailureDetails?)null),
				_ => new StepFailureException($"{STEP} failed with {exception.GetType().Name}.", (FailureDetails?)null),
			};
		}
		finally
		{
			active.Add(-1);
		}
	}

	private async Task<AzureOperationState> GetAsync(GetAzureOperationRequest request, string stepName, CancellationToken cancellationToken)
	{
		ConnectionDefinition connection = await source.GetForStepAsync(request.ConnectionName, stepName, cancellationToken).ConfigureAwait(false);

		// The connection of an http type is open to every step, so this one asks for a list of those that may use it
		if (connection.AllowedSteps.Count == 0)
		{
			throw Refused($"{STEP} needs a connection that lists its AllowedSteps, which '{connection.Name}' does not.");
		}

		// The body of a GET can be returned, so without path prefixes the step would read all that the identity of the connection can
		IReadOnlyList<string> prefixes = connection.GetList("Limits:AllowedPathPrefixes");
		if (prefixes.Count == 0 || prefixes.Any(static prefix => prefix.Trim('/').Length == 0))
		{
			throw Refused($"{STEP} needs a connection whose 'Limits:AllowedPathPrefixes' name the paths it may read, which '{connection.Name}' does not.");
		}

		HttpClient client = await clients.GetClientAsync(connection.Name, stepName, cancellationToken).ConfigureAwait(false);
		using HttpRequestMessage message = new(HttpMethod.Get, Address(connection.Name, client.BaseAddress!, request.OperationUrl));
		using HttpResponseMessage response = await client.SendAsync(message, cancellationToken).ConfigureAwait(false);
		string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
		IConnectionRedaction redaction = await redactor.CreateAsync(connection, message, cancellationToken).ConfigureAwait(false);
		return Read(request, response, body, redaction);
	}

	private static StepFailureException Refused(string message) =>
		new(message, new FailureDetails(nameof(StepFailureException), message, isNonRetriable: true));

	// The address of the operation is the service's word, so it has to stay on the origin and below the base path of the connection
	private static Uri Address(string connectionName, Uri baseAddress, string operationUrl)
	{
		if (!Uri.TryCreate(operationUrl, UriKind.Absolute, out Uri? address)
			|| address.UserInfo.Length > 0
			|| Uri.Compare(address, baseAddress, UriComponents.SchemeAndServer, UriFormat.UriEscaped, StringComparison.OrdinalIgnoreCase) != 0)
		{
			throw Refused($"{STEP}: the operation address does not have the origin of the connection '{connectionName}'.");
		}

		string directory = baseAddress.AbsolutePath.EndsWith('/') ? baseAddress.AbsolutePath : baseAddress.AbsolutePath + "/";
		string path = address.GetComponents(UriComponents.PathAndQuery, UriFormat.UriEscaped);
		return path.StartsWith(directory, StringComparison.Ordinal)
			? ConnectionRequestUri.Create(connectionName, baseAddress, path[directory.Length..])
			: throw Refused($"{STEP}: the operation address is not below the base address of the connection '{connectionName}'.");
	}

	private AzureOperationState Read(GetAzureOperationRequest request, HttpResponseMessage response, string body, IConnectionRedaction redaction)
	{
		int status = (int)response.StatusCode;
		TimeSpan? retryAfter = RetryAfter(response);

		// Location: 202 while it runs, then the answer of the operation itself. Azure-AsyncOperation: 200 with a status in the body.
		if (request.FromLocation)
		{
			if (response.StatusCode == HttpStatusCode.Accepted)
			{
				return new AzureOperationState { Status = IN_PROGRESS, RetryAfter = retryAfter };
			}

			if (response.IsSuccessStatusCode)
			{
				return Finished(SUCCEEDED, error: null, request.IncludeBody ? body : null, redaction);
			}

			if (status is >= 400 and not (401 or 403 or 404 or 408 or 429 or 502 or 503 or 504))
			{
				using JsonDocument? failure = Parse(body);
				return Finished(FAILED, ErrorOf(failure) ?? $"status {status}", request.IncludeBody ? body : null, redaction);
			}

			throw NoState(status, body, redaction);
		}

		if (!response.IsSuccessStatusCode)
		{
			throw NoState(status, body, redaction);
		}

		using JsonDocument? document = Parse(body);
		if (document?.RootElement is not { ValueKind: JsonValueKind.Object } root
			|| !root.TryGetProperty("status", out JsonElement named)
			|| named.ValueKind != JsonValueKind.String)
		{
			throw NoState(status, body, redaction);
		}

		// Every other value of a service is one of an operation that still runs
		string value = named.GetString()!;
		string? final = new[] { SUCCEEDED, FAILED, CANCELED }.FirstOrDefault(state => state.Equals(value, StringComparison.OrdinalIgnoreCase));
		return final is null
			? new AzureOperationState { Status = IN_PROGRESS, RetryAfter = retryAfter }
			: Finished(final, ErrorOf(document), request.IncludeBody ? body : null, redaction);
	}

	// Redacted before it is cut, so that half a secret does not survive
	private static AzureOperationState Finished(string status, string? error, string? body, IConnectionRedaction redaction)
	{
		string text = body is null ? string.Empty : redaction.Redact(body);
		return new AzureOperationState
		{
			Status = status,
			Error = error is null ? null : Cut(redaction.Redact(error), MAX_ERROR_CHARS),
			Body = text.Length == 0 ? null : Cut(text, MAX_BODY_CHARS),
			Truncated = text.Length > MAX_BODY_CHARS,
		};
	}

	// The body can be any resource, so only the code and message of an error are quoted, and nothing of a refused login. 404 can be an operation
	// that is not visible yet.
	private static StepFailureException NoState(int status, string body, IConnectionRedaction redaction)
	{
		using JsonDocument? document = Parse(body);
		string message = status is 401 or 403 || ErrorOf(document) is not { } error
			? $"{STEP}: no state, status {status}."
			: $"{STEP}: no state, status {status}: {Cut(redaction.Redact(error), MAX_ERROR_CHARS)}";
		bool final = status is >= 300 and < 500 and not (404 or 408 or 429);
		return final ? Refused(message) : new StepFailureException(message, (FailureDetails?)null);
	}

	private static JsonDocument? Parse(string body)
	{
		try
		{
			return JsonDocument.Parse(body);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static string? ErrorOf(JsonDocument? document)
	{
		if (document?.RootElement is not { ValueKind: JsonValueKind.Object } root
			|| !root.TryGetProperty("error", out JsonElement error)
			|| error.ValueKind != JsonValueKind.Object)
		{
			return null;
		}

		StringBuilder text = new();
		foreach (string name in (string[])["code", "message"])
		{
			if (error.TryGetProperty(name, out JsonElement part) && part.ValueKind == JsonValueKind.String)
			{
				_ = text.Append(text.Length == 0 ? string.Empty : ": ").Append(part.GetString());
			}
		}

		return text.Length == 0 ? null : text.ToString();
	}

	private TimeSpan? RetryAfter(HttpResponseMessage response)
	{
		TimeSpan? asked = response.Headers.RetryAfter is { } header ? header.Delta ?? (header.Date - clock.GetUtcNow()) : null;
		return asked is { } delay && delay > TimeSpan.Zero
			? TimeSpan.FromTicks(Math.Clamp(delay.Ticks, TimeSpan.TicksPerSecond, _longestRetryAfter.Ticks))
			: null;
	}

	private static string Cut(string text, int length)
	{
		if (text.Length <= length)
		{
			return text;
		}

		return text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];
	}
}
