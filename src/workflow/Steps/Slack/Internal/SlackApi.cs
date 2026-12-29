// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>Calls the Slack Web API through a connection, for the steps and for the approval gate.</summary>
/// <param name="source">Where the connections are looked up.</param>
/// <param name="clients">Gives the client of a connection.</param>
/// <param name="redactor">Takes the secrets of a connection out of what Slack sent.</param>
/// <param name="clock">Reads the time that a delay given as a date is counted from.</param>
/// <param name="logger">Where a failed request is logged, if anywhere.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed partial class SlackApi(
	IConnectionSource source,
	IConnectionHttpClientProvider clients,
	IConnectionRedactor redactor,
	TimeProvider clock,
	ILogger? logger)
{
	private const string ERROR_CODE = "SlackError";

	private readonly SlackRateLimitHintParser _limits = new();

	/// <summary>Gets the error code with which Slack refused a call.</summary>
	/// <param name="failure">The failure of the call.</param>
	/// <returns>The code, or <see langword="null"/> when the failure carries none.</returns>
	public static string? ErrorCode(StepFailureException failure) => failure.Data[ERROR_CODE] as string;

	/// <summary>Takes a member that an accepted answer has to hold, redacted and cut.</summary>
	/// <param name="value">The member.</param>
	/// <param name="step">The name the call is made under.</param>
	/// <param name="connection">The name of the connection.</param>
	/// <param name="redaction">Takes the secrets out.</param>
	/// <returns>The text.</returns>
	/// <exception cref="StepFailureException">The answer does not hold the member.</exception>
	public static string Required(string? value, string step, string connection, IConnectionRedaction redaction)
		=> Optional(value, redaction) ?? throw NoResult(step, connection);

	/// <summary>Takes a member of an answer, redacted and cut.</summary>
	/// <param name="value">The member.</param>
	/// <param name="redaction">Takes the secrets out.</param>
	/// <returns>The text, or <see langword="null"/> for none.</returns>
	public static string? Optional(string? value, IConnectionRedaction redaction)
		=> string.IsNullOrEmpty(value) ? null : SlackText.Cut(redaction.Redact(value));

	/// <summary>Makes the failure of an accepted answer that holds no result.</summary>
	/// <param name="step">The name the call is made under.</param>
	/// <param name="connection">The name of the connection.</param>
	/// <returns>The failure.</returns>
	public static StepFailureException NoResult(string step, string connection)
		=> new($"{step} through the connection '{connection}' got an answer without its result.", (FailureDetails?)null);

	/// <summary>Sends one call of the Web API and gives the answer only when Slack accepted it.</summary>
	/// <typeparam name="TReply">The shape of the answer.</typeparam>
	/// <param name="step">The step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="name">What failures and the log call the caller.</param>
	/// <param name="connectionName">The name of the connection.</param>
	/// <param name="path">The method and its query.</param>
	/// <param name="body">The body of a write, or <see langword="null"/> for a read.</param>
	/// <param name="replyType">How the answer is read.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer and what takes the secrets out of its texts.</returns>
	/// <exception cref="StepFailureException">Slack refused the call.</exception>
	/// <exception cref="ConnectionException">The connection cannot be used, or the request fails or is answered outside the 2xx range.</exception>
	public async Task<(TReply Reply, IConnectionRedaction Redaction)> CallAsync<TReply>(
		string? step, string name, string connectionName, string path, SlackMessageBody? body, JsonTypeInfo<TReply> replyType,
		CancellationToken cancellationToken)
		where TReply : SlackReply
	{
		ConnectionDefinition connection = await source.GetForStepAsync(connectionName, step, cancellationToken).ConfigureAwait(false);
		HttpClient client = await clients.GetClientAsync(connection.Name, step, cancellationToken).ConfigureAwait(false);
		Uri address = ConnectionRequestUri.Create(connection.Name, client.BaseAddress!, path);

		using HttpRequestMessage message = new(body is null ? HttpMethod.Get : HttpMethod.Post, address);
		if (body is not null)
		{
			message.Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(body, SlackJsonContext.Default.SlackMessageBody));
			message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json", "utf-8");

			// A write is sent again only when Slack refused it for its rate
			message.Options.Set(ConnectionRequestOptions.RetryMode, ConnectionRetryMode.RateLimitOnly);
		}

		try
		{
			using HttpResponseMessage response = await client.SendAsync(message, cancellationToken).ConfigureAwait(false);
			byte[] answer = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
			IConnectionRedaction redaction = await redactor.CreateAsync(connection, message, cancellationToken).ConfigureAwait(false);
			TReply? reply = SlackAnswer.Read(answer, replyType);
			return response.IsSuccessStatusCode && reply is { Ok: true }
				? (reply, redaction)
				: throw Refusal(name, connection.Name, response, reply?.Error, redaction);
		}
		catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException
			|| (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			if (logger is not null)
			{
				IConnectionRedaction redaction = await redactor.CreateAsync(connection, message, cancellationToken).ConfigureAwait(false);
				LogFailedCall(logger, name, connection.Name, redaction.Redact(Messages(exception)));
			}

			// The exception of the client is not kept: its message can quote the service.
			throw new ConnectionException(
				connection.Name, exception is OperationCanceledException ? ConnectionFailureReason.Timeout : ConnectionFailureReason.Unreachable);
		}
	}

	private Exception Refusal(string name, string connection, HttpResponseMessage response, string? error, IConnectionRedaction redaction)
	{
		int status = (int)response.StatusCode;
		if (_limits.TryGetRetryDelay(response, clock.GetUtcNow(), out TimeSpan delay))
		{
			string seconds = ((long)Math.Ceiling(delay.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
			string refused = $"{name} through the connection '{connection}' was refused for its rate; Slack asks to wait {seconds} seconds.";
			Log(name, connection, $"refused for its rate, to be repeated after {seconds} seconds");
			return new StepFailureException(refused, new FailureDetails(
				typeof(StepFailureException).FullName!,
				refused,
				properties: new Dictionary<string, string>(StringComparer.Ordinal) { [WorkflowFailureProperties.RETRY_AFTER_SECONDS] = seconds },
				category: FailureCategory.Transient));
		}

		if (!string.IsNullOrEmpty(error))
		{
			// Redacted before it is cut, so that half a secret does not survive
			string code = SlackText.Cut(redaction.Redact(error));
			Log(name, connection, code);
			StepFailureException failure = new(
				string.Create(CultureInfo.InvariantCulture, $"{name} through the connection '{connection}' was refused with status {status}: {code}"),
				(FailureDetails?)null);
			failure.Data[ERROR_CODE] = code;
			return failure;
		}

		if (response.IsSuccessStatusCode)
		{
			return new StepFailureException($"{name} through the connection '{connection}' got an answer that does not accept the call.", (FailureDetails?)null);
		}

		ConnectionFailureReason reason = status is 401 or 403 ? ConnectionFailureReason.Unauthorized : ConnectionFailureReason.Rejected;
		return new ConnectionException(connection, reason) { StatusCode = status };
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

	private void Log(string name, string connection, string error)
	{
		if (logger is not null)
		{
			LogFailedCall(logger, name, connection, error);
		}
	}

	[LoggerMessage(EventId = 2301, Level = LogLevel.Warning, Message = "{Step} through the connection '{Connection}' failed: {Error}")]
	private static partial void LogFailedCall(ILogger logger, string step, string connection, string error);
}
