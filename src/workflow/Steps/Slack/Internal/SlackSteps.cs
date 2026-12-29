// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>Runs the steps of <see cref="ISlackSteps"/>.</summary>
/// <param name="source">Where the connections are looked up.</param>
/// <param name="clients">Gives the client of a connection.</param>
/// <param name="redactor">Takes the secrets of a connection out of what Slack sent.</param>
/// <param name="clock">Reads the time that a delay given as a date is counted from.</param>
/// <param name="logger">Where a failed request is logged, if anywhere.</param>
/// <param name="meterFactory">Makes the meter of the counters, or <see langword="null"/> for the shared one.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed partial class SlackSteps(
	IConnectionSource source,
	IConnectionHttpClientProvider clients,
	IConnectionRedactor redactor,
	TimeProvider clock,
	ILogger<SlackSteps>? logger = null,
	IMeterFactory? meterFactory = null) : ISlackSteps
{
	private const string POST_STEP = "Slack/PostMessage";

	private const string UPDATE_STEP = "Slack/UpdateMessage";

	private const string FIND_USER_STEP = "Slack/FindUser";

	// chat.update reads names in the text as mentions unless it is told not to; "none" also asks for no links made from addresses
	private const string NO_PARSING = "none";

	private readonly SlackRateLimitHintParser _limits = new();

	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	/// <inheritdoc />
	public Task<SlackPostMessageResultV1> PostMessageV1Async(
		SlackPostMessageRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync(POST_STEP, "step.slack_post_message", () => PostAsync(request, context?.StepName, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<SlackUpdateMessageResultV1> UpdateMessageV1Async(
		SlackUpdateMessageRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync(UPDATE_STEP, "step.slack_update_message", () => UpdateAsync(request, context?.StepName, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<SlackFindUserResultV1> FindUserV1Async(
		SlackFindUserRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync(FIND_USER_STEP, "step.slack_find_user", () => FindAsync(request, context?.StepName, cancellationToken), cancellationToken);
	}

	private async Task<SlackPostMessageResultV1> PostAsync(SlackPostMessageRequestV1 request, string? stepName, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Channel);
		ArgumentNullException.ThrowIfNull(request.Text);

		SlackMessageBody body = new(
			request.Channel, SlackText.Escape(request.Text), Ts: null, request.Blocks, request.ThreadTimestamp, NO_PARSING, Mrkdwn: false);
		(SlackMessageReply reply, IConnectionRedaction redaction) = await CallAsync(
			POST_STEP, request.Connection, stepName, "chat.postMessage", body, SlackJsonContext.Default.SlackMessageReply, cancellationToken)
			.ConfigureAwait(false);

		return new SlackPostMessageResultV1(
			Required(reply.Channel, POST_STEP, request.Connection, redaction),
			Required(reply.Ts, POST_STEP, request.Connection, redaction));
	}

	private async Task<SlackUpdateMessageResultV1> UpdateAsync(SlackUpdateMessageRequestV1 request, string? stepName, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Channel);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Timestamp);
		ArgumentNullException.ThrowIfNull(request.Text);

		SlackMessageBody body = new(
			request.Channel, SlackText.Escape(request.Text), request.Timestamp, request.Blocks, ThreadTs: null, NO_PARSING, Mrkdwn: null);
		(SlackMessageReply reply, IConnectionRedaction redaction) = await CallAsync(
			UPDATE_STEP, request.Connection, stepName, "chat.update", body, SlackJsonContext.Default.SlackMessageReply, cancellationToken)
			.ConfigureAwait(false);

		return new SlackUpdateMessageResultV1(
			Required(reply.Channel, UPDATE_STEP, request.Connection, redaction),
			Required(reply.Ts, UPDATE_STEP, request.Connection, redaction));
	}

	private async Task<SlackFindUserResultV1> FindAsync(SlackFindUserRequestV1 request, string? stepName, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Email);

		(SlackUserReply reply, IConnectionRedaction redaction) = await CallAsync(
			FIND_USER_STEP, request.Connection, stepName, "users.lookupByEmail?email=" + Uri.EscapeDataString(request.Email), body: null,
			SlackJsonContext.Default.SlackUserReply, cancellationToken).ConfigureAwait(false);

		SlackUser user = reply.User ?? throw NoResult(FIND_USER_STEP, request.Connection);
		return new SlackFindUserResultV1(
			Required(user.Id, FIND_USER_STEP, request.Connection, redaction),
			Optional(user.TeamId, redaction),
			Optional(user.Name, redaction),
			user.IsBot,
			user.Deleted);
	}

	private async Task<TResult> RunAsync<TResult>(string step, string counter, Func<Task<TResult>> run, CancellationToken cancellationToken)
	{
		UpDownCounter<long> active = _meter.CreateUpDownCounter<long>(counter + ".active");
		_meter.CreateCounter<long>(counter + ".runs").Add(1);
		active.Add(1);
		try
		{
			return await run().ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			_meter.CreateCounter<long>(counter + ".failures").Add(1);
			if (exception is StepFailureException)
			{
				throw;
			}

			// These are written here or by the connection and quote nothing of the service; of any other only the type goes on.
			throw exception is ConnectionException or ArgumentException or InvalidOperationException
				? new StepFailureException(exception.Message, exception)
				: new StepFailureException($"{step} failed with {exception.GetType().Name}.", (FailureDetails?)null);
		}
		finally
		{
			active.Add(-1);
		}
	}

	// Sends one call of the Web API and gives the answer only when Slack accepted it. A call with a body is a write.
	private async Task<(TReply Reply, IConnectionRedaction Redaction)> CallAsync<TReply>(
		string step, string connectionName, string? stepName, string path, SlackMessageBody? body, JsonTypeInfo<TReply> replyType,
		CancellationToken cancellationToken)
		where TReply : SlackReply
	{
		ConnectionDefinition connection = await source.GetForStepAsync(connectionName, stepName, cancellationToken).ConfigureAwait(false);
		HttpClient client = await clients.GetClientAsync(connection.Name, stepName, cancellationToken).ConfigureAwait(false);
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
				: throw Refusal(step, connection.Name, response, reply?.Error, redaction);
		}
		catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException)
		{
			if (logger is not null)
			{
				IConnectionRedaction redaction = await redactor.CreateAsync(connection, message, cancellationToken).ConfigureAwait(false);
				LogFailedCall(logger, step, connection.Name, redaction.Redact(Messages(exception)));
			}

			// The exception of the client is not kept: its message can quote the service.
			throw new ConnectionException(connection.Name, ConnectionFailureReason.Unreachable);
		}
	}

	private Exception Refusal(string step, string connection, HttpResponseMessage response, string? error, IConnectionRedaction redaction)
	{
		int status = (int)response.StatusCode;
		if (_limits.TryGetRetryDelay(response, clock.GetUtcNow(), out TimeSpan delay))
		{
			string seconds = ((long)Math.Ceiling(delay.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
			string refused = $"{step} through the connection '{connection}' was refused for its rate; Slack asks to wait {seconds} seconds.";
			Log(step, connection, $"refused for its rate, to be repeated after {seconds} seconds");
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
			Log(step, connection, code);
			return new StepFailureException(
				string.Create(CultureInfo.InvariantCulture, $"{step} through the connection '{connection}' was refused with status {status}: {code}"),
				(FailureDetails?)null);
		}

		if (response.IsSuccessStatusCode)
		{
			return new StepFailureException($"{step} through the connection '{connection}' got an answer that does not accept the call.", (FailureDetails?)null);
		}

		ConnectionFailureReason reason = status is 401 or 403 ? ConnectionFailureReason.Unauthorized : ConnectionFailureReason.Rejected;
		return new ConnectionException(connection, reason) { StatusCode = status };
	}

	private static string Required(string? value, string step, string connection, IConnectionRedaction redaction)
		=> Optional(value, redaction) ?? throw NoResult(step, connection);

	private static StepFailureException NoResult(string step, string connection)
		=> new($"{step} through the connection '{connection}' got an answer without its result.", (FailureDetails?)null);

	private static string? Optional(string? value, IConnectionRedaction redaction)
		=> string.IsNullOrEmpty(value) ? null : SlackText.Cut(redaction.Redact(value));

	private static string Messages(Exception exception)
	{
		StringBuilder text = new(exception.Message);
		for (Exception? inner = exception.InnerException; inner is not null; inner = inner.InnerException)
		{
			_ = text.Append(' ').Append(inner.Message);
		}

		return text.ToString();
	}

	private void Log(string step, string connection, string error)
	{
		if (logger is not null)
		{
			LogFailedCall(logger, step, connection, error);
		}
	}

	[LoggerMessage(EventId = 2301, Level = LogLevel.Warning, Message = "{Step} through the connection '{Connection}' failed: {Error}")]
	private static partial void LogFailedCall(ILogger logger, string step, string connection, string error);
}
