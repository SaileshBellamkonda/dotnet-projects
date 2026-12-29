// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.Teams.Internal;

/// <summary>Sends a message through a connection, to the Bot Connector service or to a webhook.</summary>
/// <param name="source">Where the connections are looked up.</param>
/// <param name="clients">Gives the client of a connection.</param>
/// <param name="redactor">Takes the secrets of a connection out of what the service sent.</param>
/// <param name="clock">Reads the time that a delay given as a date is counted from.</param>
/// <param name="logger">Where a failed request is logged, if anywhere.</param>
internal sealed partial class TeamsApi(
	IConnectionSource source,
	IConnectionHttpClientProvider clients,
	IConnectionRedactor redactor,
	TimeProvider clock,
	ILogger? logger)
{
	/// <summary>Takes the id of the message out of an accepted answer.</summary>
	/// <param name="answer">The body of the answer.</param>
	/// <param name="step">The name the call is made under.</param>
	/// <param name="connection">The name of the connection.</param>
	/// <param name="redaction">Takes the secrets out.</param>
	/// <returns>The id.</returns>
	/// <exception cref="StepFailureException">The answer holds no id.</exception>
	public static string MessageId(byte[] answer, string step, string connection, IConnectionRedaction redaction)
		=> TeamsReply.Read(answer)?.Id is { Length: > 0 } id
			? redaction.Redact(id)
			: throw new StepFailureException($"{step} through the connection '{connection}' got an answer without its result.", (FailureDetails?)null);

	/// <summary>Sends one message and gives the answer only when the service accepted it.</summary>
	/// <param name="step">The step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="name">What failures and the log call the caller.</param>
	/// <param name="connectionName">The name of the connection.</param>
	/// <param name="method">The method.</param>
	/// <param name="path">The path below the address of the connection, already escaped; empty for the address itself.</param>
	/// <param name="activity">The message.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the status, the body and what takes the secrets out of its texts.</returns>
	/// <exception cref="StepFailureException">The service refused the message.</exception>
	/// <exception cref="ConnectionException">The connection cannot be used, or the request fails or is answered outside the 2xx range.</exception>
	public async Task<(int Status, byte[] Body, IConnectionRedaction Redaction)> SendAsync(
		string? step, string name, string connectionName, HttpMethod method, string path, TeamsActivity activity, CancellationToken cancellationToken)
	{
		ConnectionDefinition connection = await source.GetForStepAsync(connectionName, step, cancellationToken).ConfigureAwait(false);
		HttpClient client = await clients.GetClientAsync(connection.Name, step, cancellationToken).ConfigureAwait(false);
		Uri address = ConnectionRequestUri.Create(connection.Name, client.BaseAddress!, path);

		using HttpRequestMessage message = new(method, address);
		message.Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(activity, TeamsJsonContext.Default.TeamsActivity));
		message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json", "utf-8");

		// A write is sent again only when the service refused it for its rate
		message.Options.Set(ConnectionRequestOptions.RetryMode, ConnectionRetryMode.RateLimitOnly);

		try
		{
			using HttpResponseMessage response = await client.SendAsync(message, cancellationToken).ConfigureAwait(false);
			byte[] answer = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
			IConnectionRedaction redaction = await redactor.CreateAsync(connection, message, cancellationToken).ConfigureAwait(false);
			return response.IsSuccessStatusCode
				? ((int)response.StatusCode, answer, redaction)
				: throw Refusal(name, connection.Name, response, TeamsReply.Read(answer)?.Error, redaction);
		}
		catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException)
		{
			if (logger is not null)
			{
				IConnectionRedaction redaction = await redactor.CreateAsync(connection, message, cancellationToken).ConfigureAwait(false);
				LogFailedCall(logger, name, connection.Name, redaction.Redact(Messages(exception)));
			}

			// The exception of the client is not kept: its message can quote the service.
			throw new ConnectionException(connection.Name, ConnectionFailureReason.Unreachable);
		}
	}

	private Exception Refusal(string name, string connection, HttpResponseMessage response, TeamsError? error, IConnectionRedaction redaction)
	{
		int status = (int)response.StatusCode;
		if (TeamsRateLimit.TryGetRetryDelay(response, clock.GetUtcNow(), out TimeSpan delay))
		{
			string seconds = ((long)Math.Ceiling(delay.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
			string refused = $"{name} through the connection '{connection}' was refused for its rate; the service asks to wait {seconds} seconds.";
			Log(name, connection, $"refused for its rate, to be repeated after {seconds} seconds");
			return new StepFailureException(refused, new FailureDetails(
				typeof(StepFailureException).FullName!,
				refused,
				properties: new Dictionary<string, string>(StringComparer.Ordinal) { [WorkflowFailureProperties.RETRY_AFTER_SECONDS] = seconds },
				category: FailureCategory.Transient));
		}

		string? said = Said(error, redaction);
		if (said is not null)
		{
			Log(name, connection, said);
			return new StepFailureException(
				string.Create(CultureInfo.InvariantCulture, $"{name} through the connection '{connection}' was refused with status {status}: {said}"),
				(FailureDetails?)null);
		}

		Log(name, connection, string.Create(CultureInfo.InvariantCulture, $"refused with status {status}"));
		ConnectionFailureReason reason = status is 401 or 403 ? ConnectionFailureReason.Unauthorized : ConnectionFailureReason.Rejected;
		return new ConnectionException(connection, reason) { StatusCode = status };
	}

	// The code and the text of a refusal. Each is redacted before it is cut, so that half a secret does not survive.
	private static string? Said(TeamsError? error, IConnectionRedaction redaction)
	{
		string[] parts =
		[
			.. new[] { error?.Code, error?.Message }
				.Where(static part => !string.IsNullOrEmpty(part))
				.Select(part => Cut(redaction.Redact(part!))),
		];
		return parts.Length == 0 ? null : string.Join(": ", parts);
	}

	private static string Cut(string text)
	{
		if (text.Length <= TeamsLimits.MAX_TEXT_LENGTH)
		{
			return text;
		}

		int length = char.IsHighSurrogate(text[TeamsLimits.MAX_TEXT_LENGTH - 1]) ? TeamsLimits.MAX_TEXT_LENGTH - 1 : TeamsLimits.MAX_TEXT_LENGTH;
		return text[..length];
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

	[LoggerMessage(EventId = 2311, Level = LogLevel.Warning, Message = "{Step} through the connection '{Connection}' failed: {Error}")]
	private static partial void LogFailedCall(ILogger logger, string step, string connection, string error);
}
