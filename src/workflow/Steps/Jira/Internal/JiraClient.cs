// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>Sends the requests of the Jira steps through named connections and reads what Jira answers.</summary>
/// <param name="source">Reads the connections.</param>
/// <param name="clients">Gives the client of a connection.</param>
/// <param name="redactor">Takes the secrets of a connection out of what Jira sends back.</param>
/// <param name="clock">Says how long a refusal for the rate asks to wait.</param>
/// <param name="logger">The log of failed calls, or <see langword="null"/> for none.</param>
/// <remarks>
/// A write is repeated by the connection only when Jira refuses it for its rate. Every text of an answer that leaves this class or a
/// <see cref="JiraReply{T}"/> has been redacted, and redacted before it was cut.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed partial class JiraClient(
	IConnectionSource source,
	IConnectionHttpClientProvider clients,
	IConnectionRedactor redactor,
	TimeProvider clock,
	ILogger? logger)
{
	private const string JSON_MEDIA_TYPE = "application/json";

	// Names the limit that a request was refused for
	private const string REASON_HEADER = "RateLimit-Reason";

	private readonly JiraRateLimitHintParser _limits = new();

	/// <summary>Reads one resource.</summary>
	/// <typeparam name="TReply">The type of the answer.</typeparam>
	/// <param name="call">The call.</param>
	/// <param name="path">The path below the base address of the connection, with every value escaped.</param>
	/// <param name="replyType">The JSON metadata of the answer.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer.</returns>
	/// <exception cref="StepFailureException">The call cannot be made or has no usable answer.</exception>
	public async Task<JiraReply<TReply>> GetAsync<TReply>(
		JiraCall call, string path, JsonTypeInfo<TReply> replyType, CancellationToken cancellationToken)
		where TReply : class
	{
		Answer answer = await ExchangeAsync(call, HttpMethod.Get, path, content: null, cancellationToken).ConfigureAwait(false);
		return new JiraReply<TReply>(Read(answer.Body, replyType) ?? throw NoResult(call), answer.Redaction, answer.BaseAddress);
	}

	/// <summary>Changes something.</summary>
	/// <typeparam name="TBody">The type of the body.</typeparam>
	/// <typeparam name="TReply">The type of the answer.</typeparam>
	/// <param name="call">The call.</param>
	/// <param name="method">The method of the request.</param>
	/// <param name="path">The path below the base address of the connection, with every value escaped.</param>
	/// <param name="body">The body.</param>
	/// <param name="bodyType">The JSON metadata of the body.</param>
	/// <param name="replyType">The JSON metadata of the answer.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer, whose body is <see langword="null"/> when Jira sends none.</returns>
	/// <exception cref="StepFailureException">The call cannot be made or has no usable answer.</exception>
	public async Task<JiraReply<TReply?>> SendAsync<TBody, TReply>(
		JiraCall call, HttpMethod method, string path, TBody body, JsonTypeInfo<TBody> bodyType, JsonTypeInfo<TReply> replyType,
		CancellationToken cancellationToken)
		where TReply : class
	{
		using ByteArrayContent content = new(JsonSerializer.SerializeToUtf8Bytes(body, bodyType));
		content.Headers.ContentType = new MediaTypeHeaderValue(JSON_MEDIA_TYPE, "utf-8");

		Answer answer = await ExchangeAsync(call, method, path, content, cancellationToken).ConfigureAwait(false);
		return new JiraReply<TReply?>(
			answer.Body.Length == 0 ? null : Read(answer.Body, replyType) ?? throw NoResult(call), answer.Redaction, answer.BaseAddress);
	}

	/// <summary>The failure of an answer that does not hold what was asked for.</summary>
	/// <param name="call">The call.</param>
	/// <returns>The failure, which quotes nothing of the answer.</returns>
	public static StepFailureException NoResult(JiraCall call)
		=> new($"{call.Step} through the connection '{call.Connection}' got an answer without its result.", (FailureDetails?)null);

	private async Task<Answer> ExchangeAsync(
		JiraCall call, HttpMethod method, string path, HttpContent? content, CancellationToken cancellationToken)
	{
		try
		{
			ConnectionDefinition connection = await source.GetForStepAsync(call.Connection, call.StepName, cancellationToken).ConfigureAwait(false);
			HttpClient client = await clients.GetClientAsync(connection.Name, call.StepName, cancellationToken).ConfigureAwait(false);
			using HttpRequestMessage request = new(method, ConnectionRequestUri.Create(connection.Name, client.BaseAddress!, path))
			{
				Content = content,
			};
			JiraRequestHeaders.Add(request);
			if (method != HttpMethod.Get)
			{
				// A write is sent again only when Jira refused it for its rate
				request.Options.Set(ConnectionRequestOptions.RetryMode, ConnectionRetryMode.RateLimitOnly);
			}

			return await SendRequestAsync(call, connection, client, request, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is ConnectionException or ArgumentException or InvalidOperationException)
		{
			// These are written here or by the connection and quote nothing of the service
			throw new StepFailureException(exception.Message, exception);
		}
	}

	private async Task<Answer> SendRequestAsync(
		JiraCall call, ConnectionDefinition connection, HttpClient client, HttpRequestMessage request,
		CancellationToken cancellationToken)
	{
		try
		{
			using HttpResponseMessage response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
			byte[] body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
			IConnectionRedaction redaction = await redactor.CreateAsync(connection, request, cancellationToken).ConfigureAwait(false);

			return response.IsSuccessStatusCode && !JiraRequestHeaders.NotSignedIn(response)
				? new Answer(body, redaction, client.BaseAddress!)
				: throw Refusal(call, response, body, redaction);
		}
		catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException
			|| (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			if (logger is not null)
			{
				IConnectionRedaction redaction = await redactor.CreateAsync(connection, request, cancellationToken).ConfigureAwait(false);
				LogFailedCall(logger, call.Step, connection.Name, redaction.Redact(Messages(exception)));
			}

			// The exception of the client is not kept: its message can quote the service.
			throw new ConnectionException(
				connection.Name, exception is OperationCanceledException ? ConnectionFailureReason.Timeout : ConnectionFailureReason.Unreachable);
		}
	}

	private StepFailureException Refusal(JiraCall call, HttpResponseMessage response, byte[] body, IConnectionRedaction redaction)
	{
		if (_limits.TryGetRetryDelay(response, clock.GetUtcNow(), out TimeSpan delay))
		{
			string seconds = ((long)Math.Ceiling(delay.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
			string refused = $"{call.Step} through the connection '{call.Connection}' was refused for its rate{Reason(response, redaction)}; "
				+ $"Jira asks to wait {seconds} seconds.";
			Log(call, refused);
			return new StepFailureException(refused, new FailureDetails(
				typeof(StepFailureException).FullName!,
				refused,
				properties: new Dictionary<string, string>(StringComparer.Ordinal) { [WorkflowFailureProperties.RETRY_AFTER_SECONDS] = seconds },
				category: FailureCategory.Transient));
		}

		string message = JiraRequestHeaders.NotSignedIn(response)
			? string.Create(
				CultureInfo.InvariantCulture,
				$"{call.Step} through the connection '{call.Connection}' was not signed in: Jira did not take the credential (status {(int)response.StatusCode}). Check the credential of the connection.")
			: Refused(call, response.StatusCode, body, redaction);
		Log(call, message);
		return new StepFailureException(message, (FailureDetails?)null);
	}

	private static string Reason(HttpResponseMessage response, IConnectionRedaction redaction)
		=> response.Headers.TryGetValues(REASON_HEADER, out IEnumerable<string>? values) && values.FirstOrDefault() is { Length: > 0 } reason
			? $" ({JiraText.Cut(redaction.Redact(reason), JiraLimits.MAX_TEXT_LENGTH)})"
			: string.Empty;

	private static string Refused(JiraCall call, HttpStatusCode status, byte[] body, IConnectionRedaction redaction)
	{
		string message = string.Create(
			CultureInfo.InvariantCulture, $"{call.Step} through the connection '{call.Connection}' was refused with status {(int)status}");
		return Said(body) is { Length: > 0 } said
			// Redacted before it is cut, so that half a secret does not survive
			? $"{message}: {JiraText.Cut(redaction.Redact(said), JiraLimits.MAX_TEXT_LENGTH)}"
			: message;
	}

	// What Jira says is wrong, from whichever of its shapes the answer has
	private static string? Said(byte[] body)
	{
		if (Read(body, JiraJsonContext.Default.JiraErrorReply) is not { } error)
		{
			return null;
		}

		List<string?> said = [];
		if (error.ErrorMessages.ValueKind == JsonValueKind.Array)
		{
			said.AddRange(error.ErrorMessages.EnumerateArray().Select(String));
		}

		if (error.Errors.ValueKind == JsonValueKind.Object)
		{
			said.AddRange(error.Errors.EnumerateObject().Select(static field => String(field.Value) is { } text ? $"{field.Name}: {text}" : null));
		}

		said.Add(String(error.ErrorMessage));
		said.Add(String(error.Message));

		return string.Join("; ", said.Where(static text => !string.IsNullOrEmpty(text)));

		static string? String(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() : null;
	}

	private static T? Read<T>(byte[] body, JsonTypeInfo<T> type)
		where T : class
	{
		try
		{
			return JsonSerializer.Deserialize(body, type);
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			// Such as the page of a proxy. The message is not kept: it can quote the body.
			return null;
		}
	}

	private static string Messages(Exception exception)
	{
		StringBuilder text = new(exception.Message);
		for (Exception? inner = exception.InnerException; inner is not null; inner = inner.InnerException)
		{
			_ = text.Append(' ').Append(inner.Message);
		}

		return text.ToString();
	}

	private void Log(JiraCall call, string error)
	{
		if (logger is not null)
		{
			LogFailedCall(logger, call.Step, call.Connection, error);
		}
	}

	[LoggerMessage(EventId = 2431, Level = LogLevel.Warning, Message = "{Step} through the connection '{Connection}' failed: {Error}")]
	private static partial void LogFailedCall(ILogger logger, string step, string connection, string error);

	private sealed record Answer(byte[] Body, IConnectionRedaction Redaction, Uri BaseAddress);
}
